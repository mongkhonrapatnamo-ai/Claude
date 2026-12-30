//! Draws a whole project at one moment: background, then every layer from the back to the front.

use crate::{
    clip,
    doc::{Bind, Doc, Ink, Layer, Place},
    gpu::{FORMAT, Gpu, MIXES, Mix, Quad, Tex, Video},
    live::{self, Facts},
    lottie, model,
    raster::{self, Pic},
    scene::{Moment, NAMES, Scene},
    svg,
};
use std::{
    borrow::Cow,
    collections::HashMap,
    hash::{Hash, Hasher},
    path::{Path, PathBuf},
    sync::{Arc, mpsc},
};

/// Page units to target pixels.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Eye {
    pub scale: f32,
    pub x: f32,
    pub y: f32,
}
impl Eye {
    /// Fills the target; what does not fit is cut off evenly.
    pub fn cover(d: &Doc, w: f32, h: f32) -> Eye {
        let s = (w / d.w).max(h / d.h);
        Eye { scale: s, x: (w - d.w * s) / 2.0, y: (h - d.h * s) / 2.0 }
    }
    pub fn fit(d: &Doc, w: f32, h: f32) -> Eye {
        let s = (w / d.w).min(h / d.h);
        Eye { scale: s, x: (w - d.w * s) / 2.0, y: (h - d.h * s) / 2.0 }
    }
}

/// Where and how something is drawn.
pub struct Target<'a> {
    pub view: &'a wgpu::TextureView,
    pub format: wgpu::TextureFormat,
    pub size: (u32, u32),
    /// colour beside the page
    pub clear: Ink,
    /// only this part of it: x, y, width, height
    pub clip: Option<[u32; 4]>,
}
impl<'a> Target<'a> {
    pub fn canvas(t: &'a Tex) -> Target<'a> {
        Target { view: &t.v, format: FORMAT, size: (t.w, t.h), clear: Ink::CLEAR, clip: None }
    }
}

type Films = Result<Vec<Pic>, String>;

enum Kept {
    /// drawn by us: shapes, words, strokes
    Still {
        sig: u64,
        scale: f32,
        pad: f32,
        tex: Tex,
    },
    /// pictures from files; `pad` is the room for their shadow
    Film {
        sig: u64,
        /// for this many dots of each page unit
        scale: f32,
        pad: f32,
        tex: Vec<Tex>,
    },
    /// is being read on another thread
    Soon {
        sig: u64,
        scale: f32,
        from: mpsc::Receiver<Films>,
        old: Option<Vec<Tex>>,
    },
    Solid(Box<model::Shot>),
    Clip(Box<Play>),
    Scene(Box<Show>),
    Flick(Box<Flick>),
    Broken(u64),
}

/// A moving drawing: one picture of it is drawn whenever the next one is due.
struct Flick {
    src: String,
    run: Option<Result<Arc<lottie::Film>, String>>,
    soon: Option<mpsc::Receiver<Result<Arc<lottie::Film>, String>>>,
    tex: Option<Tex>,
    /// which picture of it that is, and everything else that decides how it looks
    now: (f32, u64),
}

/// A drawn scene; the first time it is painted on another thread.
struct Show {
    name: String,
    run: Option<Scene>,
    soon: Option<mpsc::Receiver<Option<Scene>>>,
    tex: Option<Tex>,
}

/// A clip that plays; without `run` its last picture stands still.
struct Play {
    src: String,
    want: clip::Want,
    run: Option<clip::Clip>,
    video: Option<Video>,
}

pub struct Stage {
    pub dir: PathBuf,
    /// pictures that belong to the phone, not to the project: song cover, icons of apps
    pub extra: PathBuf,
    kept: HashMap<u32, Kept>,
    pub models: HashMap<String, Result<Arc<model::Model>, String>>,
    /// models that are being read on another thread
    coming: HashMap<String, mpsc::Receiver<Result<Arc<model::Model>, String>>>,
    quads: Option<wgpu::Buffer>,
    /// layer that is being drawn on right now: its picture is kept up to date by the brush
    pub brush: Option<u32>,
    /// reads files on other threads and shows them when they are there
    pub lazy: bool,
    aside: Option<(Tex, Tex)>,
}

fn sig(l: &Layer, text: &str, facts: &Facts) -> u64 {
    let mut h = std::collections::hash_map::DefaultHasher::new();
    (&l.kind, &l.src, &l.shape, &l.d, text, l.fill, l.fill2, l.line, l.weight, l.sides, l.round_fade).hash(&mut h);
    (&l.font, &l.align, &l.wrap).hash(&mut h);
    for v in [l.w, l.h, l.lw, l.round, l.size, l.inner, l.ga, l.t0, l.t1, l.blur, l.space, l.lead] {
        v.to_bits().hash(&mut h);
    }
    for v in &l.dash {
        v.to_bits().hash(&mut h);
    }
    if let Some(s) = &l.shadow {
        ([s.x, s.y, s.b].map(f32::to_bits), s.c).hash(&mut h);
    }
    for f in &l.frames {
        f.0.hash(&mut h);
    }
    if matches!(l.kind.as_str(), "month" | "dots" | "moon") {
        (&l.live, facts.now.y, facts.now.mo, facts.now.d, facts.now.h, facts.monday).hash(&mut h);
    }
    if l.src == "live:cover" {
        facts.song.as_ref().map(|s| s.stamp).hash(&mut h);
    }
    h.finish()
}
/// The same for the brush lines that show at `at`.
fn drawn(l: &Layer, at: i32) -> u64 {
    let mut h = std::collections::hash_map::DefaultHasher::new();
    for s in strokes(l, at) {
        (s.c, s.w.to_bits(), s.e, &s.b, s.p.len(), &s.rings).hash(&mut h);
        for v in s.p.iter().take(4).chain(s.p.iter().rev().take(16)) {
            v.to_bits().hash(&mut h);
        }
    }
    h.finish()
}

/// Largest size a layer reaches, so its picture stays sharp.
fn biggest(l: &Layer) -> f32 {
    let m = |p: &str, b: f32| l.keys.get(p).map_or(b.abs(), |k| k.iter().fold(0f32, |a, q| a.max(q.1.abs())));
    m("sx", l.sx).max(m("sy", l.sy)).max(0.01)
}

fn step(v: f32) -> f32 {
    2f32.powf((v.log2() * 2.0).ceil() / 2.0)
}

/// `edge`: how round its corners are in pixels, or below 0 when the picture brings its own soft edge.
fn quad(p: &Place, w: f32, h: f32, e: &Eye, tw: f32, th: f32, edge: f32) -> Quad {
    let (s, c) = p.r.to_radians().sin_cos();
    let (w, h) = (w * p.sx * e.scale, h * p.sy * e.scale);
    // the middle of the box
    let (dx, dy) = (w * (0.5 - p.ax), h * (0.5 - p.ay));
    let (x, y) = (p.x * e.scale + e.x + dx * c - dy * s, p.y * e.scale + e.y + dx * s + dy * c);
    let (kx, ky) = (2.0 / tw, -2.0 / th);
    let grow: f32 = if edge < 0.0 { 0.0 } else { 2.0 };
    let (gw, gh) = (w + grow.copysign(w), h + grow.copysign(h));
    let (ux, uy) = (grow / 2.0 / w.abs().max(0.01), grow / 2.0 / h.abs().max(0.01));
    Quad {
        m: [gw * c * kx, -gh * s * kx, gw * s * ky, gh * c * ky],
        at: [x * kx - 1.0, y * ky + 1.0],
        o: p.o.clamp(0.0, 1.0),
        fade: 0.0,
        uv: [-ux, -uy, 1.0 + ux, 1.0 + uy],
        c0: [0.0; 4],
        c1: [0.0; 4],
        size: [w.abs(), h.abs(), edge, 0.0],
        mm: [0.0; 4],
        ma: [0.0; 4],
    }
}

impl Quad {
    /// Shows it only where `on` is.
    fn masked(&mut self, on: &Quad) {
        let [a, b, c, d] = on.m;
        let det = a * d - b * c;
        if det.abs() < 1e-12 {
            self.o = 0.0;
            return;
        }
        let i = [d / det, -b / det, -c / det, a / det];
        self.mm = i;
        let round = |side: f32| if side > 0.0 { (on.size[2].max(0.0) / side).min(0.5) } else { 0.0 };
        self.ma = [0.5 - i[0] * on.at[0] - i[1] * on.at[1], 0.5 - i[2] * on.at[0] - i[3] * on.at[1], 1.0 + round(on.size[0]), round(on.size[1])];
    }
    /// Shows only a part of its picture, 0..1.
    fn cut(&mut self, [l, t, r, b]: [f32; 4]) {
        let m = |v: f32, a: f32, b: f32| a + (b - a) * v;
        self.uv = [m(self.uv[0], l, r), m(self.uv[1], t, b), m(self.uv[2], l, r), m(self.uv[3], t, b)];
    }
}

pub fn pre(c: Ink) -> [f32; 4] {
    let a = c.3 as f32 / 255.0;
    [c.0 as f32 / 255.0 * a, c.1 as f32 / 255.0 * a, c.2 as f32 / 255.0 * a, a]
}

/// A file of a design. The paper shark is always there, also where a design was not saved yet.
fn read(path: &Path, name: &str) -> Result<Vec<u8>, String> {
    std::fs::read(path).or_else(|e| if name == "shark.glb" { Ok(crate::store::SHARK.to_vec()) } else { Err(format!("{name}: {e}")) })
}

/// The layer with every value that follows something alive as it is now.
pub fn bound<'a>(l: &'a Layer, f: &Facts) -> Cow<'a, Layer> {
    if l.bind.is_empty() {
        return Cow::Borrowed(l);
    }
    let mut o = l.clone();
    for (p, Bind { src, a, b }) in &l.bind {
        if p == "fill" {
            // on something dark it is made lighter
            o.fill = f.ink(src).map_or(o.fill, |c| c.mix(Ink::WHITE, *a));
            continue;
        }
        o.keys.remove(p);
        o.set_base(p, a + (b - a) * f.part(src));
    }
    Cow::Owned(o)
}

/// Reads pictures, a few at a time, each no larger than needed.
fn films(paths: Vec<PathBuf>, w: u32, h: u32, cover: bool) -> Films {
    // a long film gets smaller pictures: all of them together stay below 160 MB
    let most = (160 << 20) / 4 / paths.len().max(1) as u64;
    let k = (most as f32 / (w as u64 * h as u64).max(1) as f32).sqrt().min(1.0);
    let (w, h) = (((w as f32 * k) as u32).max(8), ((h as f32 * k) as u32).max(8));
    let read = |p: &PathBuf| std::fs::read(p).map_err(|e| e.to_string()).and_then(|b| Pic::from_file(&b)).map(|p| if cover { p.cover(w, h) } else { p.shrink(w, h) });
    let mut out: Vec<Result<Pic, String>> = Vec::with_capacity(paths.len());
    std::thread::scope(|sc| {
        let jobs: Vec<_> = paths.chunks(paths.len().div_ceil(4).max(1)).map(|c| sc.spawn(move || c.iter().map(read).collect::<Vec<_>>())).collect();
        for j in jobs {
            out.extend(j.join().unwrap_or_default());
        }
    });
    let bad = out.iter().find_map(|p| p.as_ref().err().cloned());
    let good: Vec<Pic> = out.into_iter().flatten().collect();
    if good.is_empty() { Err(bad.unwrap_or_else(|| "nothing to read".into())) } else { Ok(good) }
}

struct Draw {
    id: u32,
    frame: usize,
    mask: Option<(u32, usize)>,
    mix: Mix,
}

impl Stage {
    pub fn new(dir: impl AsRef<Path>) -> Self {
        let dir: PathBuf = dir.as_ref().into();
        let extra = dir.parent().and_then(|p| p.parent()).unwrap_or(&dir).join("extra");
        Stage { dir, extra, kept: HashMap::new(), models: HashMap::new(), coming: HashMap::new(), quads: None, brush: None, lazy: false, aside: None }
    }

    /// Where a file lies that a layer names.
    pub fn find(&self, name: &str) -> Result<PathBuf, String> {
        let plain = |n: &str| !n.is_empty() && !n.contains("..") && !n.contains(['/', '\\']);
        if name == "live:cover" {
            Ok(self.extra.join("cover.png"))
        } else if let Some(p) = name.strip_prefix("app:").filter(|p| plain(p)) {
            Ok(self.extra.join(format!("app-{p}.png")))
        } else if plain(name) {
            Ok(self.dir.join("assets").join(name))
        } else {
            Err("bad name".into())
        }
    }
    pub fn file(&self, name: &str) -> Result<Vec<u8>, String> {
        read(&self.find(name)?, name)
    }

    /// The model, unless it is still being read.
    fn model_soon(&mut self, gpu: &Gpu, src: &str) -> Option<Result<Arc<model::Model>, String>> {
        if let Some(m) = self.models.get(src) {
            return Some(m.clone());
        }
        let Some(g) = gpu.me.get().and_then(|m| m.upgrade()).filter(|_| self.lazy) else { return Some(self.model(gpu, src)) };
        if let Some(r) = self.coming.get(src) {
            let m = match r.try_recv() {
                Ok(m) => m,
                Err(mpsc::TryRecvError::Empty) => return None,
                Err(_) => Err("stopped".into()),
            };
            self.coming.remove(src);
            if let Err(e) = &m {
                log::warn!("model {src}: {e}");
            }
            self.models.insert(src.into(), m.clone());
            return Some(m);
        }
        let path = match self.find(src) {
            Ok(p) => p,
            Err(e) => return Some(Err(e)),
        };
        let (tx, rx) = mpsc::channel();
        self.coming.insert(src.into(), rx);
        let name = src.to_string();
        std::thread::spawn(move || {
            let _ = tx.send(read(&path, &name).and_then(|b| model::Model::load(&g, &b)).map(Arc::new));
        });
        None
    }
    pub fn model(&mut self, gpu: &Gpu, src: &str) -> Result<Arc<model::Model>, String> {
        if let Some(m) = self.models.get(src) {
            return m.clone();
        }
        let m = self.file(src).and_then(|b| model::Model::load(gpu, &b)).map(Arc::new);
        if let Err(e) = &m {
            log::warn!("model {src}: {e}");
        }
        self.models.insert(src.into(), m.clone());
        m
    }

    pub fn forget(&mut self, id: u32) {
        self.kept.remove(&id);
    }
    /// Some picture is still being read.
    pub fn waiting(&self) -> bool {
        !self.coming.is_empty()
            || self.kept.values().any(|k| match k {
                Kept::Soon { .. } => true,
                Kept::Clip(p) => p.video.is_none() && p.run.as_ref().is_some_and(|r| r.error().is_none()),
                Kept::Scene(p) => p.soon.is_some() && p.tex.is_none(),
                Kept::Flick(p) => p.soon.is_some() && p.tex.is_none(),
                _ => false,
            })
    }
    /// Gives the decoders back to the phone. The last pictures stay, and playing goes on with the next [Stage::draw].
    pub fn rest(&mut self) {
        for k in self.kept.values_mut() {
            if let Kept::Clip(p) = k {
                p.run = None;
            }
        }
    }

    fn clip(&mut self, gpu: &Gpu, enc: &mut wgpu::CommandEncoder, l: &Layer, scale: f32, ms: i64) {
        let Ok(path) = self.find(&l.src) else { return };
        let k = biggest(l) * scale * l.crop.map_or(1.0, |c| c[2].max(1.0));
        let speed = l.speed.clamp(0.0, 8.0);
        let want = clip::Want {
            from: l.from as i64,
            to: l.to as i64,
            room: ((l.w * k) as u32 / 32 * 32 + 32, (l.h * k) as u32 / 32 * 32 + 32),
            gap: (28_000.0 * speed.max(0.1)) as i64,
        };
        let us = (ms as f64 * speed as f64 * 1000.0) as i64;
        if !matches!(self.kept.get(&l.id), Some(Kept::Clip(p)) if p.src == l.src) {
            self.kept.insert(l.id, Kept::Clip(Box::new(Play { src: l.src.clone(), want, run: None, video: None })));
        }
        let Some(Kept::Clip(p)) = self.kept.get_mut(&l.id) else { return };
        // it is opened anew for another part of it, or when it is shown much larger than before
        if (p.want.from, p.want.to, p.want.gap) != (want.from, want.to, want.gap) || want.room.0 > p.want.room.0 * 8 / 5 {
            p.run = None;
        }
        if p.run.is_none() {
            p.want = want;
        }
        let run = p.run.get_or_insert_with(|| clip::Clip::open(path, want, us));
        let f = if p.video.is_none() && !self.lazy { run.wait(us, std::time::Duration::from_secs(10)) } else { run.at(us) };
        let Some(f) = f else { return };
        let turn = run.info().map_or(0, |i| i.turn);
        if p.video.as_ref().is_none_or(|v| !v.fits(&f, turn)) {
            p.video = Some(gpu.video(&f, turn));
        }
        gpu.feed(enc, p.video.as_mut().unwrap(), &f);
        run.give_back(f);
    }

    fn scene(&mut self, gpu: &Gpu, l: &Layer, scale: f32, facts: &Facts) {
        let mut m = Moment::new(facts, &l.d);
        if l.speed == 0.0 {
            m.time = 30.0;
        }
        if !matches!(self.kept.get(&l.id), Some(Kept::Scene(p)) if p.name == l.shape) {
            self.kept.insert(l.id, Kept::Scene(Box::new(Show { name: l.shape.clone(), run: None, soon: None, tex: None })));
        }
        let Some(Kept::Scene(p)) = self.kept.get_mut(&l.id) else { return };
        if let Some(r) = &p.soon {
            match r.try_recv() {
                Ok(s) => (p.run, p.soon, p.tex) = (s, None, None),
                Err(mpsc::TryRecvError::Empty) => {}
                Err(_) => p.soon = None,
            }
        }
        if p.soon.is_none() && p.run.as_ref().is_none_or(|s| !s.fits(&l.shape, l.w, l.h)) {
            if !NAMES.contains(&l.shape.as_str()) {
                return;
            }
            let (name, w, h) = (l.shape.clone(), l.w, l.h);
            if self.lazy {
                let (tx, rx) = mpsc::channel();
                p.soon = Some(rx);
                std::thread::spawn(move || {
                    let _ = tx.send(Scene::new(&name, w, h, m));
                });
            } else {
                (p.run, p.tex) = (Scene::new(&name, w, h, m), None);
            }
        }
        let Some(s) = &mut p.run else { return };
        if s.step(m) || p.tex.is_none() {
            let pic = s.pic();
            match &p.tex {
                Some(t) => gpu.patch(t, &pic, 0, 0),
                // its blocks keep their edges, unless they are smaller than the dots of the screen
                None => p.tex = Some(if scale * l.w * l.sx.abs() / pic.w as f32 > 1.4 { gpu.tex_sharp(&pic) } else { gpu.tex(&pic) }),
            }
        }
    }

    fn flick(&mut self, gpu: &Gpu, l: &Layer, scale: f32, ms: i64) {
        if !matches!(self.kept.get(&l.id), Some(Kept::Flick(p)) if p.src == l.src) {
            self.kept.insert(l.id, Kept::Flick(Box::new(Flick { src: l.src.clone(), run: None, soon: None, tex: None, now: (f32::NAN, 0) })));
        }
        let path = self.find(&l.src);
        let lazy = self.lazy;
        let Some(Kept::Flick(p)) = self.kept.get_mut(&l.id) else { return };
        if p.run.is_none() {
            if let Some(r) = &p.soon {
                match r.try_recv() {
                    Ok(f) => (p.run, p.soon) = (Some(f), None),
                    Err(mpsc::TryRecvError::Empty) => return,
                    Err(_) => (p.run, p.soon) = (Some(Err("stopped".into())), None),
                }
            } else if lazy && path.is_ok() {
                let (tx, rx) = mpsc::channel();
                p.soon = Some(rx);
                std::thread::spawn(move || {
                    let _ = tx.send(path.and_then(|p| lottie::open(&p)));
                });
                return;
            } else {
                p.run = Some(path.and_then(|p| lottie::open(&p)));
            }
            if let Some(Err(e)) = &p.run {
                log::warn!("drawing {}: {e}", l.src);
            }
        }
        let Some(Ok(film)) = &p.run else { return };
        let (only, cut) = lottie_piece(&l.d);
        let cut = if l.crop.is_some() { l.cut(film.w, film.h) } else { cut };
        // no more than thirty pictures a second, and none larger than a phone is wide
        let every = (film.rate / 30.5).ceil().max(1.0);
        let at = if l.speed == 0.0 { film.at(l.from as i64) } else { film.at((ms as f64 * l.speed as f64) as i64) };
        let at = film.from + ((at - film.from) / every + 1e-3).floor() * every;
        let k = step(biggest(l) * scale).min(1100.0 / l.w.max(l.h));
        let (w, h) = (((l.w * k).round() as u32).max(1), ((l.h * k).round() as u32).max(1));
        let mut look = std::collections::hash_map::DefaultHasher::new();
        (w, h, &l.d, l.fill).hash(&mut look);
        let now = (at, look.finish());
        if p.now == now && p.tex.is_some() {
            return;
        }
        let Some(mut pic) = film.draw(at, w, h, cut, only) else { return };
        if l.fill.3 > 0 {
            raster::tint(&mut pic.px, l.fill);
        }
        p.now = now;
        match &p.tex {
            Some(t) if (t.w, t.h) == (w, h) => gpu.patch(t, &pic, 0, 0),
            _ => p.tex = Some(gpu.tex(&pic)),
        }
    }

    fn films(&mut self, gpu: &Gpu, l: &Layer, s: u64, scale: f32) {
        // outlines are drawn anew when they are shown larger than before
        let sharp = (l.kind == "svg").then(|| step(biggest(l) * scale).min(4096.0 / l.w.max(l.h)));
        let mut k = biggest(l) * scale * l.crop.map_or(1.0, |c| c[2].max(1.0));
        let small = match (self.kept.get(&l.id), sharp) {
            (Some(Kept::Film { tex, .. }), Some(k)) => tex.first().is_some_and(|t| (t.w as f32) < l.w * k * 0.98),
            // under a glass that makes everything larger, the file is read again
            (Some(Kept::Film { scale, .. }), None) => self.lazy && l.frames.len() < 2 && k > *scale * 1.6,
            _ => false,
        };
        let done = match self.kept.get_mut(&l.id) {
            Some(Kept::Film { sig, .. } | Kept::Broken(sig)) if *sig == s && !small => return,
            Some(Kept::Soon { sig, from, scale, .. }) if *sig == s => match from.try_recv() {
                Ok(p) => {
                    k = *scale;
                    Some(p)
                }
                Err(mpsc::TryRecvError::Empty) => return,
                Err(_) => Some(Err("stopped".into())),
            },
            _ => None,
        };
        let (l_w, l_h) = (l.w, l.h);
        let done = done.unwrap_or_else(|| {
            let names: Vec<&str> = if l.frames.is_empty() { vec![&l.src] } else { l.frames.iter().map(|f| f.0.as_str()).collect() };
            let paths: Vec<PathBuf> = names.iter().filter_map(|n| self.find(n).ok()).collect();
            let cover = l.crop.is_some();
            let (w, h) = (((l.w * k) as u32).clamp(8, 4096), ((l.h * k) as u32).clamp(8, 4096));
            let (piece, tint, crop) = (l.d.clone(), l.fill, l.crop.map(|_| Layer { crop: l.crop, w: l.w, h: l.h, ..Default::default() }));
            let films = move |paths: Vec<PathBuf>, w, h, cover| -> Films {
                let mut all = match sharp {
                    Some(k) => {
                        let (w, h) = (((l_w * k).ceil() as u32).max(1), ((l_h * k).ceil() as u32).max(1));
                        svg::open(&paths[0])
                            .and_then(|t| {
                                let cut = crop.map_or([0.0, 0.0, 1.0, 1.0], |c| c.cut(t.size().width(), t.size().height()));
                                svg::draw(&t, &piece, w, h, cut).ok_or("nothing to see".into())
                            })
                            .map(|p| vec![p])
                    }
                    None => films(paths, w, h, cover),
                }?;
                if tint.3 > 0 {
                    all.iter_mut().for_each(|p| raster::tint(&mut p.px, tint));
                }
                Ok(all)
            };
            if paths.is_empty() {
                return Err("nothing to read".into());
            }
            if !self.lazy {
                return films(paths, w, h, cover);
            }
            let (tx, from) = mpsc::channel();
            let old = match self.kept.remove(&l.id) {
                Some(Kept::Film { tex, .. }) => Some(tex),
                Some(Kept::Soon { old, .. }) => old,
                _ => None,
            };
            self.kept.insert(l.id, Kept::Soon { sig: s, scale: k, from, old });
            std::thread::spawn(move || {
                let _ = tx.send(films(paths, w, h, cover));
            });
            Ok(vec![])
        });
        let kept = match done {
            Ok(p) if p.is_empty() => return,
            Ok(p) => {
                let (mut pad, mut tex) = (0.0, vec![]);
                for p in p {
                    // shadow and softness are drawn into a picture that is alone
                    if (l.shadow.is_some() || l.blur > 0.0) && l.frames.len() < 2 {
                        let k = p.w as f32 / l.w;
                        let mut p = p;
                        if l.round > 0.0 {
                            corners(&mut p, l.round * k);
                        }
                        if let Some((p, e)) = raster::framed(p, l, k) {
                            pad = e as f32 / k;
                            tex.push(gpu.tex(&p));
                        }
                    } else {
                        tex.push(gpu.tex(&p));
                    }
                }
                Kept::Film { sig: s, scale: k, pad, tex }
            }
            Err(e) => {
                log::warn!("picture: {e}");
                Kept::Broken(s)
            }
        };
        self.kept.insert(l.id, kept);
    }

    fn prepare(&mut self, gpu: &Gpu, l: &Layer, text: &str, scale: f32, at: i32, facts: &Facts) {
        let s = sig(l, text, facts);
        match l.kind.as_str() {
            "image" | "svg" => self.films(gpu, l, s, scale),
            "model" => {
                let Some(m) = &l.model else { return };
                let k = step(biggest(l) * scale).min(2048.0 / l.w.max(l.h));
                let (w, h) = ((l.w * k).round() as u32, (l.h * k).round() as u32);
                let ok = matches!(self.kept.get(&l.id), Some(Kept::Solid(x)) if x.fits(w, h, &m.src));
                if ok {
                    return;
                }
                // a model that is still being read shows as it was before, or not at all
                let Some(made) = self.model_soon(gpu, &m.src) else { return };
                let made = made.map(|x| model::Shot::new(gpu, x, &m.src, w, h));
                self.kept.insert(
                    l.id,
                    match made {
                        Ok(x) => Kept::Solid(Box::new(x)),
                        Err(_) => Kept::Broken(s),
                    },
                );
            }
            _ => {
                let s = s ^ drawn(l, at);
                let k = step(biggest(l) * scale).min(4000.0 / l.w.max(l.h));
                match self.kept.get(&l.id) {
                    Some(Kept::Still { scale, .. }) if self.brush == Some(l.id) && *scale == k => return,
                    Some(Kept::Still { sig, scale, .. }) if *sig == s && (*scale == k || (*scale > k && *scale < k * 3.0)) => return,
                    Some(Kept::Broken(sig)) if *sig == s => return,
                    _ => {}
                }
                let kept = match raster::layer(l, text, k, strokes(l, at), facts) {
                    Some((p, pad)) => {
                        let pad = pad as f32 / k;
                        match self.kept.remove(&l.id) {
                            // while it changes from picture to picture the same room is used again
                            Some(Kept::Still { tex, .. }) if tex.w == p.w && tex.h == p.h => {
                                gpu.patch(&tex, &p, 0, 0);
                                Kept::Still { sig: s, scale: k, pad, tex }
                            }
                            _ => Kept::Still { sig: s, scale: k, pad, tex: gpu.tex(&p) },
                        }
                    }
                    None => Kept::Broken(s),
                };
                self.kept.insert(l.id, kept);
            }
        }
    }

    /// Gets a drawing layer ready for the brush: its picture as it is now, how big it is drawn and the clear edge.
    /// `old` is the picture that the last line left behind, with its mark from [Stage::settle].
    pub fn begin(&mut self, gpu: &Gpu, l: &Layer, scale: f32, at: i32, old: Option<(u64, Pic)>) -> Option<(Pic, f32, u32)> {
        let f = Facts::default();
        self.brush = None;
        self.prepare(gpu, l, &l.text, scale, at, &f);
        self.brush = Some(l.id);
        let Some(Kept::Still { sig, scale, pad, tex }) = self.kept.get(&l.id) else { return None };
        let k = *scale;
        if let Some((s, p)) = old
            && s == *sig
            && (p.w, p.h) == (tex.w, tex.h)
        {
            return Some((p, k, (pad * k).round() as u32));
        }
        raster::layer(l, &l.text, k, strokes(l, at), &f).map(|(p, pad)| (p, k, pad))
    }
    /// Lets the brush paint straight onto the kept picture.
    pub fn patch(&self, gpu: &Gpu, id: u32, p: &Pic, x: u32, y: u32) {
        if let Some(Kept::Still { tex, .. }) = self.kept.get(&id) {
            gpu.patch(tex, p, x, y);
        }
    }
    /// The brush line is part of the layer now: its picture is already right. Gives the mark of this picture.
    pub fn settle(&mut self, l: &Layer, at: i32) -> u64 {
        self.brush = None;
        let now = sig(l, &l.text, &Facts::default()) ^ drawn(l, at);
        if let Some(Kept::Still { sig, .. }) = self.kept.get_mut(&l.id) {
            *sig = now;
        }
        now
    }

    fn tex(&self, id: u32, n: usize) -> Option<&Tex> {
        match self.kept.get(&id)? {
            Kept::Still { tex, .. } => Some(tex),
            Kept::Film { tex, .. } => tex.get(n),
            Kept::Soon { old, .. } => old.as_ref().and_then(|o| o.get(n)),
            Kept::Solid(s) => Some(&s.out),
            Kept::Clip(p) => p.video.as_ref().map(|v| &v.out),
            Kept::Scene(p) => p.tex.as_ref(),
            Kept::Flick(p) => p.tex.as_ref(),
            Kept::Broken(_) => None,
        }
    }

    /// Draws everything. `ms` is how long the project has been playing, `at` the place on its timeline.
    #[allow(clippy::too_many_arguments)]
    pub fn draw(&mut self, gpu: &Gpu, enc: &mut wgpu::CommandEncoder, to: &Target, d: &Doc, ms: i64, at: i32, eye: Eye, facts: &Facts) {
        let (tw, th) = (to.size.0 as f32, to.size.1 as f32);
        let mut quads: Vec<Quad> = Vec::with_capacity(d.layers.len() + 2);
        let mut draws: Vec<Draw> = Vec::with_capacity(d.layers.len() + 1);
        let solid = d.bg.first().is_some_and(|c| c.3 == 255) && d.bg.get(1).is_none_or(|c| c.3 == 255);
        if let Some(a) = d.bg.first().filter(|c| c.3 > 0) {
            let b = d.bg.get(1).unwrap_or(a);
            let p = Place { x: d.w / 2.0, y: d.h / 2.0, sx: 1.0, sy: 1.0, r: 0.0, o: 1.0, ax: 0.5, ay: 0.5 };
            quads.push(Quad { fade: 1.0, c0: pre(*a), c1: pre(*b), ..quad(&p, d.w, d.h, &eye, tw, th, -1.0) });
            draws.push(Draw { id: 0, frame: usize::MAX, mask: None, mix: Mix::Over });
        }
        let mut seen = Vec::with_capacity(d.layers.len());
        // the layer that the ones above it with a mask are cut to
        let mut base: Option<(u32, usize, Quad)> = None;
        for l in &d.layers {
            seen.push(l.id);
            if !l.mask {
                base = None;
            }
            if !l.on || (l.mask && base.is_none()) {
                continue;
            }
            let l = bound(l, facts);
            let p = l.place(at);
            if p.o <= 0.003 || p.sx == 0.0 || p.sy == 0.0 {
                continue;
            }
            let l = match &l {
                Cow::Borrowed(l) => l.look(at),
                Cow::Owned(l) => Cow::Owned(l.look(at).into_owned()),
            };
            let l = &*l;
            let words: Cow<str> = if l.live.is_empty() || l.kind != "text" { l.text.as_str().into() } else { live::words(&l.live, facts).into() };
            if l.kind == "clip" {
                self.clip(gpu, enc, l, eye.scale, ms);
            } else if l.kind == "scene" {
                self.scene(gpu, l, eye.scale, facts);
            } else if l.kind == "lottie" {
                self.flick(gpu, l, eye.scale, ms);
            } else {
                self.prepare(gpu, l, &words, eye.scale, at, facts);
            }
            let px = eye.scale * (p.sx.abs() * p.sy.abs()).sqrt();
            let mut part = None;
            // whole pixels: a picture drawn here is a little larger than the box it was made for
            let mut whole = None;
            let (pad, i, edge) = match self.kept.get_mut(&l.id) {
                Some(Kept::Still { pad, scale, tex, .. }) => {
                    whole = Some((tex.w as f32 / *scale, tex.h as f32 / *scale));
                    (*pad, 0, -1.0)
                }
                Some(Kept::Film { tex, pad, .. }) => (*pad, l.frame(ms).min(tex.len() - 1), if *pad > 0.0 { -1.0 } else { l.round * px }),
                Some(Kept::Soon { old: Some(o), .. }) if !o.is_empty() => (0.0, l.frame(ms).min(o.len() - 1), l.round * px),
                Some(Kept::Solid(shot)) => {
                    shot.draw(gpu, enc, l, at, ms);
                    (0.0, 0, l.round * px)
                }
                Some(Kept::Clip(p)) if p.video.is_some() => (0.0, 0, l.round * px),
                Some(Kept::Scene(p)) if p.tex.is_some() => {
                    part = p.run.as_ref().map(|s| s.part(l.crop.map(|c| c[1])));
                    (0.0, 0, l.round * px)
                }
                Some(Kept::Flick(p)) if p.tex.is_some() => (0.0, 0, l.round * px),
                _ => continue,
            };
            // the turning point stays where it is when the picture has room around it
            let (w, h) = whole.unwrap_or((l.w + pad * 2.0, l.h + pad * 2.0));
            let q = Place { ax: (p.ax * l.w + pad) / w, ay: (p.ay * l.h + pad) / h, ..p };
            let mut q = quad(&q, w, h, &eye, tw, th, edge);
            if let Some((t, b)) = part {
                q.cut([0.0, t, 1.0, b]);
            } else if l.crop.is_some()
                && !matches!(l.kind.as_str(), "svg" | "lottie")
                && pad == 0.0
                && let Some(t) = self.tex(l.id, i)
            {
                q.cut(l.cut(t.w as f32, t.h as f32));
            }
            let mut mix = Mix::Over;
            if !l.blend.is_empty()
                && let Some(n) = MIXES.iter().position(|m| *m == l.blend)
            {
                q.size[3] = n as f32 + 1.0;
                mix = match n {
                    0 if solid => Mix::Multiply,
                    1 if solid => Mix::Screen,
                    2 if solid => Mix::Add,
                    _ => Mix::Read,
                };
            }
            let mask = if l.mask {
                base.as_ref().map(|(id, n, on)| {
                    q.masked(on);
                    (*id, *n)
                })
            } else {
                base = Some((l.id, i, q));
                None
            };
            quads.push(q);
            draws.push(Draw { id: l.id, frame: i, mask, mix });
        }
        self.kept.retain(|k, _| seen.contains(k));
        // some ways of mixing look at what lies behind: then everything is drawn beside the target first
        let aside = draws.iter().any(|d| d.mix == Mix::Read);
        if aside {
            if self.aside.as_ref().is_none_or(|a| (a.0.w, a.0.h) != to.size) {
                self.aside = Some((gpu.canvas(to.size.0, to.size.1), gpu.canvas(to.size.0, to.size.1)));
            }
            quads.push(quad(
                &Place { x: tw / 2.0, y: th / 2.0, sx: 1.0, sy: 1.0, r: 0.0, o: 1.0, ax: 0.5, ay: 0.5 },
                tw,
                th,
                &Eye { scale: 1.0, x: 0.0, y: 0.0 },
                tw,
                th,
                -1.0,
            ));
        } else {
            self.aside = None;
        }
        if !quads.is_empty() {
            let bytes: &[u8] = bytemuck::cast_slice(&quads);
            if self.quads.as_ref().is_none_or(|b| b.size() < bytes.len() as u64) {
                self.quads = Some(gpu.device.create_buffer(&wgpu::BufferDescriptor {
                    label: None,
                    size: (bytes.len() as u64).next_power_of_two().max(4096),
                    usage: wgpu::BufferUsages::VERTEX | wgpu::BufferUsages::COPY_DST,
                    mapped_at_creation: false,
                }));
            }
            gpu.queue.write_buffer(self.quads.as_ref().unwrap(), 0, bytes);
        }
        let begin = |enc: &mut wgpu::CommandEncoder, view: &wgpu::TextureView, clear: Option<Ink>| {
            let c = pre(clear.unwrap_or(Ink::CLEAR));
            let load =
                if clear.is_some() { wgpu::LoadOp::Clear(wgpu::Color { r: c[0] as f64, g: c[1] as f64, b: c[2] as f64, a: c[3] as f64 }) } else { wgpu::LoadOp::Load };
            enc.begin_render_pass(&wgpu::RenderPassDescriptor {
                label: Some("page"),
                color_attachments: &[Some(wgpu::RenderPassColorAttachment {
                    view,
                    depth_slice: None,
                    resolve_target: None,
                    ops: wgpu::Operations { load, store: wgpu::StoreOp::Store },
                })],
                ..Default::default()
            })
            .forget_lifetime()
        };
        let clip = to.clip.unwrap_or([0, 0, to.size.0, to.size.1]);
        let none = quads.is_empty() || clip[2] == 0 || clip[3] == 0;
        let (view, format, clear) = match &self.aside {
            Some((a, _)) => (&a.v, FORMAT, Ink::CLEAR),
            None => (to.view, to.format, to.clear),
        };
        let mut pass = begin(enc, view, Some(clear));
        if none {
            return;
        }
        let buf = self.quads.as_ref().unwrap();
        let mut on = None;
        for (i, q) in draws.iter().enumerate() {
            let tex = if q.frame == usize::MAX {
                &gpu.white
            } else if let Some(t) = self.tex(q.id, q.frame) {
                t
            } else {
                continue;
            };
            let mask = q.mask.and_then(|(id, n)| self.tex(id, n)).unwrap_or(&gpu.white);
            if q.mix == Mix::Read
                && let Some((a, b)) = &self.aside
            {
                drop(pass);
                let whole = |t| wgpu::TexelCopyTextureInfo { texture: t, mip_level: 0, origin: wgpu::Origin3d::ZERO, aspect: wgpu::TextureAspect::All };
                enc.copy_texture_to_texture(whole(&a.t), whole(&b.t), wgpu::Extent3d { width: a.w, height: a.h, depth_or_array_layers: 1 });
                pass = begin(enc, view, None);
                on = None;
            }
            if on != Some(q.mix) {
                if on.is_none() {
                    pass.set_scissor_rect(clip[0], clip[1], clip[2], clip[3]);
                    pass.set_vertex_buffer(0, buf.slice(..));
                }
                pass.set_pipeline(gpu.quad_pipe(format, q.mix));
                on = Some(q.mix);
            }
            pass.set_bind_group(0, &tex.bind, &[]);
            pass.set_bind_group(1, &mask.bind, &[]);
            if q.mix == Mix::Read {
                pass.set_bind_group(2, &self.aside.as_ref().unwrap().1.bind, &[]);
            }
            pass.draw(0..4, i as u32..i as u32 + 1);
        }
        if let Some((a, _)) = &self.aside {
            drop(pass);
            let mut pass = begin(enc, to.view, Some(to.clear));
            pass.set_scissor_rect(clip[0], clip[1], clip[2], clip[3]);
            pass.set_vertex_buffer(0, buf.slice(..));
            pass.set_pipeline(gpu.quad_pipe(to.format, Mix::Over));
            pass.set_bind_group(0, &a.bind, &[]);
            pass.set_bind_group(1, &gpu.white.bind, &[]);
            pass.draw(0..4, quads.len() as u32 - 1..quads.len() as u32);
        }
    }
}

/// Lays whole pictures over each other, each filling the target, with how much of it is to be seen.
pub fn over(gpu: &Gpu, enc: &mut wgpu::CommandEncoder, to: &Target, pics: &[(&Tex, f32)]) {
    let (w, h) = (to.size.0 as f32, to.size.1 as f32);
    let quads: Vec<Quad> = pics
        .iter()
        .map(|(t, o)| {
            let mut q = quad(&crate::paper::whole(w, h), w, h, &Eye { scale: 1.0, x: 0.0, y: 0.0 }, w, h, -1.0);
            q.o = *o;
            // cut off evenly what has another shape
            let k = (w / t.w as f32).max(h / t.h as f32);
            let (u, v) = (0.5 - w / k / t.w as f32 / 2.0, 0.5 - h / k / t.h as f32 / 2.0);
            q.cut([u, v, 1.0 - u, 1.0 - v]);
            q
        })
        .collect();
    let c = pre(to.clear);
    let buf = (!quads.is_empty()).then(|| gpu.buffer(bytemuck::cast_slice(&quads), wgpu::BufferUsages::VERTEX));
    let mut p = enc.begin_render_pass(&wgpu::RenderPassDescriptor {
        label: Some("over"),
        color_attachments: &[Some(wgpu::RenderPassColorAttachment {
            view: to.view,
            depth_slice: None,
            resolve_target: None,
            ops: wgpu::Operations {
                load: wgpu::LoadOp::Clear(wgpu::Color { r: c[0] as f64, g: c[1] as f64, b: c[2] as f64, a: c[3] as f64 }),
                store: wgpu::StoreOp::Store,
            },
        })],
        ..Default::default()
    });
    let Some(buf) = &buf else { return };
    p.set_pipeline(gpu.quad_pipe(to.format, Mix::Over));
    p.set_vertex_buffer(0, buf.slice(..));
    p.set_bind_group(1, &gpu.white.bind, &[]);
    for (i, (t, _)) in pics.iter().enumerate() {
        p.set_bind_group(0, &t.bind, &[]);
        p.draw(0..4, i as u32..i as u32 + 1);
    }
}

/// Which layer of a moving drawing is meant, and which part of its page: "3 .1 .2 .5 .8". Nothing written = all of it.
pub fn lottie_piece(d: &str) -> (Option<usize>, [f32; 4]) {
    let mut n = d.split_ascii_whitespace();
    let only = n.next().and_then(|n| n.parse().ok());
    let v: Vec<f32> = n.filter_map(|v| v.parse().ok()).collect();
    (only, v.try_into().unwrap_or([0.0, 0.0, 1.0, 1.0]))
}

/// What is drawn on a layer at this moment.
pub fn strokes(l: &Layer, at: i32) -> &[crate::doc::Stroke] {
    if l.cels.is_empty() { &l.strokes } else { &l.cels[l.cel(at)].strokes }
}

/// Rounds off the corners of a picture.
fn corners(p: &mut Pic, r: f32) {
    let (w, h) = (p.w as f32 / 2.0, p.h as f32 / 2.0);
    let r = r.min(w).min(h);
    for (i, q) in p.px.as_chunks_mut::<4>().0.iter_mut().enumerate() {
        let (x, y) = ((i as u32 % p.w) as f32 + 0.5, (i as u32 / p.w) as f32 + 0.5);
        let (u, v) = ((x - w).abs() - w + r, (y - h).abs() - h + r);
        if u > 0.0 && v > 0.0 {
            let a = (0.5 - (u.hypot(v) - r)).clamp(0.0, 1.0);
            for c in q {
                *c = (*c as f32 * a).round() as u8;
            }
        }
    }
}

/// Takes still pictures of a project, one after the other, without reading its files again for each.
pub struct Shots {
    pub stage: Stage,
    canvas: Option<Tex>,
}
impl Shots {
    pub fn new(dir: impl AsRef<Path>) -> Shots {
        Shots { stage: Stage::new(dir), canvas: None }
    }
    pub fn take(&mut self, gpu: &Gpu, d: &Doc, w: u32, h: u32, ms: i64, facts: &Facts) -> Result<Pic, String> {
        let (w, h) = (w.clamp(1, 8192), h.clamp(1, 8192));
        let t = match self.canvas.take() {
            Some(t) if (t.w, t.h) == (w, h) => t,
            _ => gpu.canvas(w, h),
        };
        let mut e = gpu.device.create_command_encoder(&Default::default());
        self.stage.draw(gpu, &mut e, &Target::canvas(&t), d, ms, d.wrap(ms), Eye::cover(d, w as f32, h as f32), facts);
        gpu.submit([e.finish()]);
        let p = gpu.read(&t);
        self.canvas = Some(t);
        p
    }
}
/// One still picture of a project.
pub fn picture(gpu: &Gpu, dir: &Path, d: &Doc, w: u32, h: u32, ms: i64, facts: &Facts) -> Result<Pic, String> {
    Shots::new(dir).take(gpu, d, w, h, ms, facts)
}
