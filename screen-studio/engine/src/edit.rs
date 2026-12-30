//! The studio's editor: a page to draw on, layers, 3D models and keyframes.

mod draw;
mod list;
mod tabs;
mod time;

use crate::{
    app::{After, App},
    bring,
    doc::{Cel, Doc, Ease, Ink, Key, Layer, Model, Paint, Place, Shadow, Stroke as Line},
    gpu::{Gpu, Tex},
    kit::*,
    live::{self, Facts},
    model,
    page::{Eye, Stage, Target},
    pen::{self, Way},
    raster::{self, Pic},
    store, words,
};
use egui::{Align2, Pos2, Rect, Sense, Shape, Stroke, StrokeKind, Ui, Vec2, pos2, vec2};
use serde_json::json;
use std::{
    collections::{BTreeMap, BTreeSet, HashMap},
    path::{Path, PathBuf},
    sync::{Arc, mpsc},
};

#[derive(Clone, Copy, PartialEq, Debug)]
enum Tool {
    Move,
    Brush,
    Rub,
    Fill,
    Shape,
    Pen,
    Cut,
    Solid,
}

/// A colour that can be chosen, by hand or from the page.
#[derive(Clone, Copy, PartialEq, Debug)]
enum Slot {
    /// what the brush and the bucket paint with
    Ink,
    Fill,
    Fill2,
    Line,
    Shade,
    Back(usize),
    /// of a part of a model
    Mat,
}

/// What the finger holds.
enum Grab {
    None,
    /// layers as they were, and the middle of them
    Move {
        at: Pos2,
        all: Vec<(u32, Place)>,
        mid: Pos2,
    },
    Size {
        d: f32,
        all: Vec<(u32, Place)>,
        mid: Pos2,
    },
    Turn {
        a: f32,
        all: Vec<(u32, Place)>,
        mid: Pos2,
    },
    /// the camera of a model, or its light
    Orbit {
        at: Pos2,
        a: f32,
        b: f32,
        light: bool,
    },
    Pan {
        at: Pos2,
        pan: Vec2,
    },
    Pivot,
    Point(draw::Point),
    Lasso,
    /// a colour of the page
    Take,
    Brush,
    Rest,
}

/// Where the page lies on the screen.
#[derive(Clone, Copy)]
struct View {
    origin: Pos2,
    /// points of the screen for each unit of the page
    s: f32,
    /// pixels for each unit of the page
    px: f32,
    cv: Rect,
}
impl View {
    fn see(&self, p: Pos2) -> Pos2 {
        self.origin + p.to_vec2() * self.s
    }
    fn at(&self, p: Pos2) -> Pos2 {
        ((p - self.origin) / self.s).to_pos2()
    }
}

/// The two handles of the frame around what is chosen.
#[derive(Clone, Copy)]
struct Marks {
    turn: Pos2,
    size: Pos2,
}

pub struct Editor {
    pub id: String,
    /// where its files are
    dir: PathBuf,
    doc: Doc,
    stage: Stage,
    sel: Option<u32>,
    /// a whole folder is chosen
    band: Option<u32>,
    folded: BTreeSet<u32>,
    animate: bool,
    tool: Tool,
    tab: String,
    t: i32,
    play: Option<f64>,
    undo: Vec<String>,
    redo: Vec<String>,
    saved: String,
    dirty: bool,
    /// something was written since it was opened
    touched: bool,
    zoom: f32,
    pan: Vec2,
    scale: f32,
    ink: Ink,
    width: f32,
    rub: f32,
    rubs: &'static str,
    kind: &'static str,
    /// how much the brush calms the hand, 0..1
    steady: f32,
    /// the next line begins a layer of its own
    fresh: bool,
    alike: f32,
    every: bool,
    grab: Grab,
    down: Option<Pos2>,
    brush: Option<draw::Brushing>,
    /// the picture that the last line left behind: its layer, its mark, and how it looks
    base: Option<(u32, u64, Pic)>,
    /// a drawing or an outline whose box is as large as the page while something is drawn on it, and whether it turned around its middle
    wide: Option<(u32, bool)>,
    /// how large the brush is, while that is being changed
    ring: Option<f32>,
    lasso: Vec<Pos2>,
    pivot: bool,
    /// the outline that is changed point by point, in units of its layer, and the point that is chosen
    ways: Vec<Way>,
    node: Option<(usize, usize)>,
    adding: bool,
    /// the colour that the next touch of the page takes, the page as a picture, and what lies under the finger
    drop: Option<Slot>,
    shot: Option<(Pic, f32)>,
    seen: Option<(Ink, Pos2)>,
    canvas: Option<Tex>,
    pub tid: Option<egui::TextureId>,
    want: Option<(Eye, [u32; 4])>,
    now: f64,
    list: bool,
    mat: String,
    part: String,
    typing: Option<Typing>,
    snap: (bool, bool),
    /// the keyframe under the finger: its layer, its time now and at first, and where the finger came down
    diamond: Option<(u32, i32, i32, f32)>,
    copied: Option<Vec<(String, f32, Ease)>>,
    motion: Option<(&'static str, f32, i32)>,
    onion: bool,
    /// the speed curve is that of every step at once
    steps: bool,
    second: usize,
    /// something that takes a while and goes on beside the page
    work: Option<mpsc::Receiver<Result<draw::Work, &'static str>>>,
    /// where pictures can be touched: a small copy of how solid they are
    solid: HashMap<String, (u32, u32, Vec<u8>)>,
}

#[derive(Clone, Copy, PartialEq)]
enum Typing {
    Name,
    Words(u32),
    Layer(u32),
    Band(u32),
}

fn text_box(l: &mut Layer) {
    let t = if l.live.is_empty() { l.text.clone() } else { live::words(&l.live, &Facts::still()) };
    (l.w, l.h) = raster::text_size(l, &t);
}

/// A point of the page as seen from a layer's own middle.
fn into(l: &Layer, p: &Place, q: Pos2) -> Vec2 {
    let (s, c) = (-p.r).to_radians().sin_cos();
    let d = q - pos2(p.x, p.y);
    vec2((d.x * c - d.y * s) / p.sx + (p.ax - 0.5) * l.w, (d.x * s + d.y * c) / p.sy + (p.ay - 0.5) * l.h)
}
fn out_of(p: &Place, w: f32, h: f32, v: Vec2) -> Pos2 {
    let (s, c) = p.r.to_radians().sin_cos();
    let v = vec2((v.x + (0.5 - p.ax) * w) * p.sx, (v.y + (0.5 - p.ay) * h) * p.sy);
    pos2(p.x + v.x * c - v.y * s, p.y + v.x * s + v.y * c)
}
/// The corners of a layer on the page.
fn corners(l: &Layer, t: i32) -> [Pos2; 4] {
    let (p, l) = (l.place(t), l.look(t));
    [vec2(-0.5, -0.5), vec2(0.5, -0.5), vec2(0.5, 0.5), vec2(-0.5, 0.5)].map(|v| out_of(&p, l.w, l.h, vec2(v.x * l.w, v.y * l.h)))
}
/// The point of the page lies in the box of the layer, or at most `slop` beside it.
fn hits(l: &Layer, t: i32, q: Pos2, slop: f32) -> bool {
    let p = l.place(t);
    if !l.on || l.lock || p.sx == 0.0 || p.sy == 0.0 {
        return false;
    }
    let l = l.look(t);
    let d = into(&l, &p, q);
    d.x.abs() <= l.w / 2.0 + slop / p.sx.abs() && d.y.abs() <= l.h / 2.0 + slop / p.sy.abs()
}

/// Where the finger came down, when that was since the last picture.
fn came_down(ui: &Ui, f: Pos2) -> Pos2 {
    ui.input(|i| i.pointer.press_origin()).unwrap_or(f)
}
/// The finger's way since the last picture, from where it came down to where it was lifted, so that a quick line loses nothing at its ends.
fn path(ui: &Ui) -> Vec<Pos2> {
    use egui::Event as E;
    ui.input(|i| {
        let from = i.events.iter().position(|e| matches!(e, E::PointerButton { pressed: true, .. })).map_or(0, |n| n + 1);
        let mut way = vec![];
        for e in &i.events[from..] {
            match e {
                E::PointerMoved(p) => way.push(*p),
                E::PointerButton { pos, .. } => {
                    way.push(*pos);
                    break;
                }
                _ => {}
            }
        }
        way
    })
}
fn plain(k: &Kit, word: &str) -> String {
    k.w(word).replace('\u{200b}', "")
}

impl Editor {
    pub fn open(files: &Path, id: &str) -> Result<Editor, String> {
        let doc = store::load(files, id)?;
        let dir = store::dir(files, id);
        let mut stage = Stage::new(&dir);
        stage.lazy = true;
        let solid = (doc.layers.len() == 1).then(|| doc.layers[0].model.as_ref().map(|_| doc.layers[0].id)).flatten();
        Ok(Editor {
            id: id.into(),
            dir,
            saved: doc.text(),
            stage,
            sel: solid,
            band: None,
            folded: BTreeSet::new(),
            tab: if solid.is_some() { "camera" } else { "place" }.into(),
            doc,
            animate: false,
            tool: Tool::Move,
            t: 0,
            play: None,
            undo: vec![],
            redo: vec![],
            dirty: false,
            touched: false,
            zoom: 1.0,
            pan: Vec2::ZERO,
            scale: 1.0,
            ink: Ink::rgb(0x0068b0),
            width: 24.0,
            rub: 60.0,
            rubs: "",
            kind: "",
            steady: 0.2,
            fresh: false,
            alike: 0.15,
            every: true,
            grab: Grab::None,
            down: None,
            brush: None,
            base: None,
            wide: None,
            ring: None,
            lasso: vec![],
            pivot: false,
            ways: vec![],
            node: None,
            adding: false,
            drop: None,
            shot: None,
            seen: None,
            canvas: None,
            tid: None,
            want: None,
            now: 0.0,
            list: false,
            mat: String::new(),
            part: String::new(),
            typing: None,
            snap: (false, false),
            diamond: None,
            copied: None,
            motion: None,
            onion: true,
            steps: true,
            second: 0,
            work: None,
            solid: HashMap::new(),
        })
    }

    /// Size of the page.
    pub fn page(&self) -> (f32, f32) {
        (self.doc.w, self.doc.h)
    }
    /// A file has become a layer: it is put on top, or takes the place of what layer `swap` shows. False: they are of different kinds.
    pub fn bring(&mut self, l: Layer, swap: u32) -> bool {
        self.leave_pen();
        self.commit();
        self.tool = Tool::Move;
        self.list = false;
        if let Some(o) = self.doc.layers.iter_mut().find(|o| swap > 0 && o.id == swap) {
            if !bring::swap(o, &l) {
                return false;
            }
            self.stage.forget(swap);
        } else {
            self.add(l);
        }
        self.commit();
        true
    }
    /// A drawing with several layers: they lie in folders of their own, above everything else.
    pub fn bring_all(&mut self, mut v: Vec<Layer>, bands: BTreeMap<u32, String>) {
        self.leave_pen();
        self.commit();
        self.tool = Tool::Move;
        let mine: BTreeMap<u32, u32> = bands.iter().map(|(n, name)| (*n, self.doc.new_band(name))).collect();
        let rest = v.iter().any(|l| l.band == 0).then(|| self.doc.new_band(&words::plain("new_layers")));
        for l in &mut v {
            l.id = self.doc.next_id();
            l.band = mine.get(&l.band).copied().or(rest).unwrap_or(0);
            self.doc.layers.push(l.clone());
        }
        // a list tells best what has come
        self.pick(v.last().map(|l| l.id));
        self.list = true;
        self.commit();
    }
    /// The words that are chosen are written in this font from now on.
    pub fn font(&mut self, name: &str) {
        if let Some(l) = self.layer().filter(|l| l.kind == "text") {
            l.font = name.into();
            text_box(l);
            self.commit();
        }
    }

    /// Writes what was changed. True: something was written since it was opened.
    pub fn save(&mut self, files: &Path) -> bool {
        self.commit();
        self.tidy();
        if self.dirty {
            self.doc.made.clear();
            match store::save(files, &self.id, &self.doc) {
                Ok(()) => (self.dirty, self.touched) = (false, true),
                Err(e) => log::error!("save: {e}"),
            }
        }
        self.touched
    }

    /// The phone took the finger away in the middle of something: what it did so far stays.
    pub fn lost(&mut self) {
        if let Grab::Brush = std::mem::replace(&mut self.grab, Grab::None) {
            self.end(None);
        }
        self.down = None;
        self.diamond = None;
        self.snap = (false, false);
        self.lasso.clear();
        self.seen = None;
        self.commit();
    }
    fn commit(&mut self) {
        let now = self.doc.text();
        if now != self.saved {
            self.undo.push(std::mem::replace(&mut self.saved, now));
            if self.undo.len() > 60 {
                self.undo.remove(0);
            }
            self.redo.clear();
            self.dirty = true;
        }
    }
    fn step(&mut self, back: bool) {
        self.commit();
        let Some(t) = (if back { self.undo.pop() } else { self.redo.pop() }) else { return };
        let old = std::mem::replace(&mut self.saved, t);
        if back {
            self.redo.push(old)
        } else {
            self.undo.push(old)
        }
        if let Ok(d) = Doc::parse(&self.saved) {
            self.doc = d;
        }
        self.dirty = true;
        if self.one().is_none() {
            self.sel = None;
        }
        if self.band.is_some_and(|b| !self.doc.layers.iter().any(|l| l.band == b)) {
            self.band = None;
        }
        if self.tool == Tool::Pen {
            self.node = None;
            self.ways = self.one().map(pen::read).unwrap_or_default();
        }
    }

    pub fn typed(&mut self, t: &str, done: bool) {
        let Some(what) = self.typing else { return };
        let name = t.trim();
        match what {
            Typing::Name if !name.is_empty() => self.doc.name = name.into(),
            Typing::Layer(i) if !name.is_empty() => {
                if let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == i) {
                    l.name = name.chars().take(40).collect();
                }
            }
            Typing::Band(b) if !name.is_empty() => {
                self.doc.bands.insert(b, name.chars().take(40).collect());
            }
            Typing::Words(i) => {
                if let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == i) {
                    l.text = t.into();
                    l.live.clear();
                    text_box(l);
                }
            }
            _ => {}
        }
        if done {
            if let Typing::Words(i) = what {
                self.doc.layers.retain(|l| l.id != i || !l.text.trim().is_empty());
            }
            self.typing = None;
            self.commit();
        }
    }

    /// Goes one step back inside the editor; false = nothing left to close.
    pub fn back(&mut self) -> bool {
        if self.drop.take().is_some() || std::mem::take(&mut self.pivot) || std::mem::take(&mut self.list) || self.play.take().is_some() {
            return true;
        }
        if self.tool != Tool::Move {
            self.leave_pen();
            self.tool = Tool::Move;
            self.commit();
            return true;
        }
        false
    }

    // -------------------------------------------------------------------------------------------- what is chosen

    fn one(&self) -> Option<&Layer> {
        let s = self.sel?;
        self.doc.layers.iter().find(|l| l.id == s)
    }
    fn layer(&mut self) -> Option<&mut Layer> {
        let s = self.sel?;
        self.doc.layers.iter_mut().find(|l| l.id == s)
    }
    fn pick(&mut self, i: Option<u32>) {
        if i != self.sel || self.band.is_some() {
            self.tidy();
            (self.sel, self.band, self.pivot, self.motion) = (i, None, false, None);
            self.tab = match self.one().map(|l| l.kind.as_str()) {
                Some("model") => "camera",
                Some("text") if !self.animate => "text",
                _ => "place",
            }
            .into();
        }
    }
    fn pick_band(&mut self, b: u32) {
        self.tidy();
        (self.sel, self.band, self.pivot, self.motion) = (None, Some(b), false, None);
    }
    /// The layers that a finger moves now.
    fn held(&self) -> Vec<u32> {
        self.doc.layers.iter().filter(|l| !l.lock && self.band.map_or(Some(l.id) == self.sel, |b| l.band == b)).map(|l| l.id).collect()
    }
    /// The frame around what is chosen, and the point that it turns around.
    fn around(&self) -> Option<([Pos2; 4], Pos2)> {
        if let Some(b) = self.band {
            let mut r = Rect::NOTHING;
            self.doc.layers.iter().filter(|l| l.band == b && l.on).flat_map(|l| corners(l, self.t)).for_each(|p| r.extend_with(p));
            return r.is_finite().then(|| ([r.left_top(), r.right_top(), r.right_bottom(), r.left_bottom()], r.center()));
        }
        let l = self.one().filter(|l| l.on)?;
        let p = l.place(self.t);
        Some((corners(l, self.t), pos2(p.x, p.y)))
    }
    fn places(&self) -> Vec<(u32, Place)> {
        let held = self.held();
        self.doc.layers.iter().filter(|l| held.contains(&l.id)).map(|l| (l.id, l.place(self.t))).collect()
    }
    fn put(&mut self, i: u32, prop: &str, v: f32) {
        let (t, a) = (self.t, self.animate);
        self.play = None;
        if let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == i)
            && (l.val(prop, t) - v).abs() > 1e-5
        {
            l.set(prop, t, v, a);
        }
    }
    fn set(&mut self, prop: &str, v: f32) {
        if let Some(i) = self.sel {
            self.put(i, prop, v);
        }
    }
    /// Moves, sizes and turns layers around `mid` as they were in `all`.
    fn carry(&mut self, all: &[(u32, Place)], mid: Pos2, by: Vec2, g: f32, a: f32) {
        let (s, c) = a.to_radians().sin_cos();
        for (i, p) in all {
            let d = (pos2(p.x, p.y) - mid) * g;
            self.put(*i, "x", mid.x + by.x + d.x * c - d.y * s);
            self.put(*i, "y", mid.y + by.y + d.x * s + d.y * c);
            if g != 1.0 {
                self.put(*i, "sx", (p.sx * g).clamp(-20.0, 20.0));
                self.put(*i, "sy", (p.sy * g).clamp(-20.0, 20.0));
            }
            if a != 0.0 {
                self.put(*i, "r", p.r + a);
            }
        }
    }
    /// A new layer on top of all others; it is chosen.
    fn add(&mut self, mut l: Layer) -> u32 {
        self.tidy();
        l.id = self.doc.next_id();
        let i = l.id;
        self.doc.layers.push(l);
        self.pick(Some(i));
        i
    }
    fn model_of(&self, l: &Layer) -> Option<Arc<model::Model>> {
        l.model.as_ref().and_then(|m| self.stage.models.get(&m.src)).and_then(|m| m.as_ref().ok().cloned())
    }
    /// A finger on the page turns the model, not the layer it is on.
    fn spins(&self) -> bool {
        self.tool == Tool::Move && matches!(self.tab.as_str(), "camera" | "light" | "colour" | "pose" | "parts") && self.one().is_some_and(|l| l.kind == "model")
    }
    /// There is something to be seen of the layer at this point of the page.
    fn there(&mut self, i: u32, q: Pos2, slop: f32) -> bool {
        let Some(l) = self.doc.layers.iter().find(|l| l.id == i) else { return false };
        if !hits(l, self.t, q, slop) {
            return false;
        }
        let p = l.place(self.t);
        let u = into(l, &p, q) + vec2(l.w, l.h) / 2.0;
        match l.kind.as_str() {
            "draw" => {
                let slop = slop / p.sx.abs().max(0.01);
                crate::page::strokes(l, self.t).iter().any(|s| {
                    if s.b == "area" {
                        return inside(&s.p, &s.rings, u);
                    }
                    let far = s.w / 2.0 + slop;
                    !s.e && (s.p.as_chunks::<2>().0.iter().any(|a| (vec2(a[0], a[1]) - u).length() < far)
                        || s.p
                            .windows(4)
                            .step_by(2)
                            .any(|w| egui::emath::Rect::from_two_pos(pos2(w[0], w[1]), pos2(w[2], w[3])).expand(far).contains(u.to_pos2()) && beside(w, u) < far))
                })
            }
            "image" if l.frames.len() < 2 => {
                let (src, cut) = (l.src.clone(), [u.x / l.w, u.y / l.h]);
                let path = self.dir.join("assets").join(&src);
                let (w, h, a) = self.solid.entry(src).or_insert_with(|| {
                    let Some(p) = std::fs::read(path).ok().and_then(|b| Pic::from_file(&b).ok()) else { return (0, 0, vec![]) };
                    if p.px.iter().skip(3).step_by(4).step_by(7).all(|a| *a > 200) {
                        return (0, 0, vec![]); // solid everywhere
                    }
                    let p = p.shrink(160, 160);
                    (p.w, p.h, p.px.iter().skip(3).step_by(4).copied().collect())
                });
                if a.is_empty() {
                    return true;
                }
                let c = l.cut(*w as f32, *h as f32);
                let (x, y) = ((c[0] + cut[0] * (c[2] - c[0])) * *w as f32, (c[1] + cut[1] * (c[3] - c[1])) * *h as f32);
                let r = 2i32;
                (-r..=r).any(|dy| {
                    (-r..=r).any(|dx| {
                        let (x, y) = (x as i32 + dx, y as i32 + dy);
                        x >= 0 && y >= 0 && x < *w as i32 && y < *h as i32 && a[(y * *w as i32 + x) as usize] > 24
                    })
                })
            }
            _ => true,
        }
    }

    // -------------------------------------------------------------------------------------------- page and fingers

    pub fn paint(&mut self, gpu: &Gpu, enc: &mut wgpu::CommandEncoder, facts: &Facts) -> bool {
        let ghosts = self.ghosts();
        let (Some((eye, clip)), Some(c)) = (self.want.take(), &self.canvas) else { return self.work.is_some() };
        let ms = self.play.map_or(self.t as i64, |p| ((self.now - p) * 1000.0) as i64);
        self.stage.draw(gpu, enc, &Target { clip: Some(clip), ..Target::canvas(c) }, ghosts.as_ref().unwrap_or(&self.doc), ms, self.t, eye, facts);
        self.play.is_some() || self.stage.waiting() || self.work.is_some()
    }

    fn canvas(&mut self, ui: &mut Ui, app: &mut App, cv: Rect) {
        let k = app.density;
        let (w, h) = ((cv.width() * k).round().max(1.0) as u32, (cv.height() * k).round().max(1.0) as u32);
        if self.canvas.as_ref().is_none_or(|c| (c.w, c.h) != (w, h)) {
            let t = app.gpu.canvas(w, h);
            self.tid = Some(app.native(self.tid, &t.v));
            self.canvas = Some(t);
        }
        let fit = ((cv.width() - 32.0) / self.doc.w).min((cv.height() - 28.0) / self.doc.h);
        let s = fit * self.zoom;
        self.scale = s;
        let v = View { origin: cv.center() + self.pan - vec2(self.doc.w, self.doc.h) * s / 2.0, s, px: s * k, cv };
        let page = Rect::from_min_size(v.origin, vec2(self.doc.w, self.doc.h) * s);
        ui.painter().rect_filled(cv, 0.0, BACK);
        let p = ui.painter_at(cv);
        let see = page.intersect(cv);
        if self.doc.bg.first().is_none_or(|c| c.3 < 255) {
            let q = 9.0;
            let mut y = see.min.y;
            let mut row = 0;
            while y < see.max.y {
                let mut x = see.min.x + if row % 2 == 0 { 0.0 } else { q };
                while x < see.max.x {
                    p.rect_filled(Rect::from_min_size(pos2(x, y), Vec2::splat(q)).intersect(see), 0.0, egui::Color32::from_rgb(0xe2, 0xe7, 0xec));
                    x += q * 2.0;
                }
                y += q;
                row += 1;
            }
        }
        let px = |r: f32| (r * k).round().max(0.0) as u32;
        let clip = if see.is_positive() {
            let (x, y) = (px(see.min.x - cv.min.x).min(w - 1), px(see.min.y - cv.min.y).min(h - 1));
            [x, y, px(see.width()).min(w - x), px(see.height()).min(h - y)]
        } else {
            [0, 0, 0, 0]
        };
        self.want = Some((Eye { scale: v.px, x: (v.origin.x - cv.min.x) * k, y: (v.origin.y - cv.min.y) * k }, clip));
        p.image(self.tid.unwrap(), cv, Rect::from_min_max(Pos2::ZERO, pos2(1.0, 1.0)), WHITE);
        p.rect_stroke(page, 0.0, Stroke::new(1.0, egui::Color32::from_rgb(0xcf, 0xd7, 0xdf)), StrokeKind::Outside);

        let marks = self.marks(app, &p, &v);
        let mid = page.center();
        if self.snap.0 {
            p.line_segment([pos2(mid.x, see.min.y), pos2(mid.x, see.max.y)], Stroke::new(1.2, CORAL));
        }
        if self.snap.1 {
            p.line_segment([pos2(see.min.x, mid.y), pos2(see.max.x, mid.y)], Stroke::new(1.2, CORAL));
        }
        if let Some(e) = self.one().and_then(|l| l.model.as_ref()).and_then(|m| self.stage.models.get(&m.src)).and_then(|m| m.as_ref().err()) {
            let t = app.kit.fit(ui, e, &font(14.0, 500), cv.width() - 80.0);
            p.text(cv.center(), Align2::CENTER_CENTER, t, font(14.0, 500), CORAL);
        }
        self.fingers(ui, app, &v, marks);
        self.over_page(ui, app, &p, &v);
    }

    /// What is chosen gets a thin frame with two handles.
    fn marks(&self, app: &App, p: &egui::Painter, v: &View) -> Option<Marks> {
        if self.play.is_some() || !matches!(self.tool, Tool::Move | Tool::Cut) {
            return None;
        }
        let (c, mid) = self.around()?;
        let c = c.map(|q| v.see(q));
        let still = self.held().is_empty();
        p.add(Shape::closed_line(c.to_vec(), Stroke::new(1.6, if still { SOFT } else { SEA })));
        if self.tool == Tool::Cut {
            return None;
        }
        let safe = v.cv.shrink(22.0);
        if still {
            let at = ((c[0] + c[1].to_vec2()) / 2.0).clamp(safe.min, safe.max);
            p.circle_filled(at, 13.0, WHITE);
            p.circle_stroke(at, 13.0, Stroke::new(1.6, SOFT));
            app.kit.icon(p, "lock", at, 15.0, SOFT);
            return None;
        }
        let mid = v.see(mid);
        if self.pivot {
            p.circle_filled(mid, 11.0, WHITE);
            p.circle_stroke(mid, 11.0, Stroke::new(2.0, CORAL));
            p.circle_filled(mid, 4.0, CORAL);
            return Some(Marks { turn: mid, size: mid });
        }
        let up = (c[0] + c[1].to_vec2()) / 2.0;
        // away from the box, also when it turns around a point outside of it
        let out = (up - (c[2] + c[3].to_vec2()) / 2.0).normalized();
        let turn = (up + out * 30.0).clamp(safe.min, safe.max);
        // a little outside, so that something small can still be taken hold of between them
        let size = (c[2] + (c[2] - c[0]).normalized() * 10.0).clamp(safe.min, safe.max);
        for (at, icon) in [(turn, "loop"), (size, "size")] {
            p.circle_filled(at, 14.0, WHITE);
            p.circle_stroke(at, 14.0, Stroke::new(1.6, SEA));
            app.kit.icon(p, icon, at, 16.0, SEA);
        }
        Some(Marks { turn, size })
    }

    /// What is drawn over everything: outlines point by point, the line of the scissors, the colour under the finger, and one line that says what to do.
    fn over_page(&mut self, ui: &mut Ui, app: &App, p: &egui::Painter, v: &View) {
        if self.tool == Tool::Pen {
            self.points(p, v);
        }
        if self.tool == Tool::Brush && !self.animate {
            self.which_paper(ui, app, p, v);
        }
        if let Some(w) = self.ring {
            p.circle_filled(v.cv.center(), w * v.s / 2.0, INK.gamma_multiply(0.18));
            p.circle_stroke(v.cv.center(), w * v.s / 2.0, Stroke::new(1.5, WHITE));
        }
        if self.lasso.len() > 1 {
            let mut l: Vec<Pos2> = self.lasso.iter().map(|q| v.see(*q)).collect();
            p.add(Shape::line(l.clone(), Stroke::new(3.0, WHITE)));
            p.add(Shape::line(l.clone(), Stroke::new(1.6, CORAL)));
            l.push(l[0]);
            p.add(Shape::dashed_line(&l[l.len() - 2..], Stroke::new(1.6, CORAL), 5.0, 5.0));
        }
        if let Some((c, at)) = self.seen {
            let at = (at - vec2(0.0, 64.0)).max(v.cv.min + vec2(0.0, 34.0));
            p.circle_filled(at, 28.0, WHITE);
            p.circle_filled(at, 25.0, col(c));
            p.circle_stroke(at, 28.0, Stroke::new(1.5, INK));
        }
        let hint = if self.work.is_some() {
            "making"
        } else if self.drop.is_some() {
            "take_colour"
        } else if self.pivot {
            "pivot_hint"
        } else {
            match self.tool {
                Tool::Fill => "fill_hint",
                Tool::Pen if self.adding => "pen_hint",
                Tool::Pen => "points_hint",
                Tool::Cut => "cut_hint",
                _ => return,
            }
        };
        let t = app.kit.fit(ui, app.kit.w(hint), &font(12.5, 500), v.cv.width() - 60.0);
        let g = p.layout_no_wrap(t.to_string(), font(12.5, 500), WHITE);
        let r = Rect::from_center_size(pos2(v.cv.center().x, v.cv.min.y + 12.0 + g.size().y / 2.0), g.size() + vec2(24.0, 12.0));
        p.rect_filled(r, radius(14.0), INK.gamma_multiply(0.86));
        p.galley(r.min + vec2(12.0, 6.0), g, WHITE);
    }

    /// In the lower corners: which drawing the next line goes into, and a button that lets it begin a new one.
    fn which_paper(&mut self, ui: &mut Ui, app: &App, p: &egui::Painter, v: &View) {
        let k = &app.kit;
        let tag = |at: Pos2, icon: &str, text: &str, on: bool, right: bool| {
            let g = short(p, text, font(12.5, 500), if on { WHITE } else { INK }, 150.0);
            let size = vec2(g.size().x + 40.0, 30.0);
            let r = Rect::from_min_size(if right { at - vec2(size.x, size.y) } else { at - vec2(0.0, size.y) }, size);
            p.rect_filled(r, radius(15.0), if on { SEA } else { WHITE });
            p.rect_stroke(r, radius(15.0), Stroke::new(1.0, if on { SEA } else { LINE }), StrokeKind::Inside);
            k.icon(p, icon, pos2(r.min.x + 17.0, r.center().y), 16.0, if on { WHITE } else { SEA });
            p.galley(pos2(r.min.x + 29.0, r.center().y - g.size().y / 2.0), g, INK);
            r
        };
        if let Some(l) = self.one().filter(|l| l.kind == "draw" && !self.fresh) {
            tag(v.cv.left_bottom() + vec2(12.0, -10.0), "brush", &l.name, false, false);
        }
        let r = tag(v.cv.right_bottom() + vec2(-12.0, -10.0), "newlayer", &plain(k, "new_layer"), self.fresh, true);
        // a finger on it does not draw
        let a = ui.interact(r.expand(6.0), id("new layer"), Sense::click_and_drag());
        named(&a, k.w("new_layer"));
        if a.clicked() {
            self.fresh ^= true;
        }
    }

    fn fingers(&mut self, ui: &mut Ui, app: &mut App, v: &View, marks: Option<Marks>) {
        let a = ui.interact(v.cv, id("canvas"), Sense::drag());
        // two fingers: zoom and shift the page, or the camera of a chosen model
        if let Some(m) = ui.ctx().multi_touch()
            && v.cv.contains(m.start_pos)
        {
            if !matches!(self.grab, Grab::Rest) {
                if self.brush.take().is_some() {
                    (self.stage.brush, self.base) = (None, None);
                    if let Some(i) = self.sel {
                        self.stage.forget(i);
                    }
                }
                if let Ok(d) = Doc::parse(&self.saved) {
                    self.doc = d;
                }
                if self.one().is_none() {
                    self.sel = None;
                }
                if self.tool == Tool::Pen {
                    self.ways = self.one().map(pen::read).unwrap_or_default();
                    self.node = None;
                }
                (self.grab, self.seen) = (Grab::Rest, None);
                self.lasso.clear();
                self.snap = (false, false);
            }
            if self.spins() {
                let d = self.one().map_or(1.0, |l| l.val("dist", self.t));
                self.set("dist", (d / m.zoom_delta).clamp(0.3, 5.0));
            } else {
                let c = m.center_pos - v.cv.center();
                let z = (self.zoom * m.zoom_delta).clamp(0.5, 12.0);
                let f = z / self.zoom;
                self.zoom = z;
                self.pan = c - (c - self.pan) * f + m.translation_delta;
                if self.zoom <= 1.0 {
                    self.pan *= 0.8;
                }
            }
            return;
        }
        let Some(f) = a.interact_pointer_pos().or(ui.input(|i| i.pointer.latest_pos())) else { return };
        if a.drag_started() {
            let f = came_down(ui, f);
            let q = v.at(f);
            self.down = Some(f);
            self.play = None;
            self.grab = if self.work.is_some() {
                Grab::Rest
            } else if self.drop.is_some() {
                self.take(app, q, f, true);
                Grab::Take
            } else {
                match self.tool {
                    Tool::Brush | Tool::Rub => {
                        self.begin(app, q, v.px);
                        Grab::Brush
                    }
                    Tool::Pen => match self.pen_down(app, q, 20.0 / v.s) {
                        Grab::Rest => Grab::Pan { at: f, pan: self.pan },
                        g => g,
                    },
                    Tool::Cut if self.sel.is_some() => {
                        self.lasso = vec![q];
                        Grab::Lasso
                    }
                    Tool::Fill | Tool::Cut => Grab::Pan { at: f, pan: self.pan },
                    _ => self.hold(f, v, marks),
                }
            };
        }
        let over = a.drag_stopped();
        let tap = over && self.down.take().is_some_and(|p| p.distance(f) < 9.0) && app.held < 500;
        if a.dragged() || (over && (!tap || matches!(self.grab, Grab::Brush | Grab::Take))) {
            self.drag(ui, app, f, v);
        }
        if !over {
            return;
        }
        self.snap = (false, false);
        match std::mem::replace(&mut self.grab, Grab::None) {
            Grab::Brush => self.end(Some(&app.gpu)),
            Grab::Take => self.taken(),
            Grab::Lasso => self.cut_out(app),
            Grab::Rest | Grab::Size { .. } | Grab::Turn { .. } | Grab::Pivot | Grab::Point(_) => {}
            _ if self.tool == Tool::Pen => {}
            _ if tap && self.tool == Tool::Fill => self.pour(app, v.at(f)),
            _ if tap => self.choose(v.at(f), 8.0 / v.s),
            _ => {}
        }
        self.commit();
    }

    /// What a finger that comes down at `f` takes hold of.
    fn hold(&mut self, f: Pos2, v: &View, marks: Option<Marks>) -> Grab {
        let (here, q) = (self.t, v.at(f));
        let pan = Grab::Pan { at: f, pan: self.pan };
        let Some((c, mid)) = self.around() else { return pan };
        if self.pivot {
            return if v.see(mid).distance(f) < 40.0 { Grab::Pivot } else { pan };
        }
        if let Some(m) = marks {
            if f.distance(m.turn) < 26.0 {
                return Grab::Turn { a: (f - v.see(mid)).angle(), all: self.places(), mid };
            }
            if f.distance(m.size) < 26.0 {
                return Grab::Size { d: f.distance(v.see(mid)).max(4.0), all: self.places(), mid };
            }
        }
        let held = self.held();
        let mine = if self.band.is_some() {
            Rect::from_two_pos(c[0], c[2]).contains(q)
        } else {
            self.doc.layers.iter().any(|l| held.contains(&l.id) && hits(l, here, q, 10.0 / v.s))
        };
        if !mine {
            return pan;
        }
        if self.spins() {
            let light = self.tab == "light";
            let l = self.one().unwrap();
            let (a, b) = if light { (l.val("lyaw", here), l.val("lpitch", here)) } else { (l.val("yaw", here), l.val("pitch", here)) };
            return Grab::Orbit { at: f, a, b, light };
        }
        let mid = ((c[0].to_vec2() + c[2].to_vec2()) / 2.0).to_pos2();
        Grab::Move { at: f, all: self.places(), mid }
    }

    fn drag(&mut self, ui: &Ui, app: &App, f: Pos2, v: &View) {
        let mut g = std::mem::replace(&mut self.grab, Grab::None);
        match &mut g {
            Grab::Brush => {
                for q in path(ui) {
                    self.more(v.at(q));
                }
                self.drawn(&app.gpu);
            }
            Grab::Take => self.take(app, v.at(f), f, false),
            Grab::Lasso => {
                for q in path(ui) {
                    let q = v.at(q);
                    if self.lasso.last().is_none_or(|l| l.distance(q) * v.s > 3.0) {
                        self.lasso.push(q);
                    }
                }
            }
            Grab::Point(p) => self.pen_move(p, v.at(f), 3.0 / v.s),
            Grab::Pivot => {
                let here = self.t;
                if let Some(l) = self.layer() {
                    let u = into(l, &l.place(here), v.at(f));
                    let near = |v: f32| [0.0, 0.5, 1.0].into_iter().find(|n| (n - v).abs() < 0.03).unwrap_or(v);
                    let (x, y) = (near((u.x / l.w + 0.5).clamp(-2.0, 3.0)), near((u.y / l.h + 0.5).clamp(-2.0, 3.0)));
                    l.recentre(x, y, here);
                }
            }
            Grab::Move { at, all, mid } => {
                if (f - *at).length() > 5.0 {
                    let mut d = (f - *at) / v.s;
                    let near = 6.0 / v.s;
                    let to = vec2(self.doc.w / 2.0, self.doc.h / 2.0) - mid.to_vec2();
                    self.snap = ((d.x - to.x).abs() < near, (d.y - to.y).abs() < near);
                    if self.snap.0 {
                        d.x = to.x;
                    }
                    if self.snap.1 {
                        d.y = to.y;
                    }
                    self.carry(all, *mid, d, 1.0, 0.0);
                }
            }
            Grab::Size { d, all, mid } => self.carry(all, *mid, Vec2::ZERO, (f.distance(v.see(*mid)) / *d).max(0.02), 0.0),
            Grab::Turn { a, all, mid } => {
                let mut d = ((f - v.see(*mid)).angle() - *a).to_degrees();
                if let ([(i, p)], None) = (all.as_slice(), self.band) {
                    // on and on in the same direction, and a little sticky at every eighth
                    let old = self.doc.layers.iter().find(|l| l.id == *i).map_or(0.0, |l| l.val("r", self.t));
                    d += ((old - p.r - d) / 360.0).round() * 360.0;
                    let q = ((p.r + d) / 45.0).round() * 45.0;
                    if (p.r + d - q).abs() < 3.0 {
                        d = q - p.r;
                    }
                    if d == 0.0 {
                        self.put(*i, "r", p.r);
                    }
                }
                self.carry(all, *mid, Vec2::ZERO, 1.0, d);
            }
            Grab::Orbit { at, a, b, light } => {
                let d = f - *at;
                if d.length() > 3.0 {
                    if *light {
                        self.set("lyaw", (*a + d.x * 0.5 + 180.0).rem_euclid(360.0) - 180.0);
                        self.set("lpitch", (*b - d.y * 0.4).clamp(-30.0, 89.0));
                    } else {
                        self.set("yaw", *a - d.x * 0.45);
                        self.set("pitch", (*b + d.y * 0.4).clamp(-89.0, 89.0));
                    }
                }
            }
            Grab::Pan { at, pan } => {
                if (f - *at).length() > 5.0 && self.zoom > 1.0 {
                    self.pan = *pan + (f - *at);
                }
            }
            Grab::None | Grab::Rest => {}
        }
        self.grab = g;
    }

    /// A tap on the page chooses what can be seen there; tapping the same spot again reaches the next layer below.
    /// Beside the page nothing can be seen, so a tap there lets go.
    fn choose(&mut self, q: Pos2, slop: f32) {
        let page = Rect::from_min_size(Pos2::ZERO, vec2(self.doc.w, self.doc.h));
        let ids: Vec<u32> = if page.expand(slop).contains(q) { self.doc.layers.iter().rev().map(|l| l.id).collect() } else { vec![] };
        let all: Vec<u32> = ids.into_iter().filter(|i| self.there(*i, q, slop)).collect();
        let next = match self.sel.and_then(|s| all.iter().position(|i| *i == s)) {
            Some(i) => Some(all[(i + 1) % all.len()]),
            None => all.first().copied(),
        };
        self.pick(next);
    }

    // -------------------------------------------------------------------------------------------- bars and panels

    /// Gives true when the user wants to leave.
    pub fn ui(&mut self, ui: &mut Ui, app: &mut App, all: Rect) -> bool {
        self.now = ui.input(|i| i.time);
        self.finished(app);
        if let Some(p) = self.play {
            let ms = ((self.now - p) * 1000.0) as i64;
            self.t = self.doc.wrap(ms);
            if self.doc.looping == "once" && ms > self.doc.dur as i64 {
                self.play = None;
            }
        }
        let top = Rect::from_min_size(all.min + vec2(0.0, app.top), vec2(all.width(), 52.0));
        let much = self.animate && (self.sel.is_some() || self.band.is_some()) && self.tool == Tool::Move && matches!(self.tab.as_str(), "curve" | "motions" | "frames");
        let high = (if much {
            474.0
        } else if self.list {
            430.0
        } else if self.animate {
            372.0
        } else {
            312.0
        }) + app.bottom;
        let panel = Rect::from_min_max(pos2(all.min.x, all.max.y - high), all.max);
        let cv = Rect::from_min_max(top.left_bottom(), panel.right_top());
        self.canvas(ui, app, cv);
        let mut leave = false;
        let y = top.center().y;
        let k = app.kit.clone();
        if k.tap(ui, pos2(24.0, y), "back", 24.0, INK, "Back") {
            leave = true;
        }
        let name = Rect::from_min_max(pos2(50.0, top.min.y), pos2(top.max.x - 142.0, top.max.y));
        let a = ui.interact(name, id("name"), Sense::click());
        ui.painter().with_clip_rect(name).text(pos2(name.min.x, y), Align2::LEFT_CENTER, &self.doc.name, font(17.0, 600), INK);
        let faint = egui::Color32::from_rgb(0xb9, 0xc2, 0xcc);
        if k.tap(ui, pos2(top.max.x - 118.0, y), "undo", 23.0, if self.undo.is_empty() { faint } else { INK }, "Undo") {
            self.step(true);
        }
        if k.tap(ui, pos2(top.max.x - 74.0, y), "redo", 23.0, if self.redo.is_empty() { faint } else { INK }, "Redo") {
            self.step(false);
        }
        let done = k.tap(ui, pos2(top.max.x - 26.0, y), "check", 25.0, SEA, k.w("use"));
        if a.clicked() {
            self.typing = Some(Typing::Name);
            app.cmd(json!({"do": "type", "text": self.doc.name, "one": true}));
        }
        if done {
            let id = self.id.clone();
            app.after = Some(if self.doc.kind == "paper" { After::Use(id) } else { After::Pin(id) });
            leave = true;
        }

        ui.painter().rect_filled(panel, 0.0, WHITE);
        ui.painter().line_segment([panel.left_top(), panel.right_top()], Stroke::new(1.0, LINE));
        ui.interact(panel, id("under"), Sense::click_and_drag());
        let w = panel.width() - SIDE * 2.0;
        let row = Rect::from_min_size(panel.min + vec2(SIDE, 8.0), vec2(w - 58.0, 38.0));
        let now = if self.animate { "animate" } else { "design" };
        let to = ui
            .scope_builder(egui::UiBuilder::new().max_rect(row), |ui| k.segments(ui, &[("design", k.w("design")), ("animate", k.w("animate"))], now, row.width()))
            .inner;
        if let Some(m) = to {
            self.leave_pen();
            self.commit();
            self.animate = m == "animate";
            (self.tool, self.list, self.play) = (Tool::Move, false, None);
        }
        if k.tap(ui, pos2(panel.max.x - SIDE - 14.0, row.center().y), "library", 24.0, if self.list { SEA } else { INK }, k.w("layers")) {
            self.leave_pen();
            self.tool = if self.tool == Tool::Pen { Tool::Move } else { self.tool };
            self.list = !self.list;
        }
        let mut y = row.max.y + 8.0;
        if self.list {
            y += 2.0;
        } else if self.animate {
            let r = Rect::from_min_size(pos2(panel.min.x + SIDE, y), vec2(w, 156.0));
            self.timeline(ui, app, r);
            y += 160.0;
        } else {
            let r = Rect::from_min_size(pos2(panel.min.x + 6.0, y), vec2(panel.width() - 12.0, 58.0));
            self.tools(ui, app, r);
            y += 64.0;
        }
        let rest = Rect::from_min_max(pos2(panel.min.x + SIDE, y), pos2(panel.max.x - SIDE, panel.max.y - app.bottom));
        ui.scope_builder(egui::UiBuilder::new().max_rect(rest).id_salt((self.tool as u8, self.list, self.animate)), |ui| {
            ui.set_clip_rect(rest.expand2(vec2(SIDE, 0.0)));
            if self.list { self.layers(ui, app) } else { self.options(ui, app) }
        });
        leave
    }

    fn tools(&mut self, ui: &mut Ui, app: &mut App, r: Rect) {
        let k = app.kit.clone();
        let all = [
            ("move", "move"),
            ("brush", "brush"),
            ("rub", "rub"),
            ("bucket", "fill_tool"),
            ("shape", "shape"),
            ("text", "text"),
            ("picture", "picture"),
            ("cube", "three"),
        ];
        let now = match self.tool {
            Tool::Move | Tool::Cut => 0,
            Tool::Brush => 1,
            Tool::Rub => 2,
            Tool::Fill => 3,
            Tool::Shape | Tool::Pen => 4,
            Tool::Solid => 7,
        };
        let hit = ui.scope_builder(egui::UiBuilder::new().max_rect(r).id_salt("tools"), |ui| k.strip_on(ui, &all.map(|(i, w)| (i, k.w(w))), now, 8)).inner;
        let Some(i) = hit else { return };
        self.leave_pen();
        self.commit();
        (self.play, self.drop, self.pivot) = (None, None, false);
        match i {
            0 => self.tool = Tool::Move,
            1 => self.tool = Tool::Brush,
            2 => self.tool = Tool::Rub,
            3 => self.tool = Tool::Fill,
            4 => self.tool = Tool::Shape,
            7 => self.tool = Tool::Solid,
            5 => {
                self.tool = Tool::Move;
                let t = plain(&k, "write_here");
                let mut l = Layer::new(0, "text", &plain(&k, "text"), self.doc.w / 2.0, self.doc.h / 2.0, 1.0, 1.0);
                l.text = t.clone();
                l.size = (self.doc.w * 0.11).round();
                l.fill = Ink::rgb(0x10151c);
                text_box(&mut l);
                let i = self.add(l);
                self.commit();
                self.typing = Some(Typing::Words(i));
                app.cmd(json!({"do": "type", "text": t, "all": true}));
            }
            _ => app.ask_for("layer:0", "any", false),
        }
    }
}

/// How far a point is from the piece of a line between two points.
fn beside(w: &[f32], u: Vec2) -> f32 {
    let (a, b) = (vec2(w[0], w[1]), vec2(w[2], w[3]));
    let d = b - a;
    let f = if d.length_sq() > 0.0 { ((u - a).dot(d) / d.length_sq()).clamp(0.0, 1.0) } else { 0.0 };
    (a + d * f - u).length()
}
/// The point lies in an area with holes.
fn inside(p: &[f32], rings: &[u32], u: Vec2) -> bool {
    let n = p.len() / 2;
    let mut from = 0;
    let mut odd = false;
    for to in rings.iter().map(|r| *r as usize).chain([n]) {
        let to = to.min(n);
        for i in from..to {
            let j = if i + 1 < to { i + 1 } else { from };
            let (a, b) = (vec2(p[i * 2], p[i * 2 + 1]), vec2(p[j * 2], p[j * 2 + 1]));
            if (a.y > u.y) != (b.y > u.y) && u.x < (b.x - a.x) * (u.y - a.y) / (b.y - a.y) + a.x {
                odd = !odd;
            }
        }
        from = to;
    }
    odd
}
