//! A design as a small drawing program that the home screen plays by itself while the app sleeps. Clock texts are put together from pictures of their words,
//! hands turn and rings fill after small sums that the phone works out, and what has keyframes follows them.

use crate::{
    doc::{Bind, Ink, Layer},
    fonts,
    live::{self, Facts, Now, Piece, Token},
    page,
    raster::{self, Pic},
    widget::{Maker, argb},
};
use serde_json::{Value, json};
use std::collections::HashMap;

/// A sum as the phone reads it: numbers, names of other sums (with an @) and what is done with them, in the order of a calculator with a stack.
/// The words in capitals are explained to the phone in `Widgets.kt`.
type Sum = Vec<Value>;
macro_rules! sum { ($($x:expr),* $(,)?) => { vec![$(json!($x)),*] } }

const STEPS: i32 = 48;
const CELLS: i64 = 24;

// ------------------------------------------------------------------------------------------------ what follows the clock

/// A part of a line of text.
#[derive(Clone, Debug, PartialEq)]
pub enum Item {
    Fixed(String),
    /// words that take turns: which of them it is for each value of the number it follows (see [live::follows]; p = hundredths of the day), and how many minutes ahead of here that clock is
    Turns {
        words: Vec<String>,
        rows: Vec<usize>,
        of: char,
        ahead: i64,
    },
}

/// The lines of a text of which something follows the clock, cut into parts; None when nothing does.
pub fn lines(text: &str, f: &Facts) -> Option<Vec<Vec<Item>>> {
    let mut out: Vec<Vec<Item>> = vec![vec![]];
    let mut any = false;
    fn say(out: &mut Vec<Vec<Item>>, s: &str) {
        for (i, s) in s.split('\n').enumerate() {
            if i > 0 {
                out.push(vec![]);
            }
            let row = out.last_mut().unwrap();
            match row.last_mut() {
                _ if s.is_empty() => {}
                Some(Item::Fixed(t)) => t.push_str(s),
                _ => row.push(Item::Fixed(s.into())),
            }
        }
    }
    let mut turn = |out: &mut Vec<Vec<Item>>, all: Vec<Vec<String>>, of: char, ahead: i64| {
        any = true;
        for c in 0..all[0].len() {
            let mut words: Vec<String> = vec![];
            let rows = all
                .iter()
                .map(|v| {
                    words.iter().position(|w| *w == v[c]).unwrap_or_else(|| {
                        words.push(v[c].clone());
                        words.len() - 1
                    })
                })
                .collect();
            if words.len() == 1 { say(out, &words[0]) } else { out.last_mut().unwrap().push(Item::Turns { words, rows, of, ahead }) }
        }
    };
    for p in live::pieces(text) {
        match p {
            Piece::Said(s) => say(&mut out, &s),
            Piece::Time(p, thai, zone) => {
                let now = if zone.is_empty() { f.now } else { live::there(f, &zone) };
                let ahead = (now.millis() - f.now.millis()) / 60_000;
                for t in live::tokens(&p) {
                    match t {
                        Token::Text(s) => say(&mut out, &s),
                        Token::Part(c, n) => match live::follows(c) {
                            // Not every phone tells its widgets the right day of the month, but all tell the day of the week.
                            // That says how many days have gone by, for a week at least, and the widget is made anew every day.
                            Some(('d' | 'M', _)) => {
                                let on = |wd: i32| Now::from(now.millis() + (wd - now.wd).rem_euclid(7) as i64 * 86_400_000);
                                turn(&mut out, (0..7).map(|wd| vec![live::said(c, n, &on(wd), thai)]).collect(), 'w', ahead)
                            }
                            Some((of, many)) => turn(&mut out, (0..many).map(|v| live::split(c, n, v, thai)).collect(), of, ahead),
                            None => say(&mut out, &live::said(c, n, &now, thai)),
                        },
                    }
                }
            }
            Piece::Fact(k) => match k.trim_start_matches("th:").trim_start_matches("en:") {
                "greeting" => {
                    let at = |h| vec![live::words(&format!("{{{k}}}"), &Facts { now: Now { h, ..f.now }, thai: f.thai, ..Default::default() })];
                    turn(&mut out, (0..24).map(at).collect(), 'h', 0);
                }
                "%day" => turn(
                    &mut out,
                    (0..100).map(|v| if v < 10 { vec![String::new(), v.to_string()] } else { vec![(v / 10).to_string(), (v % 10).to_string()] }).collect(),
                    'p',
                    0,
                ),
                _ => say(&mut out, &live::words(&format!("{{{k}}}"), f)),
            },
        }
    }
    any.then_some(out)
}

/// The number that words follow, from 0 up. The minutes are in all of them, so that the phone looks again at midnight.
fn number(of: char, ahead: i64) -> Sum {
    let day = if ahead == 0 { sum!["MINS"] } else { sum!["MINS", ahead.rem_euclid(1440), "ADD", 1440, "MOD"] };
    let with = |a: Sum, b: Sum| a.into_iter().chain(b).collect();
    match of {
        'h' => with(day, sum![60, "DIV", "FLOOR"]),
        'm' => with(day, sum![60, "MOD"]),
        'p' => with(day, sum![14.4, "DIV", "FLOOR"]),
        's' => sum!["SECS", 60, "MOD", "FLOOR"],
        _ => sum!["MINS", ahead, "ADD", 1440, "DIV", "FLOOR", "WDAY", "ADD", 7, "ADD", 7, "MOD"],
    }
}

/// How far along something of the clock is, 0..1; None for what the phone can't work out by itself.
fn part(src: &str) -> Option<Sum> {
    Some(match src {
        "hour" => sum!["MINS", 720, "MOD", 720, "DIV"],
        "minute" => sum!["MINS", 60, "MOD", 60, "DIV"],
        "second" => sum!["SECS", 60, "MOD", "FLOOR", 60, "DIV"],
        "sweep" => sum!["SEC", 60, "MOD", 60, "DIV"],
        "day" => sum!["MINS", 1440, "DIV"],
        _ => return None,
    })
}
/// The properties of a layer that follow the clock in a way the program can show.
fn follows<'a>(l: &'a Layer) -> impl Iterator<Item = (&'a str, &'a Bind)> {
    let part_of = |p: &str| match p {
        "x" | "y" | "sx" | "sy" | "r" | "o" => true,
        "t0" | "t1" => l.shape == "ring" && l.dash.is_empty() && l.fill2.3 == 0,
        "w" => l.shape == "rect" && plain(l),
        _ => false,
    };
    l.bind.iter().filter(move |(p, b)| part(&b.src).is_some() && part_of(p)).map(|(p, b)| (p.as_str(), b))
}
/// One colour and a simple outline: the phone draws it itself, sharp at every angle.
fn plain(l: &Layer) -> bool {
    l.kind == "shape"
        && matches!(l.shape.as_str(), "rect" | "oval")
        && l.fill2.3 == 0
        && l.shadow.is_none()
        && l.blur == 0.0
        && (l.lw == 0.0 || l.line.3 == 0)
        && !l.mask
        && l.src.is_empty()
}
fn texts(l: &Layer, f: &Facts) -> Option<Vec<Vec<Item>>> {
    if l.kind != "text" || l.live.is_empty() {
        return None;
    }
    let rows = lines(&l.live, f)?;
    let long = l.wrap == "lines" && {
        let s = live::words(&l.live, f);
        fonts::lines(&s, &raster::typed(l), l.w, l.h).split('\n').count() > s.split('\n').count()
    };
    (!long).then_some(rows)
}

/// Something in this layer goes on by itself in a program.
pub fn goes(l: &Layer, f: &Facts) -> bool {
    l.on && (texts(l, f).is_some() || follows(l).next().is_some())
}
/// … at least every minute.
pub fn often(l: &Layer, f: &Facts) -> bool {
    l.on && (follows(l).next().is_some() || texts(l, f).is_some_and(|r| r.iter().flatten().any(|i| matches!(i, Item::Turns { of: 'h' | 'm' | 's' | 'p', .. }))))
}
/// Something in it changes that the program does not keep up: the widget has to be looked at now and then.
pub fn stale(l: &Layer, f: &Facts) -> bool {
    let known = |p: &str| follows(l).any(|(q, _)| q == p);
    l.lives()
        && (l.kind != "text" && l.bind.is_empty()
            || l.src.starts_with("live:")
            || l.bind.keys().any(|p| !known(p))
            || !l.live.is_empty()
                && (texts(l, f).is_none()
                    || live::pieces(&l.live).iter().any(|p| match p {
                        Piece::Said(_) => false,
                        Piece::Fact(k) => !matches!(k.trim_start_matches("th:").trim_start_matches("en:"), "greeting" | "%day"),
                        Piece::Time(p, ..) => live::tokens(p).iter().any(|t| matches!(t, Token::Part(c, _) if live::follows(*c).is_none() || "dM".contains(*c))),
                    })))
}
/// What of this layer is not kept up by the program: a line that changes when the widget has to be made anew.
pub fn rest(l: &Layer, f: &Facts) -> String {
    let mut out = String::new();
    match texts(l, f) {
        Some(rows) => rows.iter().flatten().for_each(|i| match i {
            Item::Fixed(s) => out += s,
            // the days of the week that is coming are other ones every day
            Item::Turns { ahead, of: 'w', words, rows } => rows.iter().for_each(|r| out += &format!("[{ahead}{}]", words[*r])),
            Item::Turns { ahead, .. } => out += &format!("[{ahead}]"),
        }),
        None if !l.live.is_empty() && l.kind == "text" => out += &live::words(&l.live, f),
        None => {}
    }
    for (_, b) in l.bind.iter().filter(|(p, _)| !follows(l).any(|(q, _)| q == p.as_str())) {
        out += &format!("|{:.2}{:?}", f.part(&b.src), f.ink(&b.src));
    }
    out
}

// ------------------------------------------------------------------------------------------------ the program

/// Words in pictures, ready to be used in several places.
#[derive(Clone)]
struct Sheet {
    face: usize,
    shade: Option<usize>,
    /// cells side by side, and one below the other
    grid: (f32, f32),
    cell: (f32, f32),
    at: (f32, f32),
    wide: Vec<f32>,
}

pub struct Program<'m, 'a> {
    m: &'m mut Maker<'a>,
    ops: Vec<Value>,
    known: HashMap<String, Value>,
    sheets: HashMap<String, Sheet>,
    fine: f32,
    /// dots for each unit of the page, and where the page begins
    k: f32,
    o: (f32, f32),
}

impl<'m, 'a> Program<'m, 'a> {
    /// The design for a window of `pw` × `ph` dots; `fine` below 1 makes the pictures in it coarser.
    pub fn write(m: &'m mut Maker<'a>, pw: f32, ph: f32, fine: f32) -> Result<Vec<Value>, String> {
        let d = m.doc;
        let k = (pw / d.w).min(ph / d.h);
        let o = ((pw - d.w * k) / 2.0, (ph - d.h * k) / 2.0);
        let mut p = Program { m, ops: vec![], known: HashMap::new(), sheets: HashMap::new(), fine, k, o };
        let mut pile: Vec<Layer> = vec![];
        let mut bg = d.bg.clone();
        for l in d.layers.iter().filter(|l| l.on) {
            if !l.moves() && !goes(l, p.m.facts) {
                pile.push(l.clone());
                continue;
            }
            p.still(std::mem::take(&mut pile), std::mem::take(&mut bg))?;
            p.layer(l)?;
        }
        p.still(pile, bg)?;
        Ok(p.ops)
    }

    /// The value of a sum: a number as it is, else the name it gets. The same sum is worked out once.
    fn sum(&mut self, s: Sum) -> Value {
        if let [v] = &s[..]
            && (v.is_number() || v.as_str().is_some_and(|v| v.starts_with('@')))
        {
            return v.clone();
        }
        self.named("let", json!(s))
    }
    fn named(&mut self, op: &str, v: Value) -> Value {
        let key = format!("{op}{v}");
        if let Some(n) = self.known.get(&key) {
            return n.clone();
        }
        let n = format!("a{}", self.known.len());
        self.ops.push(json!([op, n, v]));
        let n = json!(format!("@{n}"));
        self.known.insert(key, n.clone());
        n
    }
    /// What stands in a table at the place `n` (0 = the first).
    fn look(&mut self, table: Vec<f32>, n: &Value, whole: bool) -> Value {
        if table.iter().all(|v| *v == table[0]) {
            return json!(table[0]);
        }
        let last = table.len() - 1;
        let t = self.named("arr", json!(table));
        self.sum(if whole { sum![t, n, last, "DIV", "SPLINE", 0.5, "ADD", "FLOOR"] } else { sum![t, n, last, "DIV", "SPLINE"] })
    }
    /// 0..1 through something that begins again after so many ms.
    fn round(&mut self, ms: i32) -> Value {
        let sec = ms.max(1) as f32 / 1000.0;
        self.sum(sum!["SEC", sec, "MOD", sec, "DIV"])
    }
    /// 0..1 through the design's own loop; there and back takes twice as long.
    fn along(&mut self) -> Value {
        let sec = self.m.doc.dur.max(1) as f32 / 1000.0;
        self.sum(if self.m.doc.looping == "swing" {
            sum!["SEC", sec * 2.0, "MOD", sec, "SUB", "ABS", sec, "DIV", -1, "MUL", 1, "ADD"]
        } else {
            sum!["SEC", sec, "MOD", sec, "DIV"]
        })
    }

    /// Layers that stand still, as one picture no larger than needed.
    fn still(&mut self, pile: Vec<Layer>, bg: Vec<Ink>) -> Result<(), String> {
        if pile.is_empty() && bg.iter().all(|c| c.3 == 0) {
            return Ok(());
        }
        let d = self.m.doc;
        let scale = self.k * self.fine;
        let p = self.m.some(pile, if bg.is_empty() { vec![Ink::CLEAR] } else { bg }, (d.w, d.h), scale, 0)?;
        let Some((p, x, y)) = p.cropped() else { return Ok(()) };
        let (x, y) = (self.o.0 + x as f32 / self.fine, self.o.1 + y as f32 / self.fine);
        let (w, h) = (p.w as f32 / self.fine, p.h as f32 / self.fine);
        let n = self.m.keep(p);
        self.ops.push(json!(["pic", n, x, y, x + w, y + h]));
        Ok(())
    }

    /// One layer that moves or follows the clock.
    fn layer(&mut self, l: &Layer) -> Result<(), String> {
        let d = self.m.doc;
        let (k, o) = (self.k, self.o);
        let clock: HashMap<&str, &Bind> = follows(l).collect();
        let now = page::bound(l, self.m.facts).into_owned();
        // `v` times `by` plus `more`, as a number or as a sum
        let val = |me: &mut Self, p: &str, by: f32, more: f32| -> Value {
            if let Some(b) = clock.get(p) {
                let mut s = part(&b.src).unwrap();
                s.extend(sum![(b.b - b.a) * by, "MUL", b.a * by + more, "ADD"]);
                return me.sum(s);
            }
            if now.keys.get(p).is_none_or(|k| k.len() < 2) {
                return json!(now.val(p, 0) * by + more);
            }
            let v: Vec<f32> = (0..=STEPS).map(|i| now.val(p, d.dur * i / STEPS) * by + more).collect();
            if v.iter().all(|x| *x == v[0]) {
                return json!(v[0]);
            }
            let t = me.along();
            let a = me.named("arr", json!(v));
            me.sum(sum![a, t, "SPLINE"])
        };
        let (x, y) = (val(self, "x", k, o.0), val(self, "y", k, o.1));
        let (r, sx, sy) = (val(self, "r", 1.0, 0.0), val(self, "sx", 1.0, 0.0), val(self, "sy", 1.0, 0.0));
        let mut own = Layer { x: now.w / 2.0, y: now.h / 2.0, sx: 1.0, sy: 1.0, r: 0.0, o: 1.0, ax: 0.5, ay: 0.5, mask: false, bind: Default::default(), ..now.clone() };
        for p in ["x", "y", "sx", "sy", "r", "o"] {
            own.keys.remove(p);
        }
        let changes = own.moves();
        let vector = !changes && plain(&own);
        let ring = !changes && (clock.contains_key("t0") || clock.contains_key("t1"));
        // the widest and highest it may get, so that its picture stays sharp
        let most = |p: &str| {
            let b = clock.get(p).map_or(now.base(p).abs(), |b| b.a.abs().max(b.b.abs()));
            now.keys.get(p).map_or(b, |k| k.iter().fold(0f32, |a, q| a.max(q.1.abs())))
        };
        let big = most("sx").max(most("sy")).clamp(0.05, 8.0);
        let see = val(self, "o", 1.0, 0.0);
        let see = see.as_f64().map_or(see, |v| json!(v.clamp(0.0, 1.0)));
        if see == json!(0.0) {
            return Ok(());
        }
        // the box lies around the point it turns about
        let (w, h) = (own.w * k, own.h * k);
        let (x0, y0) = (-w * l.ax, -h * l.ay);
        self.ops.push(json!(["save"]));
        self.ops.push(json!(["move", x, y]));
        if r != json!(0.0) {
            self.ops.push(json!(["turn", r]));
        }
        if sx != json!(1.0) || sy != json!(1.0) {
            self.ops.push(json!(["size", sx, sy]));
        }
        let pictures = see != json!(1.0);
        if pictures {
            self.ops.push(json!(["see", see]));
        }
        if let Some(rows) = texts(l, self.m.facts) {
            self.text(&own, rows, (x0, y0), k * big * self.fine)?;
        } else if ring {
            if own.line.3 > 0 {
                self.picture(Layer { t0: 0.0, t1: 0.0, ..own.clone() }, (x0, y0, w, h), big)?;
            }
            let e = own.lw * k / 2.0;
            let (from, to) = (val(self, "t0", 360.0, -90.0), val(self, "t1", 360.0, -90.0));
            let sweep = self.sum(sum![to, from, "SUB"]);
            // a soft shadow out of a few lines of growing width
            if let Some(s) = own.shadow.filter(|s| s.c.3 > 0) {
                let (soft, dx, dy) = (s.b * k * 0.55, s.x * k, s.y * k);
                for i in [-1.28, -0.52, 0.0, 0.52, 1.28] {
                    let line = own.lw * k + soft * 2.0 * i;
                    if line > 0.5 {
                        self.ink(Ink(s.c.0, s.c.1, s.c.2, (s.c.3 as f32 / 4.6) as u8), &see, line);
                        self.ops.push(json!(["arc", x0 + e + dx, y0 + e + dy, x0 + w - e + dx, y0 + h - e + dy, from, sweep]));
                    }
                }
            }
            self.ink(own.fill, &see, own.lw * k);
            self.ops.push(json!(["arc", x0 + e, y0 + e, x0 + w - e, y0 + h - e, from, sweep]));
            self.ops.push(json!(["ink"]));
        } else if vector {
            self.ink(own.fill, &see, 0.0);
            let (from, to) = if clock.contains_key("w") { (val(self, "w", -k * l.ax, 0.0), val(self, "w", k * (1.0 - l.ax), 0.0)) } else { (json!(x0), json!(x0 + w)) };
            if own.shape == "oval" {
                self.ops.push(json!(["oval", from, y0, to, y0 + h]));
            } else {
                let r = (own.round * k).min(h / 2.0).max(0.0);
                self.ops.push(json!(["rect", from, y0, to, y0 + h, if clock.contains_key("w") { r } else { r.min(w / 2.0) }]));
            }
            self.ops.push(json!(["ink"]));
        } else if !changes {
            self.picture(own, (x0, y0, w, h), big)?;
        } else {
            // what changes its looks becomes a sheet of 6 × 4 small pictures
            let cell = (k * big).min(220.0 / own.w.max(own.h)) * self.fine;
            let (cw, ch) = (((own.w * cell).ceil() as u32).max(1), ((own.h * cell).ceil() as u32).max(1));
            let mut sheet = Pic::new(cw * 6, ch * 4);
            let size = (own.w, own.h);
            // moving pictures begin again when they are over, whatever else the design does
            let ms = own.round_ms().filter(|_| own.keys.is_empty());
            for i in 0..CELLS {
                let p = self.m.some(vec![own.clone()], vec![Ink::CLEAR], size, cell, ms.unwrap_or(d.dur) as i64 * i / CELLS)?;
                sheet.put(&p, (i % 6) as u32 * cw, (i / 6) as u32 * ch);
            }
            let n = self.m.keep(sheet);
            let t = match ms {
                Some(ms) => self.round(ms),
                None => self.along(),
            };
            let a = self.sum(sum![t, CELLS, "MUL", "FLOOR", CELLS - 1, "MIN"]);
            self.cell(n, &a, (6.0, 4.0), (cw as f32, ch as f32), &json!(x0), y0, (w, h));
        }
        if pictures {
            self.ops.push(json!(["see", 1]));
        }
        self.ops.push(json!(["restore"]));
        Ok(())
    }

    /// What is drawn from here on has this colour; with a `line` it is a line that wide.
    fn ink(&mut self, c: Ink, see: &Value, line: f32) {
        let (solid, a) = (argb(Ink(c.0, c.1, c.2, 255)), c.3 as f32 / 255.0);
        let a = see.as_f64().map_or_else(|| self.sum(sum![see, a, "MUL"]), |v| json!(v as f32 * a));
        self.ops.push(json!(["ink", solid, a, line]));
    }

    fn picture(&mut self, l: Layer, (x, y, w, h): (f32, f32, f32, f32), big: f32) -> Result<(), String> {
        // shadows and outlines reach beyond the box; and the picture has whole pixels, so that nothing in it is stretched
        let e = raster::edge(&l).ceil();
        let k = self.k;
        let scale = k * big * self.fine;
        let whole = |v: f32| ((v + e * 2.0) * scale).ceil().max(1.0) / scale;
        let size = (whole(l.w), whole(l.h));
        let l = Layer { x: size.0 / 2.0, y: size.1 / 2.0, ..l };
        let p = self.m.some(vec![l], vec![Ink::CLEAR], size, scale, 0)?;
        let n = self.m.keep(p);
        let (mx, my, hw, hh) = (x + w / 2.0, y + h / 2.0, size.0 * k / 2.0, size.1 * k / 2.0);
        self.ops.push(json!(["pic", n, mx - hw, my - hh, mx + hw, my + hh]));
        Ok(())
    }

    /// Draws the `n`th cell of a sheet of `grid` cells, each `cell` pixels large.
    #[allow(clippy::too_many_arguments)]
    fn cell(&mut self, pic: usize, n: &Value, grid: (f32, f32), cell: (f32, f32), x: &Value, y: f32, size: (f32, f32)) {
        let (u, v) = if let Some(n) = n.as_f64() {
            let n = n as f32;
            (json!(n % grid.0 * cell.0), json!((n / grid.0).floor() * cell.1))
        } else {
            let u = if grid.0 > 1.0 { self.sum(sum![n, grid.0, "MOD", cell.0, "MUL"]) } else { json!(0) };
            let v = if grid.1 > 1.0 { self.sum(sum![n, grid.0, "DIV", "FLOOR", cell.1, "MUL"]) } else { json!(0) };
            (u, v)
        };
        let end = |me: &mut Self, a: &Value, b: f32| a.as_f64().map_or_else(|| me.sum(sum![a, b, "ADD"]), |a| json!(a as f32 + b));
        let (u1, v1, x1) = (end(self, &u, cell.0), end(self, &v, cell.1), end(self, x, size.0));
        self.ops.push(json!(["part", pic, u, v, u1, v1, x, y, x1, y + size.1]));
    }

    fn sheet(&mut self, l: &Layer, words: &[String], sharp: f32, top: f32) -> Result<Sheet, String> {
        let key = format!("{}{:?}{}", l.id, words, if l.fill2.3 > 0 { top } else { 0.0 });
        if let Some(s) = self.sheets.get(&key) {
            return Ok(s.clone());
        }
        let c = raster::cells(l, words, sharp, (l.w / 2.0, top)).ok_or("too large")?;
        let (across, k) = (c.across as f32, self.k);
        let s = Sheet {
            grid: (across, (words.len() as f32 / across).ceil()),
            cell: (c.cell.0 * k, c.cell.1 * k),
            at: (c.at.0 * k, c.at.1 * k),
            wide: c.wide.iter().map(|w| w * k).collect(),
            shade: c.shade.map(|p| self.m.keep(p)),
            face: self.m.keep(c.face),
        };
        self.sheets.insert(key, s.clone());
        Ok(s)
    }

    /// A text of which parts change: each part stands where the parts before it end.
    fn text(&mut self, l: &Layer, rows: Vec<Vec<Item>>, (x0, y0): (f32, f32), sharp: f32) -> Result<(), String> {
        let k = self.k;
        let step = fonts::letters("0", &raster::typed(l)).2;
        let top = (l.h - step * rows.len() as f32) / 2.0;
        let gap = l.space * l.size / 100.0 * k;
        struct Part {
            sheet: Sheet,
            row: Value,
            x: Value,
            y: f32,
        }
        let mut parts: Vec<Part> = vec![];
        for (i, items) in rows.into_iter().enumerate() {
            let y = top + step * i as f32;
            let mut line: Vec<(Sheet, Value, Value)> = vec![];
            for item in items {
                line.push(match item {
                    Item::Fixed(s) => {
                        let s = self.sheet(l, &[s], sharp, y)?;
                        let w = json!(s.wide[0]);
                        (s, json!(0), w)
                    }
                    Item::Turns { mut words, mut rows, of, ahead } => {
                        // all digits of a text come from one sheet
                        if words.iter().all(|w| w.is_empty() || w.len() == 1 && w.as_bytes()[0].is_ascii_digit()) {
                            for r in rows.iter_mut() {
                                *r = words[*r].parse::<usize>().map_or(0, |d| d + 1);
                            }
                            words = [String::new()].into_iter().chain((0..10).map(|d| d.to_string())).collect();
                        }
                        let s = self.sheet(l, &words, sharp, y)?;
                        let n = self.sum(number(of, ahead));
                        let row = self.look(rows.iter().map(|r| *r as f32).collect(), &n, true);
                        let wide = self.look(rows.iter().map(|r| s.wide[*r]).collect(), &n, false);
                        (s, row, wide)
                    }
                });
            }
            // the line as a whole: what is always there, and what changes
            let fixed: f32 = line.iter().filter_map(|p| p.2.as_f64()).sum::<f64>() as f32 - gap;
            let all = line.iter().filter(|p| !p.2.is_number()).fold(json!(0.0), |a, p| self.add(a, p.2.clone()));
            let (x, share) = match l.align.as_str() {
                "left" => (x0, 0.0),
                "right" => (x0 + l.w * k - fixed, -1.0),
                _ => (x0 + (l.w * k - fixed) / 2.0, -0.5),
            };
            let mut at = if share == 0.0 || all.is_number() { json!(x) } else { self.sum(sum![all, share, "MUL", x, "ADD"]) };
            for (s, row, wide) in line {
                if s.cell.0 > 0.0 {
                    let left = -s.at.0;
                    let x = at.as_f64().map_or_else(|| self.sum(sum![at, left, "ADD"]), |a| json!(a as f32 + left));
                    parts.push(Part { row, x, y: y0 + y * k - s.at.1, sheet: s });
                }
                at = self.add(at, wide);
            }
        }
        // the shadow of one letter must not fall on the next: all shadows first
        for shade in [true, false] {
            for p in &parts {
                let Some(n) = (if shade { p.sheet.shade } else { Some(p.sheet.face) }) else { continue };
                let (w, h) = (self.m.pics[n].w as f32, self.m.pics[n].h as f32);
                let g = p.sheet.grid;
                if g == (1.0, 1.0) {
                    let end = p.x.as_f64().map_or_else(|| self.sum(sum![p.x, p.sheet.cell.0, "ADD"]), |x| json!(x as f32 + p.sheet.cell.0));
                    self.ops.push(json!(["pic", n, p.x, p.y, end, p.y + p.sheet.cell.1]));
                } else {
                    self.cell(n, &p.row, g, (w / g.0, h / g.1), &p.x, p.y, p.sheet.cell);
                }
            }
        }
        Ok(())
    }
    fn add(&mut self, a: Value, b: Value) -> Value {
        match (a.as_f64(), b.as_f64()) {
            (Some(a), Some(b)) => json!((a + b) as f32),
            (Some(0.0), None) => b,
            _ => self.sum(sum![a, b, "ADD"]),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn cuts_clock_words_into_pieces() {
        for (c, n) in [
            ('H', 2),
            ('H', 1),
            ('h', 1),
            ('h', 2),
            ('m', 2),
            ('m', 1),
            ('s', 2),
            ('a', 1),
            ('E', 3),
            ('E', 4),
            ('d', 1),
            ('d', 2),
            ('M', 1),
            ('M', 2),
            ('M', 3),
            ('M', 4),
            ('W', 1),
            ('N', 1),
        ] {
            for thai in [false, true] {
                let (of, many) = live::follows(c).unwrap();
                let len = live::split(c, n, 0, thai).len();
                for v in 0..many {
                    let mut t = Now { y: 2026, mo: 1, d: 1, ..Default::default() };
                    match of {
                        'h' => t.h = v,
                        'm' => t.mi = v,
                        's' => t.s = v,
                        'w' => t.wd = v,
                        'd' => t.d = v + 1,
                        _ => t.mo = v + 1,
                    }
                    let s = live::split(c, n, v, thai);
                    assert_eq!((s.concat(), s.len()), (live::said(c, n, &t, thai), len), "{c}{n} {v}");
                }
            }
        }
        // few different words in every column, so that the sheets stay small
        for thai in [false, true] {
            for i in lines(if thai { "{th:N}" } else { "{N}" }, &Facts::still()).unwrap().concat() {
                assert!(matches!(&i, Item::Turns { words, .. } if words.len() <= 20), "{i:?}");
            }
        }
    }

    #[test]
    fn knows_what_follows_the_clock() {
        let f = Facts::still();
        assert_eq!(lines("{battery}%", &f), None);
        assert_eq!(lines("hello", &f), None);
        let l = lines("{HH:mm}\n{battery}% {EEE}", &f).unwrap();
        assert_eq!((l.len(), l[0].len(), l[1].len()), (2, 5, 2));
        assert_eq!((&l[0][2], &l[1][0]), (&Item::Fixed(":".into()), &Item::Fixed("76% ".into())));
        // a year is not worth a picture for each
        assert_eq!(lines("{yyyy}", &f), None);
        // the day of the month goes by the day of the week: Tuesday 29 December is followed by the 30th … and Monday 4 January
        for (p, all) in [("{d}", ["3", "4", "29", "30", "31", "1", "2"]), ("{th:MMMM}", ["มกราคม", "มกราคม", "ธันวาคม", "ธันวาคม", "ธันวาคม", "มกราคม", "มกราคม"])] {
            let l = lines(p, &f).unwrap();
            let [Item::Turns { words, rows, of: 'w', ahead: 0 }] = &l[0][..] else { panic!("{l:?}") };
            assert_eq!(rows.iter().map(|r| words[*r].as_str()).collect::<Vec<_>>(), all);
        }
        // so it has to be made anew on the next day, and not before
        let mut l = Layer::new(1, "text", "", 0.0, 0.0, 100.0, 50.0);
        l.live = "{d}".into();
        let later = |h: i64| Facts { now: Now::from(f.now.millis() + h * 3_600_000), ..Facts::still() };
        assert!(stale(&l, &f) && rest(&l, &f) == rest(&l, &later(3)) && rest(&l, &f) != rest(&l, &later(12)));
    }
}
