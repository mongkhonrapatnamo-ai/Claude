//! The studio's editor: a page to draw on, layers, 3D models and keyframes.

use crate::{
    app::{After, App},
    bring,
    doc::{Doc, Ease, Ink, Layer, Model, Paint, Place, Stroke as Line},
    gpu::{Gpu, Tex},
    kit::*,
    live::{self, Facts},
    model,
    page::{Eye, Stage, Target},
    raster, store, words,
};
use egui::{Align2, Pos2, Rect, Sense, Shape, Stroke, StrokeKind, Ui, Vec2, pos2, vec2};
use serde_json::json;
use std::{collections::BTreeMap, path::Path, sync::Arc};

#[derive(Clone, Copy, PartialEq, Debug)]
enum Tool {
    Move,
    Brush,
    Rub,
    Shape,
    Solid,
}

#[derive(Clone, Debug)]
enum Grab {
    None,
    Move { at: Pos2, x: f32, y: f32 },
    Size { d: f32, sx: f32, sy: f32 },
    Turn { a: f32, r: f32 },
    Orbit { at: Pos2, yaw: f32, pitch: f32 },
    Pan { at: Pos2, pan: Vec2 },
    Brush,
    Rest,
}

/// A brush line while the finger is still down.
struct Brushing {
    layer: u32,
    base: raster::Pic,
    scale: f32,
    pad: f32,
    line: Line,
    done: usize,
}

pub struct Editor {
    pub id: String,
    doc: Doc,
    stage: Stage,
    sel: Option<u32>,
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
    ink: Ink,
    width: f32,
    rub: f32,
    grab: Grab,
    down: Option<Pos2>,
    brush: Option<Brushing>,
    canvas: Option<Tex>,
    pub tid: Option<egui::TextureId>,
    want: Option<(Eye, [u32; 4])>,
    now: f64,
    list: bool,
    mat: String,
    part: String,
    typing: Option<Option<u32>>,
    snap: (bool, bool),
    /// the keyframe under the finger: its layer, its time now and at first, and where the finger came down
    diamond: Option<(u32, i32, i32, f32)>,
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

impl Editor {
    pub fn open(files: &Path, id: &str) -> Result<Editor, String> {
        let doc = store::load(files, id)?;
        let mut stage = Stage::new(store::dir(files, id));
        stage.lazy = true;
        let solid = (doc.layers.len() == 1).then(|| doc.layers[0].model.as_ref().map(|_| doc.layers[0].id)).flatten();
        Ok(Editor {
            id: id.into(),
            saved: doc.text(),
            stage,
            sel: solid,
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
            ink: Ink::rgb(0x0068b0),
            width: 24.0,
            rub: 60.0,
            grab: Grab::None,
            down: None,
            brush: None,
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
        })
    }

    /// Size of the page.
    pub fn page(&self) -> (f32, f32) {
        (self.doc.w, self.doc.h)
    }
    /// A file has become a layer: it is put on top, or takes the place of what layer `swap` shows. False: they are of different kinds.
    pub fn bring(&mut self, l: Layer, swap: u32) -> bool {
        self.commit();
        self.tool = Tool::Move;
        self.list = false;
        if let Some(o) = self.doc.layers.iter_mut().find(|o| swap > 0 && o.id == swap) {
            if !bring::swap(o, &l) {
                return false;
            }
            self.stage.forget(swap);
        } else {
            self.tab = if l.kind == "model" { "camera" } else { "place" }.into();
            self.add(l);
        }
        self.commit();
        true
    }
    /// A drawing with several layers: they lie in folders of their own, above everything else.
    pub fn bring_all(&mut self, mut v: Vec<Layer>, bands: BTreeMap<u32, String>) {
        self.commit();
        (self.tool, self.tab) = (Tool::Move, "place".into());
        let mine: BTreeMap<u32, u32> = bands.iter().map(|(n, name)| (*n, self.doc.new_band(name))).collect();
        let rest = v.iter().any(|l| l.band == 0).then(|| self.doc.new_band(&words::plain("new_layers")));
        for l in &mut v {
            l.id = self.doc.next_id();
            l.band = mine.get(&l.band).copied().or(rest).unwrap_or(0);
            self.doc.layers.push(l.clone());
        }
        // a list tells best what has come
        (self.sel, self.list) = (v.last().map(|l| l.id), true);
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
            self.end();
        }
        self.down = None;
        self.diamond = None;
        self.snap = (false, false);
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
        if !self.doc.layers.iter().any(|l| Some(l.id) == self.sel) {
            self.sel = None;
        }
    }

    pub fn typed(&mut self, t: &str, done: bool) {
        match self.typing {
            Some(None) => {
                if !t.trim().is_empty() {
                    self.doc.name = t.trim().into();
                }
            }
            Some(Some(i)) => {
                if let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == i) {
                    l.text = t.into();
                    l.live.clear();
                    text_box(l);
                }
            }
            None => return,
        }
        if done {
            if let Some(Some(i)) = self.typing {
                self.doc.layers.retain(|l| l.id != i || !l.text.trim().is_empty());
            }
            self.typing = None;
            self.commit();
        }
    }

    /// Goes one step back inside the editor; false = nothing left to close.
    pub fn back(&mut self) -> bool {
        if self.list {
            self.list = false;
        } else if self.play.is_some() {
            self.play = None;
        } else if self.tool != Tool::Move {
            self.tool = Tool::Move;
        } else {
            return false;
        }
        true
    }

    fn layer(&mut self) -> Option<&mut Layer> {
        let s = self.sel?;
        self.doc.layers.iter_mut().find(|l| l.id == s)
    }
    fn set(&mut self, prop: &str, v: f32) {
        let (t, a) = (self.t, self.animate);
        self.play = None;
        if let Some(l) = self.layer() {
            l.set(prop, t, v, a);
        }
    }
    fn add(&mut self, mut l: Layer) -> u32 {
        l.id = self.doc.next_id();
        let i = l.id;
        self.sel = Some(i);
        self.doc.layers.push(l);
        i
    }
    fn model_of(&self, l: &Layer) -> Option<Arc<model::Model>> {
        l.model.as_ref().and_then(|m| self.stage.models.get(&m.src)).and_then(|m| m.as_ref().ok().cloned())
    }

    // -------------------------------------------------------------------------------------------- page and fingers

    pub fn paint(&mut self, gpu: &Gpu, enc: &mut wgpu::CommandEncoder, facts: &Facts) -> bool {
        let (Some((eye, clip)), Some(c)) = (self.want.take(), &self.canvas) else { return false };
        let ms = self.play.map_or(self.t as i64, |p| ((self.now - p) * 1000.0) as i64);
        self.stage.draw(gpu, enc, &Target { clip: Some(clip), ..Target::canvas(c) }, &self.doc, ms, self.t, eye, facts);
        self.play.is_some() || self.stage.waiting()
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
        let origin = cv.center() + self.pan - vec2(self.doc.w, self.doc.h) * s / 2.0;
        let page = Rect::from_min_size(origin, vec2(self.doc.w, self.doc.h) * s);
        let see = |p: Pos2| origin + p.to_vec2() * s;
        let at = |p: Pos2| ((p - origin) / s).to_pos2();
        ui.painter().rect_filled(cv, 0.0, BACK);
        let p = ui.painter_at(cv);
        if self.doc.bg.first().is_none_or(|c| c.3 < 255) {
            let v = page.intersect(cv);
            let q = 9.0;
            let mut y = v.min.y;
            let mut row = 0;
            while y < v.max.y {
                let mut x = v.min.x + if row % 2 == 0 { 0.0 } else { q };
                while x < v.max.x {
                    p.rect_filled(Rect::from_min_size(pos2(x, y), Vec2::splat(q)).intersect(v), 0.0, egui::Color32::from_rgb(0xe2, 0xe7, 0xec));
                    x += q * 2.0;
                }
                y += q;
                row += 1;
            }
        }
        let v = page.intersect(cv);
        let px = |r: f32| (r * k).round().max(0.0) as u32;
        let clip = if v.is_positive() {
            let (x, y) = (px(v.min.x - cv.min.x).min(w - 1), px(v.min.y - cv.min.y).min(h - 1));
            [x, y, px(v.width()).min(w - x), px(v.height()).min(h - y)]
        } else {
            [0, 0, 0, 0]
        };
        let eye = Eye { scale: s * k, x: (origin.x - cv.min.x) * k, y: (origin.y - cv.min.y) * k };
        self.want = Some((eye, clip));
        p.image(self.tid.unwrap(), cv, Rect::from_min_max(Pos2::ZERO, pos2(1.0, 1.0)), WHITE);
        p.rect_stroke(page, 0.0, Stroke::new(1.0, egui::Color32::from_rgb(0xcf, 0xd7, 0xdf)), StrokeKind::Outside);

        // what is chosen gets a thin frame with two handles
        let here = self.t;
        let chosen = self.sel.and_then(|i| self.doc.layers.iter().find(|l| l.id == i && l.on)).map(|l| (l.place(here), l.w, l.h, l.kind.clone()));
        let show = self.tool == Tool::Move && self.play.is_none();
        let mut handles = None;
        if let (Some((q, lw, lh, _)), true) = (&chosen, show) {
            let c = [vec2(-0.5, -0.5), vec2(0.5, -0.5), vec2(0.5, 0.5), vec2(-0.5, 0.5)].map(|v| see(out_of(q, *lw, *lh, vec2(v.x * lw, v.y * lh))));
            p.add(Shape::closed_line(c.to_vec(), Stroke::new(1.6, SEA)));
            let up = (c[0] + c[1].to_vec2()) / 2.0;
            let mid = see(pos2(q.x, q.y));
            let dir = (up - mid).normalized();
            let mut turn = up + dir * 30.0;
            let safe = cv.shrink(22.0);
            turn = turn.clamp(safe.min, safe.max);
            let big = c[2].clamp(safe.min, safe.max);
            for (at, icon) in [(turn, "loop"), (big, "size")] {
                p.circle_filled(at, 14.0, WHITE);
                p.circle_stroke(at, 14.0, Stroke::new(1.6, SEA));
                app.kit.icon(&p, icon, at, 16.0, SEA);
            }
            handles = Some((turn, big, mid));
        }
        let mid = page.center();
        if self.snap.0 {
            p.line_segment([pos2(mid.x, v.min.y), pos2(mid.x, v.max.y)], Stroke::new(1.2, CORAL));
        }
        if self.snap.1 {
            p.line_segment([pos2(v.min.x, mid.y), pos2(v.max.x, mid.y)], Stroke::new(1.2, CORAL));
        }
        if let Some(e) = self
            .sel
            .and_then(|i| self.doc.layers.iter().find(|l| l.id == i))
            .and_then(|l| l.model.as_ref())
            .and_then(|m| self.stage.models.get(&m.src))
            .and_then(|m| m.as_ref().err())
        {
            let t = app.kit.fit(ui, e, &font(14.0, 500), cv.width() - 80.0);
            p.text(cv.center(), Align2::CENTER_CENTER, t, font(14.0, 500), CORAL);
        }

        // two fingers: zoom and shift the page, or the camera of a chosen model
        let a = ui.interact(cv, id("canvas"), Sense::drag());
        let spin = self.tab != "place" && chosen.as_ref().is_some_and(|c| c.3 == "model") && self.tool == Tool::Move;
        if let Some(m) = ui.ctx().multi_touch()
            && cv.contains(m.start_pos)
        {
            if !matches!(self.grab, Grab::Rest) {
                if self.brush.take().is_some() {
                    self.stage.brush = None;
                    if let Some(i) = self.sel {
                        self.stage.forget(i);
                    }
                }
                if let Ok(d) = Doc::parse(&self.saved) {
                    self.doc = d;
                }
                self.grab = Grab::Rest;
                self.snap = (false, false);
            }
            if spin {
                let d = self.layer().map_or(1.0, |l| l.val("dist", here));
                self.set("dist", (d / m.zoom_delta).clamp(0.3, 5.0));
            } else {
                let c = m.center_pos - cv.center();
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
            self.down = Some(f);
            let q = at(f);
            let slop = 10.0 / s;
            self.grab = match self.tool {
                Tool::Brush | Tool::Rub => {
                    self.begin(app, q, eye.scale);
                    Grab::Brush
                }
                _ => {
                    self.play = None;
                    let hits = |l: &Layer| {
                        let p = l.place(here);
                        let d = into(l, &p, q);
                        l.on && p.sx != 0.0 && p.sy != 0.0 && d.x.abs() <= l.w / 2.0 + slop / p.sx.abs() && d.y.abs() <= l.h / 2.0 + slop / p.sy.abs()
                    };
                    if let Some((turn, big, mid)) = handles
                        && f.distance(turn) < 26.0
                    {
                        let _ = big;
                        Grab::Turn { a: (f - mid).angle(), r: chosen.as_ref().unwrap().0.r }
                    } else if let Some((_, big, mid)) = handles
                        && f.distance(big) < 26.0
                    {
                        let c = &chosen.as_ref().unwrap().0;
                        Grab::Size { d: f.distance(mid).max(4.0), sx: c.sx, sy: c.sy }
                    } else {
                        let mine = self.sel.is_some_and(|i| self.doc.layers.iter().any(|l| l.id == i && hits(l)));
                        if mine && spin {
                            let l = self.layer().unwrap();
                            Grab::Orbit { at: f, yaw: l.val("yaw", here), pitch: l.val("pitch", here) }
                        } else {
                            let hit =
                                if mine { self.sel } else { self.doc.layers.iter().rev().find(|l| hits(l) && (l.kind != "draw" || l.w < self.doc.w)).map(|l| l.id) };
                            match hit {
                                Some(i) if mine => {
                                    let c = self.doc.layers.iter().find(|l| l.id == i).unwrap().place(here);
                                    Grab::Move { at: f, x: c.x, y: c.y }
                                }
                                _ => Grab::Pan { at: f, pan: self.pan },
                            }
                        }
                    }
                }
            };
        }
        let over = a.drag_stopped();
        let tap = over && self.down.take().is_some_and(|p| p.distance(f) < 9.0) && app.held < 500;
        if a.dragged() || (over && (!tap || matches!(self.grab, Grab::Brush))) {
            match self.grab.clone() {
                Grab::Brush => {
                    for q in path(ui) {
                        self.more(&app.gpu, at(q));
                    }
                }
                Grab::Move { at: o, x, y } => {
                    let d = (f - o) / s;
                    if (f - o).length() > 5.0 {
                        let (mut nx, mut ny) = (x + d.x, y + d.y);
                        let near = 6.0 / s;
                        self.snap = ((nx - self.doc.w / 2.0).abs() < near, (ny - self.doc.h / 2.0).abs() < near);
                        if self.snap.0 {
                            nx = self.doc.w / 2.0;
                        }
                        if self.snap.1 {
                            ny = self.doc.h / 2.0;
                        }
                        self.set("x", nx);
                        self.set("y", ny);
                    }
                }
                Grab::Size { d, sx, sy } => {
                    if let Some((_, _, mid)) = handles {
                        let g = (f.distance(mid) / d).max(0.02);
                        self.set("sx", (sx * g).clamp(-20.0, 20.0));
                        self.set("sy", (sy * g).clamp(-20.0, 20.0));
                    }
                }
                Grab::Turn { a, r } => {
                    if let Some((_, _, mid)) = handles {
                        let mut d = ((f - mid).angle() - a).to_degrees();
                        let old = self.layer().map_or(0.0, |l| l.val("r", here));
                        while r + d - old > 180.0 {
                            d -= 360.0;
                        }
                        while r + d - old < -180.0 {
                            d += 360.0;
                        }
                        let mut n = r + d;
                        let q = (n / 45.0).round() * 45.0;
                        if (n - q).abs() < 3.0 {
                            n = q;
                        }
                        self.set("r", n);
                    }
                }
                Grab::Orbit { at: o, yaw, pitch } => {
                    let d = f - o;
                    if self.tab == "light" {
                        self.orbit_light(o, f);
                    } else if d.length() > 3.0 {
                        self.set("yaw", yaw - d.x * 0.45);
                        self.set("pitch", (pitch + d.y * 0.4).clamp(-89.0, 89.0));
                    }
                }
                Grab::Pan { at: o, pan } => {
                    if (f - o).length() > 5.0 && self.zoom > 1.0 {
                        self.pan = pan + (f - o);
                    }
                }
                Grab::None | Grab::Rest => {}
            }
        }
        if over {
            let g = std::mem::replace(&mut self.grab, Grab::None);
            self.snap = (false, false);
            if let Grab::Brush = g {
                self.end();
            } else if tap && !matches!(g, Grab::Rest | Grab::Size { .. } | Grab::Turn { .. }) {
                let q = at(f);
                let slop = 8.0 / s;
                let all: Vec<u32> = self
                    .doc
                    .layers
                    .iter()
                    .rev()
                    .filter(|l| {
                        let p = l.place(here);
                        let d = into(l, &p, q);
                        l.on && p.sx != 0.0 && p.sy != 0.0 && d.x.abs() <= l.w / 2.0 + slop && d.y.abs() <= l.h / 2.0 + slop
                    })
                    .map(|l| l.id)
                    .collect();
                // tapping the same spot again reaches the next layer below
                let next = match self.sel.and_then(|s| all.iter().position(|i| *i == s)) {
                    Some(i) if all.len() > 1 => Some(all[(i + 1) % all.len()]),
                    Some(i) => Some(all[i]),
                    None => all.first().copied(),
                };
                if next != self.sel {
                    self.sel = next;
                    self.tab = if next.is_some_and(|i| self.doc.layers.iter().any(|l| l.id == i && l.kind == "model")) { "camera" } else { "place" }.into();
                }
            }
            self.commit();
        }
    }

    fn orbit_light(&mut self, from: Pos2, to: Pos2) {
        let d = to - from;
        let h = self.t;
        if let Some(Grab::Orbit { at, .. }) = Some(self.grab.clone()) {
            let _ = at;
            let (y, p) = self.layer().map_or((0.0, 0.0), |l| (l.val("lyaw", h), l.val("lpitch", h)));
            self.set("lyaw", (y + d.x * 0.5 + 180.0).rem_euclid(360.0) - 180.0);
            self.set("lpitch", (p - d.y * 0.4).clamp(-30.0, 89.0));
            if let Grab::Orbit { at, .. } = &mut self.grab {
                *at = to;
            }
        }
    }

    fn begin(&mut self, app: &App, q: Pos2, scale: f32) {
        let mine = self.sel.is_some_and(|i| self.doc.layers.iter().any(|l| l.id == i && l.kind == "draw"));
        let rub = self.tool == Tool::Rub;
        if !mine {
            match self.doc.layers.iter().rev().find(|l| l.kind == "draw" && l.on) {
                Some(l) if rub => self.sel = Some(l.id),
                _ if rub => return,
                _ => {
                    let n = self.doc.layers.iter().filter(|l| l.kind == "draw").count() + 1;
                    let (w, h) = (self.doc.w, self.doc.h);
                    let name = format!("{} {n}", app.kit.w("brush").replace('\u{200b}', ""));
                    self.add(Layer::new(0, "draw", &name, w / 2.0, h / 2.0, w, h));
                }
            }
        }
        let here = self.t;
        let Some(i) = self.sel else { return };
        let Some(l) = self.doc.layers.iter().find(|l| l.id == i).cloned() else { return };
        let p = l.place(here);
        if p.sx == 0.0 || p.sy == 0.0 {
            return;
        }
        let u = into(&l, &p, q) + vec2(l.w, l.h) / 2.0;
        let Some((base, k, pad)) = self.stage.begin(&app.gpu, &l, scale, here) else { return };
        let line = Line { c: self.ink, w: (if rub { self.rub } else { self.width }) / p.sx.abs(), e: rub, p: vec![u.x, u.y], ..Default::default() };
        self.brush = Some(Brushing { layer: i, base, scale: k, pad: pad as f32, line, done: 0 });
        self.drawn(&app.gpu);
    }
    fn more(&mut self, gpu: &Gpu, q: Pos2) {
        let here = self.t;
        let Some(b) = &mut self.brush else { return };
        let Some(l) = self.doc.layers.iter().find(|l| l.id == b.layer) else { return };
        let u = into(l, &l.place(here), q) + vec2(l.w, l.h) / 2.0;
        let n = b.line.p.len();
        if (u - vec2(b.line.p[n - 2], b.line.p[n - 1])).length() * b.scale < 2.0 {
            return;
        }
        b.line.p.extend([(u.x * 10.0).round() / 10.0, (u.y * 10.0).round() / 10.0]);
        self.drawn(gpu);
    }
    /// Draws only the corner of the layer where the line grew.
    fn drawn(&mut self, gpu: &Gpu) {
        let Some(b) = &mut self.brush else { return };
        let from = b.done.saturating_sub(6) & !1;
        b.done = b.line.p.len();
        let (mut lo, mut hi) = (Vec2::splat(f32::MAX), Vec2::splat(f32::MIN));
        for q in b.line.p[from..].as_chunks::<2>().0 {
            lo = lo.min(vec2(q[0], q[1]));
            hi = hi.max(vec2(q[0], q[1]));
        }
        let r = b.line.w / 2.0 * b.scale + 3.0;
        let x0 = (lo.x * b.scale + b.pad - r).floor().max(0.0) as u32;
        let y0 = (lo.y * b.scale + b.pad - r).floor().max(0.0) as u32;
        let x1 = ((hi.x * b.scale + b.pad + r).ceil().max(0.0) as u32).min(b.base.w);
        let y1 = ((hi.y * b.scale + b.pad + r).ceil().max(0.0) as u32).min(b.base.h);
        if x1 <= x0 || y1 <= y0 {
            return;
        }
        let (w, h) = (x1 - x0, y1 - y0);
        let mut px = Vec::with_capacity((w * h * 4) as usize);
        for y in y0..y1 {
            let a = ((y * b.base.w + x0) * 4) as usize;
            px.extend_from_slice(&b.base.px[a..a + (w * 4) as usize]);
        }
        if let Some(mut m) = tiny_skia::PixmapMut::from_bytes(&mut px, w, h) {
            raster::draw_stroke(&mut m, &b.line, tiny_skia::Transform::from_row(b.scale, 0.0, 0.0, b.scale, b.pad - x0 as f32, b.pad - y0 as f32));
        }
        self.stage.patch(gpu, b.layer, &raster::Pic { w, h, px }, x0, y0);
    }
    fn end(&mut self) {
        let Some(b) = self.brush.take() else { return };
        if let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == b.layer) {
            l.strokes.push(b.line);
            self.stage.settle(l, self.t);
        }
    }

    // -------------------------------------------------------------------------------------------- bars and panels

    /// Gives true when the user wants to leave.
    pub fn ui(&mut self, ui: &mut Ui, app: &mut App, all: Rect) -> bool {
        self.now = ui.input(|i| i.time);
        if let Some(p) = self.play {
            let ms = ((self.now - p) * 1000.0) as i64;
            self.t = self.doc.wrap(ms);
            if self.doc.looping == "once" && ms > self.doc.dur as i64 {
                self.play = None;
            }
        }
        let top = Rect::from_min_size(all.min + vec2(0.0, app.top), vec2(all.width(), 52.0));
        let high = (if self.animate { 372.0 } else { 312.0 }) + app.bottom;
        let panel = Rect::from_min_max(pos2(all.min.x, all.max.y - high), all.max);
        let cv = Rect::from_min_max(top.left_bottom(), panel.right_top());
        self.canvas(ui, app, cv);
        let mut leave = false;
        let y = top.center().y;
        let k = &app.kit;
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
            self.typing = Some(None);
            let n = self.doc.name.clone();
            app.cmd(json!({"do": "type", "text": n, "one": true}));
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
        let k = &app.kit;
        if let Some(m) = ui
            .scope_builder(egui::UiBuilder::new().max_rect(row), |ui| {
                k.segments(ui, &[("design", k.w("design")), ("animate", k.w("animate"))], if self.animate { "animate" } else { "design" }, row.width())
            })
            .inner
        {
            self.commit();
            self.animate = m == "animate";
            if self.animate {
                self.tool = Tool::Move;
                if !matches!(self.tab.as_str(), "place" | "camera" | "light" | "parts") {
                    self.tab = "place".into();
                }
            } else {
                self.play = None;
            }
        }
        if k.tap(ui, pos2(panel.max.x - SIDE - 14.0, row.center().y), "library", 24.0, if self.list { SEA } else { INK }, k.w("layers")) {
            self.list = !self.list;
        }
        let mut y = row.max.y + 8.0;
        if self.animate {
            let r = Rect::from_min_size(pos2(panel.min.x + SIDE, y), vec2(w, 156.0));
            self.timeline(ui, app, r);
            y += 160.0;
        } else {
            let r = Rect::from_min_size(pos2(panel.min.x + 8.0, y), vec2(panel.width() - 16.0, 58.0));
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
        let w = r.width() / 7.0;
        let now = match self.tool {
            Tool::Move => 0,
            Tool::Brush => 1,
            Tool::Rub => 2,
            Tool::Shape => 3,
            Tool::Solid => 6,
        };
        let mut hit = None;
        for (i, (icon, word)) in [("move", "move"), ("brush", "brush"), ("rub", "rub"), ("shape", "shape"), ("text", "text"), ("picture", "picture"), ("cube", "three")]
            .into_iter()
            .enumerate()
        {
            let c = Rect::from_min_size(r.min + vec2(w * i as f32, 0.0), vec2(w, 58.0));
            let a = ui.interact(c, id(("tool", i)), Sense::click());
            let on = i == now;
            if on || a.is_pointer_button_down_on() {
                ui.painter().rect_filled(c.shrink2(vec2(3.0, 1.0)), radius(16.0), if on { FOAM } else { BACK });
            }
            app.kit.icon(ui.painter(), icon, pos2(c.center().x, c.min.y + 21.0), 23.0, if on { SEA } else { INK });
            ui.painter().text(pos2(c.center().x, c.min.y + 44.0), Align2::CENTER_CENTER, app.kit.w(word), font(11.0, 500), if on { SEA } else { SOFT });
            if a.clicked() {
                hit = Some(i);
            }
        }
        if let Some(i) = hit {
            self.commit();
            self.list = false;
            self.play = None;
            match i {
                0 => self.tool = Tool::Move,
                1 => self.tool = Tool::Brush,
                2 => self.tool = Tool::Rub,
                3 => self.tool = Tool::Shape,
                6 => self.tool = Tool::Solid,
                4 => {
                    self.tool = Tool::Move;
                    let t = app.kit.w("write_here").replace('\u{200b}', "");
                    let mut l = Layer::new(0, "text", &app.kit.w("text").replace('\u{200b}', ""), self.doc.w / 2.0, self.doc.h / 2.0, 1.0, 1.0);
                    l.text = t.clone();
                    l.size = (self.doc.w * 0.11).round();
                    l.fill = Ink::rgb(0x10151c);
                    text_box(&mut l);
                    let i = self.add(l);
                    self.tab = "text".into();
                    self.commit();
                    self.typing = Some(Some(i));
                    app.cmd(json!({"do": "type", "text": t, "all": true}));
                }
                _ => {
                    app.ask_for("layer:0", "any", false);
                }
            }
        }
    }

    fn scroll(&mut self, ui: &mut Ui, f: impl FnOnce(&mut Self, &mut Ui)) {
        let key = format!("{}{:?}", self.tab, self.sel);
        down(ui, &key, |ui| {
            f(self, ui);
            ui.add_space(12.0);
        });
    }

    /// A line whose changes make keyframes while animating.
    fn dial(&mut self, ui: &mut Ui, k: &Kit, word: &str, prop: &str, lo: f32, hi: f32, unit: &str) {
        let h = self.t;
        let Some(l) = self.layer() else { return };
        let mut v = l.val(prop, h);
        if unit == "°" && hi > 90.0 && lo < -90.0 {
            v = (v + 180.0).rem_euclid(360.0) - 180.0;
            if v == -180.0 {
                v = 180.0;
            }
        }
        let d = k.slider(ui, k.w(word), &mut v, lo, hi, |v| match unit {
            "%" => format!("{}%", (v * 100.0).round()),
            "" => format!("{}", v.round()),
            u => format!("{}{u}", v.round()),
        });
        if d != Did::Nothing {
            let h0 = self.layer().map_or(0.0, |l| l.val(prop, h));
            if (h0 - v).abs() > 1e-4 {
                self.set(prop, v);
            }
        }
        if d == Did::Done {
            self.commit();
        }
    }

    fn options(&mut self, ui: &mut Ui, app: &mut App) {
        match self.tool {
            Tool::Brush => {
                let k = &app.kit;
                self.scroll(ui, |e, ui| {
                    let hi = (e.doc.w * 0.2).max(20.0);
                    k.slider(ui, k.w("size"), &mut e.width, 2.0, hi, |v| format!("{}", v.round()));
                    let mut c = e.ink;
                    k.colours(ui, &mut c, true);
                    e.ink = c;
                });
                return;
            }
            Tool::Rub => {
                let k = &app.kit;
                let hi = (self.doc.w * 0.3).max(30.0);
                k.slider(ui, k.w("size"), &mut self.rub, 4.0, hi, |v| format!("{}", v.round()));
                return;
            }
            Tool::Shape => {
                let w = ui.available_width() / 4.0;
                let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 96.0), Sense::hover());
                for (i, s) in ["rect", "oval", "star", "line"].into_iter().enumerate() {
                    let c = Rect::from_min_size(r.min + vec2(w * i as f32, 0.0), vec2(w, 92.0)).shrink(5.0);
                    let a = ui.interact(c, id(("shape", i)), Sense::click());
                    ui.painter().rect_filled(c, radius(18.0), if a.is_pointer_button_down_on() { LINE } else { BACK });
                    app.kit.icon(ui.painter(), s, pos2(c.center().x, c.min.y + 32.0), 30.0, SEA);
                    ui.painter().text(pos2(c.center().x, c.max.y - 16.0), Align2::CENTER_CENTER, app.kit.w(s), font(13.0, 500), INK);
                    if a.clicked() {
                        let u = self.doc.w.min(self.doc.h) * 0.36;
                        let mut l = Layer::new(
                            0,
                            "shape",
                            &app.kit.w(s).replace('\u{200b}', ""),
                            self.doc.w / 2.0,
                            self.doc.h / 2.0,
                            u,
                            if s == "line" { (u * 0.07).round().max(4.0) } else { u },
                        );
                        l.shape = s.into();
                        l.fill = self.ink;
                        if s == "rect" {
                            l.round = (u * 0.12).round();
                        }
                        self.add(l);
                        self.tool = Tool::Move;
                        self.tab = "colour".into();
                        self.commit();
                    }
                }
                return;
            }
            Tool::Solid => {
                let w = ui.available_width();
                app.kit.say(ui, app.kit.w("blender_2"), 13.5, 400, SOFT);
                ui.add_space(12.0);
                let half = (w - 12.0) / 2.0;
                let (mut pick, mut shark) = (false, false);
                ui.horizontal(|ui| {
                    pick = app.kit.pill(ui, app.kit.w("bring_in"), "bring", true, half);
                    ui.add_space(12.0);
                    shark = app.kit.pill(ui, "Shark", "cube", false, half);
                });
                if pick {
                    app.ask_for("layer:0", "model", false);
                }
                if shark {
                    let s = self.doc.w.min(self.doc.h);
                    let mut l = Layer::new(0, "model", "Shark", self.doc.w / 2.0, self.doc.h / 2.0, s, s);
                    l.model = Some(Model { src: "shark.glb".into(), ..Default::default() });
                    self.add(l);
                    self.tool = Tool::Move;
                    self.tab = "camera".into();
                    let _ = store::shark(app.files(), &self.id);
                    self.commit();
                }
                return;
            }
            Tool::Move => {}
        }
        let Some(l) = self.layer().cloned() else {
            let k = &app.kit;
            self.scroll(ui, |e, ui| {
                k.say(ui, k.w("move_hint"), 14.0, 400, SOFT);
                ui.add_space(10.0);
                if e.animate {
                    return;
                }
                k.say(ui, k.w("background"), 15.0, 600, INK);
                ui.add_space(8.0);
                let n = if e.doc.bg.first().is_none_or(|c| c.3 == 0) {
                    "clear"
                } else if e.doc.bg.len() > 1 {
                    "two_colours"
                } else {
                    "one_colour"
                };
                let all = [("one_colour", k.w("one_colour")), ("two_colours", k.w("two_colours")), ("clear", k.w("clear"))];
                let w = ui.available_width();
                if let Some(m) = k.segments(ui, &all, n, w) {
                    let a = e.doc.bg.first().copied().filter(|c| c.3 > 0).unwrap_or(Ink::rgb(0xffffff));
                    e.doc.bg = match m.as_str() {
                        "clear" => vec![Ink(0, 0, 0, 0)],
                        "two_colours" => vec![a, Ink::rgb(0x9bd3ee)],
                        _ => vec![a],
                    };
                    e.commit();
                }
                ui.add_space(6.0);
                if n != "clear" {
                    let which: usize = if n == "two_colours" {
                        let pick = ui.data(|d| d.get_temp::<usize>(id("bg"))).unwrap_or(0);
                        ui.add_space(4.0);
                        if let Some(m) = k.segments(ui, &[("0", k.w("colour_top")), ("1", k.w("colour_bottom"))], if pick == 0 { "0" } else { "1" }, w) {
                            ui.data_mut(|d| d.insert_temp(id("bg"), (m == "1") as usize));
                        }
                        pick
                    } else {
                        0
                    };
                    let mut c = e.doc.bg[which.min(e.doc.bg.len() - 1)];
                    let d = k.colours(ui, &mut c, false);
                    if d != Did::Nothing {
                        let i = which.min(e.doc.bg.len() - 1);
                        e.doc.bg[i] = c;
                    }
                    if d == Did::Done {
                        e.commit();
                    }
                }
            });
            return;
        };
        let tabs: Vec<(&str, &str)> = match l.kind.as_str() {
            "model" if self.animate => vec!["place", "camera", "light", "parts"],
            "model" => vec!["camera", "colour", "light", "pose", "parts", "place"],
            _ if self.animate => vec!["place"],
            "shape" => vec!["place", "colour", "outline"],
            "text" => vec!["text", "colour", "place"],
            "image" => vec!["place", "replace"],
            _ => vec!["place"],
        }
        .into_iter()
        .map(|t| (t, app.kit.w(t)))
        .collect();
        if !tabs.iter().any(|t| t.0 == self.tab) {
            self.tab = tabs[0].0.into();
        }
        if tabs.len() > 1 {
            if let Some(t) = app.kit.chips(ui, "tabs", &tabs, &self.tab) {
                self.tab = t;
            }
            ui.add_space(8.0);
        }
        let mut cmds: Vec<serde_json::Value> = vec![];
        let k = &app.kit;
        self.scroll(ui, |e, ui| e.tab_page(ui, k, l, &mut cmds));
        for c in cmds {
            app.cmd(c);
        }
    }

    fn tab_page(&mut self, ui: &mut Ui, k: &Kit, l: Layer, cmds: &mut Vec<serde_json::Value>) {
        let here = self.t;
        let full = ui.available_width();
        match self.tab.as_str() {
            "place" => {
                let mut v = l.val("sx", here).abs().max(0.02).log2();
                let old = v;
                let d = k.slider(ui, k.w("size"), &mut v, -3.5, 3.5, |v| format!("{}%", (v.exp2() * 100.0).round()));
                if d != Did::Nothing && (v - old).abs() > 1e-4 {
                    let g = (v - old).exp2();
                    let (a, b) = (l.val("sx", here) * g, l.val("sy", here) * g);
                    self.set("sx", a);
                    self.set("sy", b);
                }
                if d == Did::Done {
                    self.commit();
                }
                self.dial(ui, k, "turn", "r", -180.0, 180.0, "°");
                self.dial(ui, k, "fade", "o", 0.0, 1.0, "%");
            }
            "camera" => {
                self.dial(ui, k, "side", "yaw", -180.0, 180.0, "°");
                self.dial(ui, k, "tilt", "pitch", -89.0, 89.0, "°");
                self.dial(ui, k, "near", "dist", 0.3, 3.0, "%");
                self.dial(ui, k, "lens", "fov", 10.0, 90.0, "°");
            }
            "light" => {
                self.dial(ui, k, "side", "lyaw", -180.0, 180.0, "°");
                self.dial(ui, k, "height", "lpitch", -30.0, 89.0, "°");
                self.dial(ui, k, "power", "lpower", 0.0, 3.0, "%");
                self.dial(ui, k, "soft", "amb", 0.0, 3.0, "%");
            }
            "outline" => {
                let hi = (l.w.min(l.h) * 0.3).max(8.0);
                let mut lw = l.lw;
                let mut d = k.slider(ui, k.w("outline"), &mut lw, 0.0, hi, |v| format!("{}", v.round()));
                let mut c = l.line;
                if lw > 0.0 && c.3 == 0 {
                    c = Ink::rgb(0xffffff);
                }
                let mut round = l.round;
                if l.shape == "rect" {
                    let r = l.w.min(l.h) / 2.0;
                    let x = k.slider(ui, k.w("corner"), &mut round, 0.0, r, |v| format!("{}", v.round()));
                    if x != Did::Nothing {
                        d = x;
                    }
                }
                let x = k.colours(ui, &mut c, true);
                if x != Did::Nothing {
                    d = x;
                }
                if d != Did::Nothing {
                    if let Some(l) = self.layer() {
                        l.lw = lw.round();
                        l.line = c;
                        l.round = round.round();
                    }
                }
                if d == Did::Done {
                    self.commit();
                }
            }
            "text" => {
                let half = (full - 12.0) / 2.0;
                if k.pill(ui, k.w("edit_text"), "text", true, full) {
                    self.typing = Some(Some(l.id));
                    cmds.push(json!({"do": "type", "text": l.text}));
                }
                let _ = half;
                ui.add_space(8.0);
                let mut s = l.size;
                let hi = self.doc.w * 0.5;
                let d = k.slider(ui, k.w("size"), &mut s, 8.0, hi, |v| format!("{}", v.round()));
                let mut w = l.weight as f32;
                let d2 = k.slider(ui, k.w("weight"), &mut w, 400.0, 700.0, |v| format!("{}", (v / 100.0).round() * 100.0));
                if (d, d2) != (Did::Nothing, Did::Nothing) {
                    if let Some(l) = self.layer() {
                        l.size = s.round();
                        l.weight = ((w / 100.0).round() * 100.0) as u16;
                        text_box(l);
                    }
                }
                if d == Did::Done || d2 == Did::Done {
                    self.commit();
                }
                ui.add_space(6.0);
                k.say(ui, k.w("live"), 14.0, 600, INK);
                ui.add_space(6.0);
                if let Some(p) = k.chips(
                    ui,
                    "live",
                    &[("", "–"), ("HH:mm", "17:36"), ("HH", "17"), ("mm", "36"), ("EEE d MMM", "Tue 29 Dec"), ("EEEE", "Tuesday"), ("d MMMM", "29 December")],
                    &l.live,
                ) {
                    if let Some(l) = self.layer() {
                        l.live = p;
                        text_box(l);
                    }
                    self.commit();
                }
            }
            "replace" => {
                if k.pill(ui, k.w("replace"), "replace", true, full) {
                    cmds.push(json!({"do": "pick", "for": format!("layer:{}", l.id), "what": "media", "many": false}));
                }
            }
            "colour" if l.model.is_none() => {
                let mut c = l.fill;
                let d = k.colours(ui, &mut c, true);
                if d != Did::Nothing
                    && let Some(l) = self.layer()
                {
                    l.fill = c;
                }
                if d == Did::Done {
                    self.commit();
                }
            }
            "colour" => {
                let Some(m) = self.model_of(&l) else { return };
                let names: Vec<(&str, &str)> = m.mats.iter().filter(|m| !m.name.is_empty()).map(|m| (m.name.as_str(), m.name.as_str())).collect();
                if names.is_empty() {
                    return;
                }
                if !names.iter().any(|n| n.0 == self.mat) {
                    self.mat = names[0].0.into();
                }
                if let Some(n) = k.chips(ui, "mats", &names, &self.mat) {
                    self.mat = n;
                }
                ui.add_space(6.0);
                let a = m.mats.iter().find(|m| m.name == self.mat).unwrap();
                let own = l.model.as_ref().and_then(|m| m.mats.get(&self.mat)).cloned().unwrap_or_default();
                let enc = |v: f32| (if v <= 0.0031308 { v * 12.92 } else { 1.055 * v.powf(1.0 / 2.4) - 0.055 } * 255.0).round() as u8;
                let mut c = own.c.unwrap_or(Ink(enc(a.base[0]), enc(a.base[1]), enc(a.base[2]), 255));
                let mut shine = 1.0 - own.r.unwrap_or(a.rough);
                let mut metal = own.m.unwrap_or(a.metal);
                let pct = |v: f32| format!("{}%", (v * 100.0).round());
                let d = [k.slider(ui, k.w("shine"), &mut shine, 0.0, 1.0, pct), k.slider(ui, k.w("metal"), &mut metal, 0.0, 1.0, pct), k.colours(ui, &mut c, false)];
                let name = self.mat.clone();
                if d.iter().any(|d| *d != Did::Nothing)
                    && let Some(md) = self.layer().and_then(|l| l.model.as_mut())
                {
                    let e: &mut Paint = md.mats.entry(name).or_default();
                    if d[0] != Did::Nothing {
                        e.r = Some(1.0 - shine);
                    }
                    if d[1] != Did::Nothing {
                        e.m = Some(metal);
                    }
                    if d[2] != Did::Nothing {
                        e.c = Some(c);
                    }
                }
                if d.contains(&Did::Done) {
                    self.commit();
                }
            }
            "pose" => {
                let Some(m) = self.model_of(&l) else { return };
                let md = l.model.as_ref().unwrap();
                let keys: Vec<String> = (0..m.clips.len()).map(|i| i.to_string()).collect();
                let mut all: Vec<(&str, &str)> = vec![("-1", k.w("still"))];
                for (i, c) in m.clips.iter().enumerate() {
                    all.push((&keys[i], &c.name));
                }
                if let Some(p) = k.chips(ui, "poses", &all, &md.clip.to_string()) {
                    if let Some(md) = self.layer().and_then(|l| l.model.as_mut()) {
                        md.clip = p.parse().unwrap_or(-1);
                    }
                    self.commit();
                }
                ui.add_space(8.0);
                let mut s = md.speed;
                let d = k.slider(ui, k.w("speed"), &mut s, 0.0, 3.0, |v| format!("{}%", (v * 100.0).round()));
                if d != Did::Nothing
                    && let Some(md) = self.layer().and_then(|l| l.model.as_mut())
                {
                    md.speed = (s * 20.0).round() / 20.0;
                }
                if d == Did::Done {
                    self.commit();
                }
                ui.add_space(8.0);
                if k.pill(ui, k.w(if self.play.is_some() { "pause" } else { "play" }), if self.play.is_some() { "pause" } else { "play" }, false, full) {
                    self.play = if self.play.is_some() { None } else { Some(self.now - self.t as f64 / 1000.0) };
                }
            }
            "parts" => {
                let Some(m) = self.model_of(&l) else { return };
                let names: Vec<(&str, &str)> = m.nodes.iter().filter(|n| n.mesh).map(|n| (n.name.as_str(), n.name.as_str())).collect();
                if names.is_empty() {
                    return;
                }
                if !names.iter().any(|n| n.0 == self.part) {
                    self.part = names[0].0.into();
                }
                if let Some(n) = k.chips(ui, "parts", &names, &self.part) {
                    self.part = n;
                }
                ui.add_space(8.0);
                let n = self.part.clone();
                let on = l.model.as_ref().and_then(|m| m.parts.get(&n)).is_none_or(|p| p.on);
                if !self.animate {
                    let half = (full - 12.0) / 2.0;
                    ui.horizontal(|ui| {
                        if k.pill(ui, k.w(if on { "hide" } else { "show" }), if on { "eyeoff" } else { "eye" }, false, half) {
                            if let Some(md) = self.layer().and_then(|l| l.model.as_mut()) {
                                md.parts.entry(n.clone()).or_default().on = !on;
                            }
                            self.commit();
                        }
                        ui.add_space(12.0);
                        if k.pill(ui, k.w("reset"), "undo", false, half) {
                            if let Some(l) = self.layer() {
                                if let Some(md) = l.model.as_mut() {
                                    md.parts.remove(&n);
                                }
                                let p = format!("p:{n}:");
                                l.keys.retain(|k, _| !k.starts_with(&p));
                            }
                            self.commit();
                        }
                    });
                    ui.add_space(4.0);
                }
                let axis = |w: &str, a: &str| format!("{} {a}", k.w(w).replace('\u{200b}', ""));
                for (w, f, lo, hi, u) in [
                    ("move", "tx", -100.0, 100.0, "%n"),
                    ("move", "ty", -100.0, 100.0, "%n"),
                    ("move", "tz", -100.0, 100.0, "%n"),
                    ("turn", "rx", -180.0, 180.0, "°"),
                    ("turn", "ry", -180.0, 180.0, "°"),
                    ("turn", "rz", -180.0, 180.0, "°"),
                    ("size", "s", 0.05, 3.0, "%"),
                ] {
                    let label = if f == "s" { k.w("size").to_string() } else { axis(w, &f[1..].to_uppercase()) };
                    let p = format!("p:{n}:{f}");
                    self.dial(ui, k, &label, &p, lo, hi, if u == "%n" { "" } else { u });
                }
            }
            _ => {}
        }
    }

    fn layers(&mut self, ui: &mut Ui, app: &mut App) {
        let k = &app.kit;
        let ids: Vec<u32> = self.doc.layers.iter().rev().map(|l| l.id).collect();
        let mut act: Option<(u32, u8)> = None;
        self.scroll(ui, |e, ui| {
            if ids.is_empty() {
                k.say(ui, k.w("empty"), 14.0, 400, SOFT);
            }
            for i in &ids {
                let l = e.doc.layers.iter().find(|l| l.id == *i).unwrap();
                let (r, a) = ui.allocate_exact_size(vec2(ui.available_width(), 46.0), Sense::click());
                let on = e.sel == Some(*i);
                if on {
                    ui.painter().rect_filled(r.expand2(vec2(8.0, 0.0)), radius(14.0), FOAM);
                }
                let icon = match l.kind.as_str() {
                    "shape" => l.shape.as_str(),
                    "text" => "text",
                    "image" => {
                        if l.frames.len() > 1 {
                            "moving"
                        } else {
                            "picture"
                        }
                    }
                    "model" => "cube",
                    _ => "brush",
                };
                k.icon(ui.painter(), icon, pos2(r.min.x + 12.0, r.center().y), 21.0, if l.on { SEA } else { SOFT });
                ui.painter().with_clip_rect(Rect::from_min_max(r.min, pos2(r.max.x - 180.0, r.max.y))).text(
                    pos2(r.min.x + 34.0, r.center().y),
                    Align2::LEFT_CENTER,
                    &l.name,
                    font(15.0, 500),
                    if l.on { INK } else { SOFT },
                );
                if a.clicked() {
                    act = Some((*i, 0));
                }
                for (n, (icon, name)) in [("trash", "delete"), ("down", "down"), ("up", "up"), (if l.on { "eye" } else { "eyeoff" }, "show")].into_iter().enumerate() {
                    if k.tap(ui, pos2(r.max.x - 14.0 - 42.0 * n as f32, r.center().y), icon, 20.0, INK, k.w(name)) {
                        act = Some((*i, n as u8 + 1));
                    }
                }
            }
        });
        if let Some((i, what)) = act {
            let n = self.doc.layers.iter().position(|l| l.id == i).unwrap();
            match what {
                0 => {
                    self.sel = Some(i);
                    self.tool = Tool::Move;
                }
                1 => {
                    self.doc.layers.remove(n);
                    if self.sel == Some(i) {
                        self.sel = None;
                    }
                }
                2 if n > 0 => self.doc.layers.swap(n, n - 1),
                3 if n + 1 < self.doc.layers.len() => self.doc.layers.swap(n, n + 1),
                4 => self.doc.layers[n].on ^= true,
                _ => {}
            }
            self.commit();
        }
    }

    // -------------------------------------------------------------------------------------------- time

    fn timeline(&mut self, ui: &mut Ui, app: &mut App, r: Rect) {
        let k = &app.kit;
        let y = r.min.y + 18.0;
        let on = self.play.is_some();
        let c = pos2(r.min.x + 20.0, y);
        let a = ui.interact(Rect::from_center_size(c, Vec2::splat(44.0)), id("play"), Sense::click());
        ui.painter().circle_filled(c, 18.0, INK);
        k.icon(ui.painter(), if on { "pause" } else { "play" }, c, 18.0, WHITE);
        if a.clicked() {
            if on {
                self.play = None;
            } else {
                let from = if self.doc.looping == "once" && self.t >= self.doc.dur { 0 } else { self.t };
                self.play = Some(self.now - from as f64 / 1000.0);
            }
        }
        ui.painter().text(
            pos2(r.min.x + 48.0, y),
            Align2::LEFT_CENTER,
            format!("{:.1} / {:.1} s", self.t as f32 / 1000.0, self.doc.dur as f32 / 1000.0),
            font(14.0, 500),
            INK,
        );
        let x = r.max.x;
        if k.tap(ui, pos2(r.min.x + 148.0, y), "minus", 18.0, SOFT, "Shorter") {
            self.doc.dur = (self.doc.dur - 500).max(500);
            self.t = self.t.min(self.doc.dur);
            self.commit();
        }
        if k.tap(ui, pos2(r.min.x + 182.0, y), "plus", 18.0, SOFT, "Longer") {
            self.doc.dur = (self.doc.dur + 500).min(60_000);
            self.commit();
        }
        let mode = match self.doc.looping.as_str() {
            "swing" => ("swing", "redo"),
            "once" => ("once", "next"),
            _ => ("loop", "loop"),
        };
        if k.tap(ui, pos2(r.min.x + 222.0, y), mode.1, 20.0, SEA, k.w(mode.0)) {
            self.doc.looping = match mode.0 {
                "loop" => "swing",
                "swing" => "once",
                _ => "loop",
            }
            .into();
            self.commit();
            let t = k.w(&self.doc.looping).to_string();
            app.say(t);
        }
        let here = self.t;
        let k = &app.kit;
        let near = self.layer().map(|l| l.moments()).unwrap_or_default().into_iter().find(|m| (m - here).abs() < 40);
        if let Some(m) = near {
            let e = self.layer().map_or(Ease::Smooth, |l| l.ease_at(m));
            let (icon, next, word) = match e {
                Ease::Even => ("line", Ease::Smooth, "smooth"),
                Ease::Hold => ("jump", Ease::Even, "even"),
                _ => ("smooth", Ease::Hold, "jump"),
            };
            if k.tap(ui, pos2(x - 66.0, y), icon, 20.0, SEA, "Ease") {
                if let Some(l) = self.layer() {
                    l.set_ease(m, next);
                }
                self.commit();
                let t = k.w(word).to_string();
                app.say(t);
            } else if k.tap(ui, pos2(x - 20.0, y), "keydel", 22.0, CORAL, k.w("key_del")) {
                if let Some(l) = self.layer() {
                    l.drop_moment(m);
                }
                self.commit();
            }
        } else if self.sel.is_some() && k.tap(ui, pos2(x - 20.0, y), "keyadd", 22.0, CORAL, k.w("key_add")) {
            let solid = self.tab != "place";
            if let Some(l) = self.layer() {
                let mut p: Vec<String> = l.keys.keys().cloned().collect();
                if p.is_empty() {
                    p = if l.kind == "model" && solid { vec!["yaw", "pitch", "dist"] } else { vec!["x", "y", "sx", "sy", "r", "o"] }
                        .into_iter()
                        .map(String::from)
                        .collect();
                }
                for q in p {
                    let v = l.val(&q, here);
                    l.key(&q, here, v);
                }
            }
            self.commit();
        }
        // ruler and one row for each layer
        let x0 = r.min.x + 92.0;
        let x1 = r.max.x - 8.0;
        let dur = self.doc.dur.max(1) as f32;
        let px = |t: i32| x0 + (x1 - x0) * t as f32 / dur;
        let p = ui.painter().clone();
        let ry = r.min.y + 48.0;
        let step = if self.doc.dur > 20_000 {
            5000
        } else if self.doc.dur > 8000 {
            2000
        } else {
            1000
        };
        for t in (0..=self.doc.dur).step_by(step) {
            p.text(pos2(px(t), ry), Align2::CENTER_CENTER, t / 1000, font(10.5, 500), SOFT);
        }
        let body = Rect::from_min_max(pos2(r.min.x, ry + 9.0), r.max);
        let rows: Vec<(u32, String, Vec<i32>, bool)> = self.doc.layers.iter().rev().map(|l| (l.id, l.name.clone(), l.moments(), l.on)).collect();
        let mut pick = None;
        let mut spots: Vec<(u32, i32, Pos2)> = vec![];
        ui.scope_builder(egui::UiBuilder::new().max_rect(body), |ui| {
            ui.set_clip_rect(body);
            down(ui, "rows", |ui| {
                for (i, n, m, on) in &rows {
                    let (q, _) = ui.allocate_exact_size(vec2(body.width(), 30.0), Sense::hover());
                    let a = ui.interact(Rect::from_min_max(q.min, pos2(x0 - 10.0, q.max.y)), id(("row", i)), Sense::click());
                    let sel = self.sel == Some(*i);
                    let p = ui.painter();
                    if sel {
                        p.rect_filled(q, radius(10.0), FOAM);
                    }
                    p.with_clip_rect(Rect::from_min_max(q.min, pos2(x0 - 12.0, q.max.y)).intersect(body)).text(
                        pos2(q.min.x + 6.0, q.center().y),
                        Align2::LEFT_CENTER,
                        n,
                        font(12.5, 500),
                        if *on { INK } else { SOFT },
                    );
                    p.line_segment([pos2(x0, q.center().y), pos2(x1, q.center().y)], Stroke::new(1.0, LINE));
                    if a.clicked() {
                        pick = Some(*i);
                    }
                    for t in m {
                        let c = pos2(px(*t), q.center().y);
                        let s = if (t - self.t).abs() < 40 && sel { 7.5 } else { 6.0 };
                        p.add(Shape::convex_polygon(
                            vec![c + vec2(0.0, -s), c + vec2(s, 0.0), c + vec2(0.0, s), c + vec2(-s, 0.0)],
                            if sel { SEA } else { egui::Color32::from_rgb(0x9b, 0xb8, 0xcc) },
                            Stroke::new(1.0, WHITE),
                        ));
                        spots.push((*i, *t, c));
                    }
                }
            });
        });
        if let Some(i) = pick {
            self.sel = Some(i);
        }
        let track = Rect::from_min_max(pos2(x0 - 10.0, ry - 10.0), pos2(x1 + 10.0, r.max.y));
        let a = ui.interact(track, id("track"), Sense::drag());
        if let Some(f) = a.interact_pointer_pos() {
            let time = |x: f32| (((x - x0) / (x1 - x0) * dur / 50.0).round() * 50.0).clamp(0.0, dur) as i32;
            if a.drag_started() {
                let o = came_down(ui, f);
                self.play = None;
                self.diamond = spots
                    .iter()
                    .filter(|s| s.2.distance(o) < 15.0 && body.contains(o))
                    .min_by(|a, b| a.2.distance(o).total_cmp(&b.2.distance(o)))
                    .map(|s| (s.0, s.1, s.1, o.x));
                if let Some((i, m, ..)) = self.diamond {
                    self.sel = Some(i);
                    self.t = m;
                }
            }
            // a keyframe only starts to move after a real pull, and then without a jump
            if let Some((i, m, from, x)) = self.diamond {
                let t = time(px(from) + f.x - x);
                if (m != from || (f.x - x).abs() > 5.0)
                    && let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == i)
                    && t != m
                    && !l.moments().contains(&t)
                {
                    l.move_moment(m, t);
                    self.diamond = Some((i, t, from, x));
                    self.t = t;
                }
            } else {
                self.t = time(f.x);
            }
        }
        if a.drag_stopped() {
            self.diamond = None;
            self.commit();
        }
        let hx = px(self.t);
        p.with_clip_rect(r).line_segment([pos2(hx, ry - 6.0), pos2(hx, r.max.y)], Stroke::new(1.8, CORAL));
        p.circle_filled(pos2(hx, ry - 5.0), 6.0, CORAL);
    }
}
