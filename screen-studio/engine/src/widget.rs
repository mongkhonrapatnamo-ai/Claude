//! What a widget on the home screen is made of. The phone's side only puts together what is listed here: pictures, clock texts, places to tap
//! and, for widgets that move by themselves, a small drawing program that the home screen plays while the app sleeps.

use crate::{
    doc::{Doc, Ink, Layer},
    gpu::Gpu,
    live::{self, Facts, Piece, Token},
    moving::{self, Program},
    page::{self, Shots},
    raster::Pic,
    state, store,
};
use serde_json::{Value, json};
use std::{
    hash::{Hash, Hasher},
    path::Path,
};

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

pub fn argb(c: Ink) -> i64 {
    ((c.3 as i64) << 24 | (c.0 as i64) << 16 | (c.1 as i64) << 8 | c.2 as i64) as i32 as i64
}

/// The words as the phone's own clock text understands them and the zone they are meant for, or None when only we can write them.
pub fn pattern(live: &str) -> Option<(String, String)> {
    let mut out = String::new();
    let quote = |s: &str| if s.is_empty() { String::new() } else { format!("'{}'", s.replace('\'', "''")) };
    let mut place: Option<String> = None;
    for p in live::pieces(live) {
        match p {
            Piece::Said(s) => out += &quote(&s),
            Piece::Time(p, false, z) if place.as_ref().is_none_or(|q| *q == z) => {
                for t in live::tokens(&p) {
                    match t {
                        Token::Text(s) => out += &quote(&s),
                        Token::Part(c, n) if "yMdEHhmsa".contains(c) => {
                            out.extend(std::iter::repeat_n(c, n));
                            place = Some(z.clone());
                        }
                        _ => return None,
                    }
                }
            }
            _ => return None,
        }
    }
    Some((out, place?))
}

/// Takes the pictures that a widget is put together from.
pub struct Maker<'a> {
    gpu: &'a Gpu,
    shots: Shots,
    pub doc: &'a Doc,
    pub facts: &'a Facts,
    pub pics: Vec<Pic>,
}

impl Maker<'_> {
    /// Some layers alone on a see-through page.
    pub fn some(&mut self, layers: Vec<Layer>, bg: Vec<Ink>, (w, h): (f32, f32), scale: f32, ms: i64) -> Result<Pic, String> {
        let d = Doc { bg, w, h, layers, ..Doc { layers: vec![], ..self.doc.clone() } };
        let dots = |v: f32| ((v * scale - 0.01).ceil() as u32).max(1);
        self.shots.take(self.gpu, &d, dots(w), dots(h), ms, self.facts)
    }
    pub fn keep(&mut self, p: Pic) -> usize {
        self.pics.push(p);
        self.pics.len() - 1
    }
}

type Spot = [f32; 4];
fn over(a: &Spot, b: &Spot, more: f32) -> bool {
    a[0] < b[2] + more && b[0] < a[2] + more && a[1] < b[3] + more && b[1] < a[3] + more
}
/// Where a tap does something of its own: what it does and the box (left, top, right, bottom) around everything that belongs to it, from the back to the front.
fn spots(d: &Doc, f: &Facts) -> Vec<(String, Spot)> {
    let mut out: Vec<(String, Spot)> = vec![];
    for l in d.layers.iter().filter(|l| l.on && !l.tap.is_empty()) {
        let l = page::bound(l, f);
        let p = l.place(0);
        let (s, c) = p.r.to_radians().sin_cos();
        let mut b = [f32::MAX, f32::MAX, f32::MIN, f32::MIN];
        for (u, v) in [(0.0, 0.0), (1.0, 0.0), (0.0, 1.0), (1.0, 1.0)] {
            let (dx, dy) = ((u - p.ax) * l.w * p.sx, (v - p.ay) * l.h * p.sy);
            let (x, y) = ((p.x + dx * c - dy * s).clamp(0.0, d.w), (p.y + dx * s + dy * c).clamp(0.0, d.h));
            b = [b[0].min(x), b[1].min(y), b[2].max(x), b[3].max(y)];
        }
        // a picture and the words under it are one thing
        while let Some(i) = out.iter().position(|(t, o)| *t == l.tap && over(o, &b, 30.0)) {
            let o = out.remove(i).1;
            b = [b[0].min(o[0]), b[1].min(o[1]), b[2].max(o[2]), b[3].max(o[3])];
        }
        if b[2] - b[0] > 1.0 && b[3] - b[1] > 1.0 {
            out.push((l.tap.clone(), b));
        }
    }
    out
}
/// Cuts boxes that lie on each other into pieces that don't: the one in front keeps all of its own.
fn apart(all: Vec<(usize, Spot)>) -> Vec<(usize, Spot)> {
    let mut out: Vec<(usize, Spot)> = vec![];
    for (n, b) in all.into_iter().rev() {
        let mut left = vec![b];
        for (_, t) in &out {
            left = left
                .into_iter()
                .flat_map(|b| {
                    if !over(&b, t, 0.0) {
                        return vec![b];
                    }
                    let (y0, y1) = (b[1].max(t[1]), b[3].min(t[3]));
                    vec![[b[0], b[1], b[2], y0], [b[0], y1, b[2], b[3]], [b[0], y0, t[0], y1], [t[2], y0, b[2], y1]]
                })
                .filter(|b| b[2] - b[0] >= 1.0 && b[3] - b[1] >= 1.0)
                .collect();
        }
        out.extend(left.into_iter().map(|b| (n, b)));
    }
    out
}

/// A drawn scene stands still in a widget; its light is new whenever the widget is.
fn quiet(mut d: Doc) -> Doc {
    for l in d.layers.iter_mut().filter(|l| l.kind == "scene") {
        l.speed = 0.0;
    }
    d
}
/// Whether the home screen plays it by itself. An icon is worth that only when something in it goes on all the time.
fn plays(d: &Doc, f: &Facts, can: bool, icon: bool) -> bool {
    can && !state::get().notes.contains_key("simple") && (d.moves() || d.layers.iter().any(|l| if icon { moving::often(l, f) } else { moving::goes(l, f) }))
}
/// The phone's own clock can write simple times: such texts need nobody.
fn clock(l: &Layer) -> bool {
    l.on && l.kind == "text" && l.keys.is_empty() && l.bind.is_empty() && pattern(&l.live).is_some()
}
/// Changes when a widget has to be made anew: a number for everything in it that nobody keeps up on the home screen.
pub fn mark(files: &Path, id: i32, kind: &str, can: bool, f: &Facts) -> Option<u64> {
    let (project, w) = design(files, id, kind)?;
    let d = quiet(store::load(files, &project).ok()?);
    let plays = plays(&d, f, can, kind == "icon" || !w.app.is_empty());
    let mut h = std::collections::hash_map::DefaultHasher::new();
    (&project, plays, f.thai).hash(&mut h);
    let n = f.now;
    for l in d.layers.iter().filter(|l| l.lives()) {
        match l.kind.as_str() {
            "scene" => (n.d, n.h, n.mi / 15).hash(&mut h),
            "month" | "moon" => (n.y, n.mo, n.d, f.monday).hash(&mut h),
            "dots" => (n.y, n.mo, n.d, n.h, f.monday).hash(&mut h),
            _ => {}
        }
        if l.src.starts_with("live:") {
            f.song.as_ref().map(|s| s.stamp).hash(&mut h);
        }
        if plays {
            moving::rest(l, f).hash(&mut h);
        } else if !clock(l) {
            live::words(&l.live, f).hash(&mut h);
            for b in l.bind.values() {
                ((f.part(&b.src) * 500.0) as i32, f.ink(&b.src).map(argb)).hash(&mut h);
            }
        }
    }
    Some(h.finish() >> 12)
}

/// Everything the phone needs to show the widget, and the pictures for it.
pub fn plan(gpu: &Gpu, files: &Path, o: &Order, facts: &Facts) -> Result<(Value, Vec<Pic>), String> {
    let (project, w) = design(files, o.id, &o.kind).ok_or("no design")?;
    let doc = quiet(store::load(files, &project)?);
    let icon = o.kind == "icon" || !w.app.is_empty();
    let sizes: Vec<(f32, f32)> = o.sizes.iter().map(|s| (s.0.clamp(20.0, 2000.0), s.1.clamp(20.0, 2000.0))).take(4).collect();
    if sizes.is_empty() {
        return Err("no size".into());
    }
    let den = if o.density > 0.1 { o.density } else { 2.0 };
    let fine = if o.fine > 0.0 { o.fine.min(1.0) } else { 1.0 };
    let room = o.most.max(20_000.0) / sizes.len() as f32;
    let moves = doc.moves();
    let plays = plays(&doc, facts, o.plays, icon);
    // whatever lies above a clock of the phone's own stays above it
    let clocks: Vec<bool> = doc.layers.iter().map(clock).collect();
    let mut m = Maker { gpu, shots: Shots::new(store::dir(files, &project)), doc: &doc, facts, pics: vec![] };
    let spots = if icon { vec![] } else { spots(&doc, facts) };
    let whole = if icon && !w.app.is_empty() {
        json!({"app": w.app})
    } else if icon {
        json!({"setup": o.id})
    } else if !doc.tap.is_empty() {
        json!({"tap": doc.tap})
    } else if !spots.is_empty() {
        Value::Null
    } else if doc.layers.iter().any(|l| l.on && l.live.contains("mm")) {
        json!({"tap": "alarms"})
    } else {
        json!({"open": project})
    };
    // a calendar that shows plans but may not look at them leads to where it is allowed
    let asks = facts.events.is_none() && doc.layers.iter().any(|l| l.on && l.live.contains("event"));
    let led = |v: Value| if asks && v["tap"] == "calendar" { json!({"tap": "allow.calendar"}) } else { v };
    // the first is the widget as a whole
    let mut taps = vec![led(whole)];
    let places: Vec<(usize, Spot)> = spots
        .into_iter()
        .map(|(t, b)| {
            let t = led(json!({"tap": t}));
            let n = taps.iter().position(|x| *x == t).unwrap_or(taps.len());
            if n == taps.len() {
                taps.push(t);
            }
            (n, b)
        })
        .collect();
    let mut views = vec![];
    for (sw, sh) in sizes {
        // the page in the middle of the window
        let k = (sw / doc.w).min(sh / doc.h);
        let (ox, oy) = ((sw - doc.w * k) / 2.0, (sh - doc.h * k) / 2.0);
        let (dw, dh) = (doc.w * k * den, doc.h * k * den);
        let placed = |by: f32| places.iter().map(move |(n, b)| (*n, [(ox + b[0] * k) * by, (oy + b[1] * k) * by, (ox + b[2] * k) * by, (oy + b[3] * k) * by]));
        let told = |v: Vec<(usize, Spot)>| v.into_iter().map(|(n, b)| json!([n, b[0], b[1], b[2] - b[0], b[3] - b[1]])).collect::<Vec<_>>();
        // a drawing program hands a tap to everything that lies under the finger, so there nothing may lie on anything else
        let areas = || {
            let all = taps[0].is_object().then_some((0, [0.0, 0.0, sw * den, sh * den]));
            told(apart(all.into_iter().chain(placed(den)).collect()))
        };
        if icon {
            // in one cell it is as big as the icons beside it; a widget pulled larger shows a larger picture
            let side = if sw < 110.0 && sh < 130.0 { 56.0 } else { 9999.0 };
            let under = if w.label.is_empty() { 0.0 } else { 22.0 };
            let k = (sw / doc.w).min((sh - under) / doc.h).min(side / doc.w.max(doc.h)).max(0.01);
            let (iw, ih) = (doc.w * k, doc.h * k);
            if plays {
                let (x, y) = ((sw - iw) / 2.0 * den, (sh - ih - under) / 2.0 * den);
                let mut ops = vec![json!(["save"]), json!(["move", x, y])];
                ops.extend(Program::write(&mut m, iw * den, ih * den, fine)?);
                ops.push(json!(["restore"]));
                if !w.label.is_empty() {
                    ops.push(json!(["say", w.label, sw / 2.0 * den, y + (ih + 12.0) * den, 12.0 * den]));
                }
                views.push(json!({"w": sw, "h": sh, "play": ops, "taps": areas()}));
                continue;
            }
            let (dw, dh) = (iw * den, ih * den);
            let f = (room / (dw * dh)).sqrt().min(1.0);
            let p = m.shots.take(gpu, &doc, (dw * f) as u32, (dh * f) as u32, 0, facts)?;
            let n = m.keep(p);
            views.push(json!({"w": sw, "h": sh, "icon": [n, iw, ih]}));
            continue;
        }
        if plays {
            let ops = Program::write(&mut m, (sw * den).floor().max(1.0), (sh * den).floor().max(1.0), fine)?;
            views.push(json!({"w": sw, "h": sh, "play": ops, "taps": areas()}));
            continue;
        }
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
            let (time, zone) = pattern(&l.live).unwrap_or_default();
            parts.push(json!({"time": time, "zone": zone, "x": ox + x * k, "y": oy + mid * k - size * 0.8, "w": wide * k, "h": size * 1.6,
                "size": size, "c": argb(l.fill), "o": q.o, "r": q.r, "weight": l.weight, "align": l.align}));
        }
        if first || !pile.is_empty() {
            let p = m.some(pile, if first { doc.bg.clone() } else { vec![Ink::CLEAR] }, (doc.w, doc.h), k * den * f, 0)?;
            parts.push(json!({"pic": m.keep(p), "x": ox, "y": oy, "w": doc.w * k, "h": doc.h * k}));
        }
        views.push(json!({"w": sw, "h": sh, "parts": parts, "taps": told(placed(1.0).collect())}));
    }
    let sizes: Vec<_> = m.pics.iter().map(|p| json!([p.w, p.h])).collect();
    let lives = doc.layers.iter().any(|l| if plays { moving::stale(l, facts) } else { l.lives() && !clock(l) });
    Ok((
        json!({"project": project, "name": doc.name, "label": w.label, "taps": taps, "views": views, "pics": sizes, "lives": lives, "mark": mark(files, o.id, &o.kind, o.plays, facts)}),
        m.pics,
    ))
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
        let p = |s| pattern(s).map(|p| p.0);
        assert_eq!(p("HH:mm").as_deref(), Some("HH':'mm"));
        assert_eq!(p("{H:mm} o'clock").as_deref(), Some("H':'mm' o''clock'"));
        assert_eq!(pattern("{HH:mm@Asia/Tokyo}"), Some(("HH':'mm".into(), "Asia/Tokyo".into())));
        for s in ["{battery}%", "hello", "{HH:mm@Asia/Tokyo} {HH:mm}"] {
            assert_eq!(p(s), None);
        }
    }

    #[test]
    fn boxes_do_not_lie_on_each_other() {
        let page = |n, b: [i32; 4]| (n, b.map(|v| v as f32));
        let v = apart(vec![page(0, [0, 0, 100, 50]), page(1, [10, 10, 30, 30]), page(2, [20, 5, 60, 20])]);
        let at = |x: f32, y: f32| v.iter().filter(|(_, b)| x > b[0] && x < b[2] && y > b[1] && y < b[3]).map(|b| b.0).collect::<Vec<_>>();
        for x in 0..100 {
            for y in 0..50 {
                let (x, y) = (x as f32 + 0.5, y as f32 + 0.5);
                let want = if x > 20.0 && x < 60.0 && y > 5.0 && y < 20.0 { 2 } else { (x > 10.0 && x < 30.0 && y > 10.0 && y < 30.0) as usize };
                assert_eq!(at(x, y), [want], "{x} {y}");
            }
        }
    }
}
