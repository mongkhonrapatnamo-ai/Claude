//! What a widget on the home screen is made of. The phone's side only puts together what is listed here: pictures, clock texts, places to tap
//! and, for widgets that move by themselves, a small drawing program that the home screen plays while the app sleeps.

use crate::{
    doc::{Doc, Ink, Layer},
    gpu::Gpu,
    live::{self, Facts, Piece, Token},
    page::{self, Shots},
    raster::Pic,
    state, store,
};
use serde_json::{Value, json};
use std::path::Path;

/// What the phone asks for.
#[derive(Clone, Debug, Default, serde::Deserialize)]
#[serde(default)]
pub struct Order {
    pub id: i32,
    /// clock, icon or move: which of our widgets it is
    pub kind: String,
    /// every size it may be shown in, in dp
    pub sizes: Vec<(f32, f32)>,
    pub density: f32,
    /// so many dots all pictures together may have
    pub most: f32,
    /// the home screen can play drawing programs
    pub plays: bool,
    /// 1 = as fine as the screen; less makes a program that is too big smaller
    pub fine: f32,
}

/// The design a new widget begins with.
pub fn first(kind: &str) -> &'static str {
    match kind {
        "icon" => "coral",
        "small" | "big" | "tall" => "sway",
        _ => "clock",
    }
}

/// The design that a widget shows.
pub fn design(files: &Path, id: i32, kind: &str) -> Option<(String, state::Widget)> {
    let w = state::get().widgets.get(&id).cloned().unwrap_or_default();
    let p = [w.project.as_str(), first(kind)].into_iter().find(|p| store::has(files, p)).map(String::from);
    let p = p.or_else(|| store::Lib::default().list(files).into_iter().find(|i| i.kind != "paper").map(|i| i.id))?;
    Some((p, w))
}

fn argb(c: Ink) -> i64 {
    ((c.3 as i64) << 24 | (c.0 as i64) << 16 | (c.1 as i64) << 8 | c.2 as i64) as i32 as i64
}

/// The words as the phone's own clock text understands them, or None when only we can write them.
pub fn pattern(live: &str) -> Option<String> {
    let mut out = String::new();
    let quote = |s: &str| if s.is_empty() { String::new() } else { format!("'{}'", s.replace('\'', "''")) };
    let mut any = false;
    for p in live::pieces(live) {
        match p {
            Piece::Said(s) => out += &quote(&s),
            Piece::Time(p, false, z) if z.is_empty() => {
                for t in live::tokens(&p) {
                    match t {
                        Token::Text(s) => out += &quote(&s),
                        Token::Part(c, n) if "yMdEHhmsa".contains(c) => {
                            out.extend(std::iter::repeat_n(c, n));
                            any = true;
                        }
                        _ => return None,
                    }
                }
            }
            _ => return None,
        }
    }
    any.then_some(out)
}

struct Maker<'a> {
    gpu: &'a Gpu,
    shots: Shots,
    doc: &'a Doc,
    facts: &'a Facts,
    pics: Vec<Pic>,
}

impl Maker<'_> {
    /// Some layers alone on a see-through page.
    fn some(&mut self, layers: Vec<Layer>, bg: Vec<Ink>, (w, h): (f32, f32), scale: f32, ms: i64) -> Result<Pic, String> {
        let d = Doc { bg, w, h, layers, ..Doc { layers: vec![], ..self.doc.clone() } };
        self.shots.take(self.gpu, &d, ((w * scale).ceil() as u32).max(1), ((h * scale).ceil() as u32).max(1), ms, self.facts)
    }
    fn keep(&mut self, p: Pic) -> usize {
        self.pics.push(p);
        self.pics.len() - 1
    }

    /// The design as a drawing program for a window of `pw` × `ph` dots.
    fn program(&mut self, pw: f32, ph: f32, fine: f32) -> Result<Vec<Value>, String> {
        const STEPS: i32 = 48;
        const CELLS: i64 = 24;
        let d = self.doc;
        let k = (pw / d.w).min(ph / d.h);
        let (ox, oy) = ((pw - d.w * k) / 2.0, (ph - d.h * k) / 2.0);
        let whole = json!([ox, oy, ox + d.w * k, oy + d.h * k]);
        let sec = d.dur as f32 / 1000.0;
        // 0..1 through the loop; there and back takes twice as long
        let t = if d.looping == "swing" { json!(["SEC", sec * 2.0, "MOD", sec, "SUB", "ABS", sec, "DIV", -1, "MUL", 1, "ADD"]) } else { json!(["SEC", sec, "MOD", sec, "DIV"]) };
        let mut ops = vec![json!(["let", "t", t])];
        let mut pile: Vec<Layer> = vec![];
        let mut first = true;
        let mut names = 0;
        let layers: Vec<Layer> = d.layers.iter().filter(|l| l.on).cloned().chain([Layer { on: false, ..Default::default() }]).collect();
        for l in layers {
            if l.on && !l.moves() {
                pile.push(l);
                continue;
            }
            if !pile.is_empty() || (first && d.bg.iter().any(|c| c.3 > 0)) {
                let bg = if first { d.bg.clone() } else { vec![Ink::CLEAR] };
                let p = self.some(std::mem::take(&mut pile), bg, (d.w, d.h), k * fine, 0)?;
                let n = self.keep(p);
                ops.push(json!(["pic", n, whole[0], whole[1], whole[2], whole[3]]));
            }
            first = false;
            if !l.on {
                break;
            }
            let big = ["sx", "sy"].iter().map(|p| l.keys.get(*p).map_or(l.base(p).abs(), |k| k.iter().fold(0f32, |a, q| a.max(q.1.abs())))).fold(0.05f32, f32::max);
            let mut own = Layer { x: l.w / 2.0, y: l.h / 2.0, sx: 1.0, sy: 1.0, r: 0.0, o: 1.0, ax: 0.5, ay: 0.5, mask: false, ..l.clone() };
            for p in ["x", "y", "sx", "sy", "r", "o"] {
                own.keys.remove(p);
            }
            let changes = own.moves();
            let mut val = |p: &str, f: &dyn Fn(f32) -> f32| -> Value {
                if l.keys.get(p).is_none_or(|k| k.len() < 2) {
                    return json!(f(l.val(p, 0)));
                }
                names += 1;
                let n = format!("a{names}");
                let v: Vec<f32> = (0..=STEPS).map(|i| f(l.val(p, d.dur * i / STEPS))).collect();
                ops.push(json!(["arr", n, v]));
                json!([format!("@{n}"), "@t", "SPLINE"])
            };
            let place = (val("x", &|v| ox + v * k), val("y", &|v| oy + v * k), val("r", &|v| v), val("sx", &|v| v), val("sy", &|v| v), val("o", &|v| v.clamp(0.0, 1.0)));
            let see = place.5.as_f64() != Some(1.0);
            ops.push(json!(["save"]));
            ops.push(json!(["move", place.0, place.1]));
            ops.push(json!(["turn", place.2]));
            ops.push(json!(["size", place.3, place.4]));
            if see {
                ops.push(json!(["see", place.5]));
            }
            let (w, h) = (l.w * k, l.h * k);
            // the box lies around the point it turns about
            let (x0, y0) = (-w * l.ax, -h * l.ay);
            if !changes {
                let p = self.some(vec![own], vec![Ink::CLEAR], (l.w, l.h), k * big * fine, 0)?;
                let n = self.keep(p);
                ops.push(json!(["pic", n, x0, y0, x0 + w, y0 + h]));
            } else {
                // what changes its looks becomes a sheet of 6 × 4 small pictures
                let cell = (k * big).min(220.0 / l.w.max(l.h)) * fine;
                let (cw, ch) = (((l.w * cell).ceil() as u32).max(1), ((l.h * cell).ceil() as u32).max(1));
                let mut sheet = Pic::new(cw * 6, ch * 4);
                for i in 0..CELLS {
                    let p = self.some(vec![own.clone()], vec![Ink::CLEAR], (l.w, l.h), cell, d.dur as i64 * i / CELLS)?;
                    sheet.put(&p, (i % 6) as u32 * cw, (i / 6) as u32 * ch);
                }
                let n = self.keep(sheet);
                names += 1;
                let (a, x, y) = (format!("n{names}"), format!("x{names}"), format!("y{names}"));
                ops.push(json!(["let", a, ["@t", CELLS, "MUL", "FLOOR", CELLS - 1, "MIN"]]));
                ops.push(json!(["let", x, [format!("@{a}"), 6, "MOD", cw, "MUL"]]));
                ops.push(json!(["let", y, [format!("@{a}"), 6, "DIV", "FLOOR", ch, "MUL"]]));
                let (x, y) = (format!("@{x}"), format!("@{y}"));
                ops.push(json!(["part", n, x, y, [x, cw, "ADD"], [y, ch, "ADD"], x0, y0, x0 + w, y0 + h]));
            }
            if see {
                ops.push(json!(["see", 1]));
            }
            ops.push(json!(["restore"]));
        }
        Ok(ops)
    }
}

/// Everything the phone needs to show the widget, and the pictures for it.
pub fn plan(gpu: &Gpu, files: &Path, o: &Order, facts: &Facts) -> Result<(Value, Vec<Pic>), String> {
    let (project, w) = design(files, o.id, &o.kind).ok_or("no design")?;
    let mut doc = store::load(files, &project)?;
    // a drawn scene stands still in a widget; its light is new whenever the widget is
    for l in doc.layers.iter_mut().filter(|l| l.kind == "scene") {
        l.speed = 0.0;
    }
    let icon = o.kind == "icon" || !w.app.is_empty();
    let sizes: Vec<(f32, f32)> = o.sizes.iter().map(|s| (s.0.clamp(20.0, 2000.0), s.1.clamp(20.0, 2000.0))).take(4).collect();
    if sizes.is_empty() {
        return Err("no size".into());
    }
    let den = if o.density > 0.1 { o.density } else { 2.0 };
    let room = o.most.max(20_000.0) / sizes.len() as f32;
    let moves = doc.moves();
    // the phone's own clock can write simple times; whatever lies above one stays above it
    let clocks: Vec<bool> = doc.layers.iter().map(|l| l.on && l.kind == "text" && l.keys.is_empty() && l.bind.is_empty() && pattern(&l.live).is_some()).collect();
    let mut m = Maker { gpu, shots: Shots::new(store::dir(files, &project)), doc: &doc, facts, pics: vec![] };
    let tap = if icon && !w.app.is_empty() {
        json!({"app": w.app})
    } else if icon {
        json!({"setup": o.id})
    } else if !doc.tap.is_empty() {
        json!({"tap": doc.tap})
    } else if doc.layers.iter().any(|l| l.on && l.live.contains("mm")) {
        json!({"alarms": 1})
    } else {
        json!({"open": project})
    };
    let mut views = vec![];
    for (sw, sh) in sizes {
        if icon {
            // in one cell it is as big as the icons beside it; a widget pulled larger shows a larger picture
            let side = if sw < 110.0 && sh < 130.0 { 56.0 } else { 9999.0 };
            let under = if w.label.is_empty() { 0.0 } else { 22.0 };
            let k = (sw / doc.w).min((sh - under) / doc.h).min(side / doc.w.max(doc.h)).max(0.01);
            let (dw, dh) = (doc.w * k * den, doc.h * k * den);
            let f = (room / (dw * dh)).sqrt().min(1.0);
            let p = m.shots.take(gpu, &doc, (dw * f) as u32, (dh * f) as u32, 0, facts)?;
            let n = m.keep(p);
            views.push(json!({"w": sw, "h": sh, "icon": [n, doc.w * k, doc.h * k]}));
            continue;
        }
        if moves && o.plays {
            let ops = m.program((sw * den).floor().max(1.0), (sh * den).floor().max(1.0), if o.fine > 0.0 { o.fine.min(1.0) } else { 1.0 })?;
            views.push(json!({"w": sw, "h": sh, "play": ops}));
            continue;
        }
        let k = (sw / doc.w).min(sh / doc.h);
        let (ox, oy) = ((sw - doc.w * k) / 2.0, (sh - doc.h * k) / 2.0);
        let (dw, dh) = (doc.w * k * den, doc.h * k * den);
        if moves {
            // older phones turn a few pictures like pages
            const PAGES: usize = 16;
            let f = (260.0 / dw).min((room / PAGES as f32 / (dw * dh)).sqrt()).min(1.0);
            let mut film = vec![];
            for i in 0..PAGES {
                let p = m.shots.take(gpu, &doc, ((dw * f) as u32).max(1), ((dh * f) as u32).max(1), doc.dur as i64 * i as i64 / PAGES as i64, facts)?;
                film.push(m.keep(p));
            }
            views.push(json!({"w": sw, "h": sh, "film": film, "every": (doc.dur / PAGES as i32).max(60)}));
            continue;
        }
        // pictures and clock texts in turn, from the back to the front
        let many = clocks.iter().filter(|c| **c).count().min(8);
        let f = (room / (many as f32 + 1.0) / (dw * dh)).sqrt().min(1.0);
        let mut parts = vec![];
        let mut pile: Vec<Layer> = vec![];
        let mut first = true;
        let mut left = 8;
        for (i, l) in doc.layers.iter().enumerate() {
            if !l.on {
                continue;
            }
            if !clocks[i] || left == 0 {
                pile.push(l.clone());
                continue;
            }
            left -= 1;
            if first || !pile.is_empty() {
                let p = m.some(std::mem::take(&mut pile), if first { doc.bg.clone() } else { vec![Ink::CLEAR] }, (doc.w, doc.h), k * den * f, 0)?;
                parts.push(json!({"pic": m.keep(p), "x": ox, "y": oy, "w": doc.w * k, "h": doc.h * k}));
                first = false;
            }
            let q = l.place(0);
            let size = l.size * q.sy * k;
            // the words may grow wider than now: they get all the room there is on their side
            let (wide, x) = match l.align.as_str() {
                "left" => (doc.w - (q.x - l.w * q.ax * q.sx), q.x - l.w * q.ax * q.sx),
                "right" => (q.x + l.w * (1.0 - q.ax) * q.sx, 0.0),
                _ => {
                    let mid = q.x + l.w * (0.5 - q.ax) * q.sx;
                    let half = mid.min(doc.w - mid).max(l.w * q.sx / 2.0);
                    (half * 2.0, mid - half)
                }
            };
            let mid = q.y + l.h * (0.5 - q.ay) * q.sy;
            parts.push(json!({"time": pattern(&l.live), "x": ox + x * k, "y": oy + mid * k - size * 0.8, "w": wide * k, "h": size * 1.6,
                "size": size, "c": argb(l.fill), "o": q.o, "r": q.r, "weight": l.weight, "align": l.align}));
        }
        if first || !pile.is_empty() {
            let p = m.some(pile, if first { doc.bg.clone() } else { vec![Ink::CLEAR] }, (doc.w, doc.h), k * den * f, 0)?;
            parts.push(json!({"pic": m.keep(p), "x": ox, "y": oy, "w": doc.w * k, "h": doc.h * k}));
        }
        views.push(json!({"w": sw, "h": sh, "parts": parts}));
    }
    let sizes: Vec<_> = m.pics.iter().map(|p| json!([p.w, p.h])).collect();
    let lives = doc.lives() && doc.layers.iter().zip(&clocks).any(|(l, c)| l.lives() && !*c);
    Ok((json!({"project": project, "name": doc.name, "label": w.label, "tap": tap, "views": views, "pics": sizes, "lives": lives}), m.pics))
}

/// The page around a widget's design as the home screen would show it, for the app's own pages.
pub fn still(gpu: &Gpu, files: &Path, project: &str, w: u32, h: u32, facts: &Facts) -> Result<Pic, String> {
    page::picture(gpu, &store::dir(files, project), &store::load(files, project)?, w, h, 0, facts)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn hands_simple_times_to_the_phone() {
        assert_eq!(pattern("HH:mm").as_deref(), Some("HH':'mm"));
        assert_eq!(pattern("{H:mm} o'clock").as_deref(), Some("H':'mm' o''clock'"));
        assert_eq!(pattern("{battery}%"), None);
        assert_eq!(pattern("hello"), None);
    }
}
