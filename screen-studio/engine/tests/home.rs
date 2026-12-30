//! What the home screen plays by itself has to look like the design in the app at any time of the day. This plays the drawing programs here and compares.
use salt::{
    ask,
    doc::*,
    gpu::Gpu,
    live::{Facts, Now},
    page,
    raster::Pic,
    ready::{self, Look, Own},
    state, store, widget,
};
use serde_json::{Value, json};
use std::{collections::HashMap, path::PathBuf, sync::Arc};
use tiny_skia as sk;

fn gpu() -> Arc<Gpu> {
    Gpu::open(Gpu::instance(false), None).expect("graphics").shared()
}
fn save(p: &Pic, name: &str) {
    if let Ok(d) = std::env::var("SALT_OUT") {
        std::fs::create_dir_all(PathBuf::from(&d).join("home")).unwrap();
        image::RgbaImage::from_raw(p.w, p.h, p.px.clone()).unwrap().save(PathBuf::from(d).join("home").join(name)).unwrap();
    }
}
fn folder(name: &str) -> PathBuf {
    let f = std::env::temp_dir().join(format!("salt-home-{name}"));
    let _ = std::fs::remove_dir_all(&f);
    std::fs::create_dir_all(f.join("cache")).unwrap();
    ask::ask(&|| Err("not yet".into()), &json!({"ask": "begin", "files": f, "cache": f.join("cache"), "w": 1080, "h": 2340})).unwrap();
    f
}

#[derive(Clone, Debug)]
enum V {
    N(f32),
    A(Vec<f32>),
}
/// The phone's part: works out the sums and draws.
struct Player<'a> {
    now: Now,
    names: HashMap<String, V>,
    pics: &'a [Pic],
    at: sk::Transform,
    kept: Vec<sk::Transform>,
    see: f32,
    ink: (sk::Color, f32),
    out: sk::Pixmap,
}
impl Player<'_> {
    fn word(&self, x: &Value) -> V {
        let n = &self.now;
        if let Some(v) = x.as_f64() {
            return V::N(v as f32);
        }
        let s = x.as_str().unwrap_or_else(|| panic!("{x}"));
        let min = (n.h * 60 + n.mi) as f32;
        match s {
            "SEC" => V::N((n.mi * 60 + n.s) as f32 + n.ms as f32 / 1000.0),
            "SECS" => V::N((n.mi * 60 + n.s) as f32),
            "MINS" => V::N(min),
            "WDAY" => V::N(if n.wd == 0 { 7.0 } else { n.wd as f32 }),
            "DAY" => V::N(n.d as f32),
            "MONTH" => V::N(n.mo as f32),
            _ => self.names[s.strip_prefix('@').unwrap_or_else(|| panic!("{s}"))].clone(),
        }
    }
    fn v(&self, x: &Value) -> f32 {
        let Some(a) = x.as_array() else {
            let V::N(n) = self.word(x) else { panic!("{x}") };
            return n;
        };
        assert!(a.len() <= 32, "a sum has at most 32 parts: {x}");
        let mut st: Vec<V> = vec![];
        for x in a {
            let op = x.as_str().filter(|s| !s.starts_with('@') && !matches!(*s, "SEC" | "SECS" | "MINS" | "WDAY" | "DAY" | "MONTH"));
            let Some(op) = op else {
                st.push(self.word(x));
                continue;
            };
            let mut pop = || match st.pop() {
                Some(V::N(n)) => n,
                o => panic!("{o:?} in {a:?}"),
            };
            let b = pop();
            let r = match op {
                "FLOOR" => b.floor(),
                "ABS" => b.abs(),
                "SPLINE" => {
                    let Some(V::A(t)) = st.pop() else { panic!("no table in {a:?}") };
                    let p = b.clamp(0.0, 1.0) * (t.len() - 1) as f32;
                    let i = (p as usize).min(t.len() - 2);
                    t[i] + (t[i + 1] - t[i]) * (p - i as f32)
                }
                _ => {
                    let a = pop();
                    match op {
                        "MOD" => a % b,
                        "ADD" => a + b,
                        "SUB" => a - b,
                        "MUL" => a * b,
                        "DIV" => a / b,
                        "MIN" => a.min(b),
                        o => panic!("{o}"),
                    }
                }
            };
            st.push(V::N(r));
        }
        let [V::N(n)] = st[..] else { panic!("{a:?} leaves {st:?}") };
        n
    }
    fn piece(&mut self, n: usize, s: [f32; 4], d: [f32; 4]) {
        let p = &self.pics[n];
        assert!(s[0] > -0.1 && s[1] > -0.1 && s[2] < p.w as f32 + 0.1 && s[3] < p.h as f32 + 0.1, "{s:?} of {}x{}", p.w, p.h);
        let src = sk::PixmapRef::from_bytes(&p.px, p.w, p.h).unwrap();
        let (kx, ky) = ((d[2] - d[0]) / (s[2] - s[0]), (d[3] - d[1]) / (s[3] - s[1]));
        let t = sk::Transform::from_row(kx, 0.0, 0.0, ky, d[0] - s[0] * kx, d[1] - s[1] * ky);
        let paint = sk::Paint { shader: sk::Pattern::new(src, sk::SpreadMode::Pad, sk::FilterQuality::Bilinear, self.see, t), ..Default::default() };
        if let Some(r) = sk::Rect::from_ltrb(d[0], d[1], d[2], d[3]) {
            self.out.fill_rect(r, &paint, self.at, None);
        }
    }
    fn run(&mut self, ops: &[Value]) {
        for o in ops {
            let o = o.as_array().unwrap();
            let f = |n: usize| self.v(&o[n]);
            match o[0].as_str().unwrap() {
                "let" => {
                    let v = f(2);
                    self.names.insert(o[1].as_str().unwrap().into(), V::N(v));
                }
                "arr" => {
                    let a = o[2].as_array().unwrap().iter().map(|v| v.as_f64().unwrap() as f32).collect::<Vec<_>>();
                    assert!(a.len() > 1 && a.len() <= 200);
                    self.names.insert(o[1].as_str().unwrap().into(), V::A(a));
                }
                "pic" => {
                    let n = o[1].as_u64().unwrap() as usize;
                    let (w, h) = (self.pics[n].w as f32, self.pics[n].h as f32);
                    let d = [f(2), f(3), f(4), f(5)];
                    self.piece(n, [0.0, 0.0, w, h], d);
                }
                "part" => {
                    let (s, d) = ([f(2), f(3), f(4), f(5)], [f(6), f(7), f(8), f(9)]);
                    self.piece(o[1].as_u64().unwrap() as usize, s, d);
                }
                "save" => self.kept.push(self.at),
                "restore" => self.at = self.kept.pop().unwrap(),
                "move" => self.at = self.at.pre_translate(f(1), f(2)),
                "turn" => self.at = self.at.pre_concat(sk::Transform::from_rotate(f(1))),
                "size" => self.at = self.at.pre_scale(f(1), f(2)),
                "see" => self.see = f(1),
                "ink" if o.len() == 1 => self.ink = (sk::Color::BLACK, 0.0),
                "ink" => {
                    let c = o[1].as_i64().unwrap() as u32;
                    self.ink = (sk::Color::from_rgba8((c >> 16) as u8, (c >> 8) as u8, c as u8, (f(2) * 255.0).round() as u8), f(3));
                }
                op @ ("rect" | "oval" | "arc") => {
                    let (l, t, r, b) = (f(1), f(2), f(3), f(4));
                    let mut paint = sk::Paint { anti_alias: true, ..Default::default() };
                    paint.set_color(self.ink.0);
                    if op == "arc" {
                        let (from, sweep) = (f(5).to_radians(), f(6).to_radians());
                        let (cx, cy, rx, ry) = ((l + r) / 2.0, (t + b) / 2.0, (r - l) / 2.0, (b - t) / 2.0);
                        let mut p = sk::PathBuilder::new();
                        for i in 0..=200 {
                            let a = from + sweep * i as f32 / 200.0;
                            let (x, y) = (cx + rx * a.cos(), cy + ry * a.sin());
                            if i == 0 { p.move_to(x, y) } else { p.line_to(x, y) }
                        }
                        let s = sk::Stroke { width: self.ink.1, line_cap: sk::LineCap::Round, ..Default::default() };
                        if sweep.abs() > 1e-4 {
                            self.out.stroke_path(&p.finish().unwrap(), &paint, &s, self.at, None);
                        }
                    } else {
                        let mut q = Layer::new(1, "shape", "", 0.0, 0.0, r - l, b - t);
                        q.shape = op.into();
                        if op == "rect" {
                            q.round = f(5);
                        }
                        let p = salt::raster::shape_path(&q).unwrap();
                        self.out.fill_path(&p, &paint, sk::FillRule::Winding, self.at.pre_translate(l, t), None);
                    }
                }
                "say" => {}
                op => panic!("{op}"),
            }
        }
        assert!(self.kept.is_empty() && self.see == 1.0 && self.ink.1 == 0.0);
    }
}
fn play(ops: &[Value], pics: &[Pic], w: u32, h: u32, now: Now) -> Pic {
    let mut p = Player {
        now,
        names: HashMap::new(),
        pics,
        at: sk::Transform::identity(),
        kept: vec![],
        see: 1.0,
        ink: (sk::Color::BLACK, 0.0),
        out: sk::Pixmap::new(w, h).unwrap(),
    };
    p.run(ops);
    Pic { w, h, px: p.out.take() }
}

/// The largest difference that 12 × 12 dots have on average, and where.
fn differs(a: &Pic, b: &Pic) -> (f32, u32, u32) {
    assert_eq!((a.w, a.h), (b.w, b.h));
    let mut worst = (0f32, 0, 0);
    for y in (0..a.h.saturating_sub(11)).step_by(6) {
        for x in (0..a.w.saturating_sub(11)).step_by(6) {
            let mut sum = [0i64; 4];
            for v in 0..12 {
                for u in 0..12 {
                    let i = (((y + v) * a.w + x + u) * 4) as usize;
                    for (n, s) in sum.iter_mut().enumerate() {
                        *s += a.px[i + n] as i64 - b.px[i + n] as i64;
                    }
                }
            }
            let d = sum.iter().map(|s| s.abs()).max().unwrap() as f32 / 144.0;
            if d > worst.0 {
                worst = (d, x, y);
            }
        }
    }
    worst
}
fn beside(a: &Pic, b: &Pic) -> Pic {
    let mut o = Pic::new(a.w * 2 + 8, a.h);
    o.px.chunks_exact_mut(4).for_each(|p| p.copy_from_slice(&[120, 140, 160, 255]));
    for (p, x) in [(a, 0), (b, a.w + 8)] {
        for y in 0..p.h {
            for u in 0..p.w {
                let (i, j) = (((y * p.w + u) * 4) as usize, ((y * o.w + x + u) * 4) as usize);
                let left = 255 - p.px[i + 3] as u32;
                for n in 0..3 {
                    o.px[j + n] = (p.px[i + n] as u32 + o.px[j + n] as u32 * left / 255).min(255) as u8;
                }
            }
        }
    }
    o
}

fn plays_like_the_design(name: &str, thai: bool, style: usize) {
    let (g, f) = (gpu(), folder(name));
    let at = |mo: i32, d: i32, wd: i32, h: i32, mi: i32, s: i32| Now { y: 2026, mo, d, wd, h, mi, s, ms: 0 };
    let zones = [("Asia/Tokyo".to_string(), 32_400i64), ("Europe/London".into(), 0), ("America/New_York".into(), -18_000)].into_iter().collect();
    let facts = |now: Now| Facts {
        now,
        thai,
        tz: 25_200,
        battery: Some(76),
        storage: Some(40),
        memory: Some(55),
        alarm: Some(now.days() * 86_400_000 + 23_400_000),
        zones,
        ..Default::default()
    };
    let made = at(12, 30, 3, 10, 9, 0);
    let base = facts(made);
    let look = Look { style, thai, ..Default::default() };
    let (mut played, mut bad) = (0, vec![]);
    let only = std::env::var("ONLY").unwrap_or_default();
    let mut id = 0;
    for r in ready::ALL.iter().filter(|r| only.is_empty() || r.key == only) {
        for size in r.sizes {
            id += 1;
            let own = Own { hand: id % 2 == 0, twelve: id % 3 == 0, ..Default::default() };
            let doc = r.make(size, &look, &own);
            let project = store::create(&f, &doc).unwrap();
            state::change(|s| s.widgets.insert(id, state::Widget { project: project.clone(), kind: size.to_string(), ..Default::default() }));
            // whole dots, so that both pictures have the same edges
            let k = if *size == "icon" { 0.48 } else { 0.3 };
            let (sw, sh) = (doc.w * k, doc.h * k);
            let order = widget::Order { id, kind: size.to_string(), sizes: vec![(sw, sh)], density: 2.0, most: 3_000_000.0, plays: true, fine: 1.0 };
            let (v, pics) = widget::plan(&g, &f, &order, &base).unwrap();
            let Some(ops) = v["views"][0]["play"].as_array() else { continue };
            played += 1;
            let still = v["lives"] == false;
            for (n, t) in [made, at(12, 30, 3, 10, 9, 41), at(1, 3, 0, 0, 0, 7), at(9, 27, 0, 23, 57, 30), at(5, 11, 1, 12, 34, 56), at(8, 20, 4, 16, 5, 10)]
                .into_iter()
                .enumerate()
            {
                if n > 0 && !still {
                    break;
                }
                let (w, h) = ((sw * 2.0).round() as u32, (sh * 2.0).round() as u32);
                let a = play(ops, &pics, w, h, t);
                // what moves is seen in as many steps as the program has pictures of it
                let gone = ((t.mi * 60 + t.s) as i64 * 1000).rem_euclid(doc.dur.max(1) as i64);
                let ms = if doc.moves() { gone * 24 / doc.dur as i64 * doc.dur as i64 / 24 } else { 0 };
                let b = page::picture(&g, &store::dir(&f, &project), &doc, w, h, ms, &Facts { now: t, ..base.clone() }).unwrap();
                let (d, x, y) = differs(&a, &b);
                if d > 24.0 || (n == 0 && std::env::var("LOOK").is_ok()) {
                    save(&beside(&a, &b), &format!("{name}-{}-{size}-{n}.png", r.key));
                }
                if d > 24.0 {
                    bad.push(format!("{} {size} at {}:{:02} on {}.{}.: {d:.1} at {x},{y}", r.key, t.h, t.mi, t.d, t.mo));
                }
            }
        }
    }
    println!("{name}: {played} programs");
    assert!(bad.is_empty(), "{} differ:\n{}", bad.len(), bad.join("\n"));
}
#[test]
fn plays_white_in_english() {
    plays_like_the_design("white", false, 0);
}
#[test]
fn plays_ink_in_thai() {
    plays_like_the_design("ink", true, 4);
}
#[test]
fn plays_without_a_card() {
    plays_like_the_design("clear", false, 1);
}

/// Pictures for the phone's list of widgets, one for every size: `PREVIEWS=<folder> cargo test --test home -- --ignored`.
#[test]
#[ignore]
fn draws_the_previews() {
    let to = PathBuf::from(std::env::var("PREVIEWS").expect("PREVIEWS"));
    let (g, f) = (gpu(), folder("previews"));
    let still = Facts { battery: Some(76), storage: Some(40), memory: Some(55), alarm: Some(Facts::still().now.days() * 86_400_000 + 109_800_000), ..Facts::still() };
    for (key, size, style, w) in
        [("today", "wide", 0, 640), ("hands", "small", 0, 400), ("time", "bar", 0, 640), ("battery", "half", 0, 400), ("time", "big", 0, 640), ("stack", "tall", 0, 400)]
    {
        let r = ready::find(key).unwrap();
        let size = if r.sizes.contains(&size) { size } else { panic!("{key} has no {size}: {:?}", r.sizes) };
        let d = r.make(size, &Look { style, ..Default::default() }, &Own::default());
        let id = store::create(&f, &d).unwrap();
        let p = page::picture(&g, &store::dir(&f, &id), &d, w, (w as f32 * d.h / d.w).round() as u32, 0, &still).unwrap();
        std::fs::write(to.join(format!("pv_{size}.png")), p.png().unwrap()).unwrap();
    }
}
