//! Drawing on the page: brush, rubber and bucket, outlines point by point, cutting out, and colours taken from the page.

use super::*;
use crate::{fill, lottie, page, svg};
use tiny_skia as sk;

/// A line that is being drawn.
pub(super) struct Brushing {
    layer: u32,
    /// the layer as it was before
    base: Pic,
    /// dots for each unit of the layer, and the clear edge around it in dots
    scale: f32,
    pad: f32,
    line: Line,
    /// so much of it has been drawn
    done: usize,
    /// where the calmed hand is, and where the finger is
    tip: Vec2,
    aim: Vec2,
}
impl Brushing {
    fn push(&mut self, u: Vec2) {
        let n = self.line.p.len();
        if (u - vec2(self.line.p[n - 2], self.line.p[n - 1])).length() * self.scale >= 2.0 {
            self.line.p.extend([tenth(u.x), tenth(u.y)]);
        }
    }
}
fn tenth(v: f32) -> f32 {
    (v * 10.0).round() / 10.0
}
fn half(l: &Layer) -> Vec2 {
    vec2(l.w, l.h) / 2.0
}
/// How much larger things of the layer are on the page.
fn grown(p: &Place) -> f32 {
    (p.sx * p.sy).abs().sqrt().max(1e-3)
}

/// What the finger holds of an outline.
#[derive(Clone, Copy, PartialEq, Debug)]
enum Hold {
    Node,
    /// the handle before the point, or the one behind it
    Before,
    Behind,
    /// a point that was just made: both handles come out of it
    New,
    /// the first point again, which closed the outline
    Close,
}
#[derive(Clone, Copy, Debug)]
pub(super) struct Point {
    what: Hold,
    n: usize,
    i: usize,
    /// from the finger to what it holds
    off: Vec2,
    from: Pos2,
    moved: bool,
}

/// What a helper thread has made of some layers.
#[derive(Default)]
pub(super) struct Work {
    /// these go
    gone: Vec<u32>,
    /// and these come, from the back to the front
    new: Vec<Layer>,
    /// the name of a folder of their own
    folder: Option<String>,
    /// one that stays where it is but looks different
    change: Option<Layer>,
}

impl Editor {
    // -------------------------------------------------------------------------------------------- brush and rubber

    /// The drawing that the next line goes into: the chosen one, or a new one on top.
    fn paper(&mut self, app: &App, rub: bool) -> Option<u32> {
        let ok = |l: &Layer| l.kind == "draw" && l.on && !l.lock;
        if !std::mem::take(&mut self.fresh) || rub {
            if let Some(i) = self.one().filter(|l| ok(l)).map(|l| l.id) {
                return Some(i);
            }
            // nothing is chosen: goes on with the drawing on top
            let top = self.doc.layers.last().filter(|l| ok(l) && self.sel.is_none() && l.keys.is_empty()).map(|l| l.id);
            let any = || self.doc.layers.iter().rev().find(|l| ok(l)).map(|l| l.id);
            if let Some(i) = top.or_else(|| any().filter(|_| rub)) {
                self.pick(Some(i));
                return Some(i);
            }
            if rub {
                return None;
            }
        }
        let n = self.doc.layers.iter().filter(|l| l.kind == "draw").count() + 1;
        let (w, h) = self.page();
        Some(self.add(Layer::new(0, "draw", &format!("{} {n}", plain(&app.kit, "a_drawing")), w / 2.0, h / 2.0, w, h)))
    }

    /// The box of a drawing becomes as large as the page, so that the brush reaches everywhere. [Editor::tidy] makes it small again.
    fn widen(&mut self, i: u32) {
        if self.wide.is_some_and(|w| w.0 != i) {
            self.tidy();
        }
        let (w, h) = self.page();
        let here = self.t;
        let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == i) else { return };
        if self.wide.is_none() {
            self.wide = Some((i, centred(l)));
        }
        let p = l.place(here);
        if p.sx == 0.0 || p.sy == 0.0 {
            return;
        }
        let mut r = Rect::from_min_size(Pos2::ZERO, vec2(l.w, l.h));
        for q in [pos2(0.0, 0.0), pos2(w, 0.0), pos2(w, h), pos2(0.0, h)] {
            let u = into(l, &p, q) + half(l);
            r.extend_with(u.to_pos2());
        }
        if (r.width() > l.w + 1.0 || r.height() > l.h + 1.0) && r.width().max(r.height()) < 30_000.0 {
            l.rebox((r.min.x - 0.01).floor(), (r.min.y - 0.01).floor(), (r.max.x + 0.01).ceil(), (r.max.y + 0.01).ceil());
        }
    }

    /// What was made as large as the page gets a box around what is in it, and turns around its own middle. That is no step of its own.
    pub(super) fn tidy(&mut self) {
        let Some((i, mid)) = self.wide.take() else { return };
        self.commit();
        let here = self.t;
        let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == i) else { return };
        if l.kind == "draw" {
            let mut r = Rect::NOTHING;
            for s in l.strokes.iter().chain(l.cels.iter().flat_map(|c| &c.strokes)).filter(|s| !s.e) {
                let mut b = Rect::NOTHING;
                s.p.as_chunks::<2>().0.iter().for_each(|q| b.extend_with(pos2(q[0], q[1])));
                if b.is_finite() {
                    r = r.union(b.expand(raster::reach(s) + 1.0));
                }
            }
            if r.is_finite() && r.is_positive() {
                l.rebox(r.min.x.floor(), r.min.y.floor(), r.max.x.ceil(), r.max.y.ceil());
            }
        }
        if mid {
            in_the_middle(l, here);
        }
        self.base = None;
        self.quiet();
    }
    /// What has changed now belongs to the last step.
    fn quiet(&mut self) {
        let now = self.doc.text();
        if now != self.saved {
            self.saved = now;
            self.dirty = true;
        }
    }

    pub(super) fn begin(&mut self, app: &App, q: Pos2, px: f32) {
        let rub = self.tool == Tool::Rub;
        let Some(i) = self.paper(app, rub) else { return };
        self.widen(i);
        let here = self.t;
        let old = self.base.take().filter(|b| b.0 == i).map(|b| (b.1, b.2));
        let Some(l) = self.doc.layers.iter().find(|l| l.id == i) else { return };
        let p = l.place(here);
        if p.sx == 0.0 || p.sy == 0.0 {
            return;
        }
        let u = into(l, &p, q) + half(l);
        let Some((base, scale, pad)) = self.stage.begin(&app.gpu, l, px, here, old) else { return };
        let (w, kind) = if rub { (self.rub, self.rubs) } else { (self.width, self.kind) };
        let w = w / grown(&p);
        let w = if kind == "pixel" { w.round().max(1.0) } else { tenth(w).max(0.1) };
        let line = Line { c: if rub { Ink(0, 0, 0, 255) } else { self.ink }, w, e: rub, b: kind.into(), p: vec![tenth(u.x), tenth(u.y)], ..Default::default() };
        self.brush = Some(Brushing { layer: i, base, scale, pad: pad as f32, line, done: 0, tip: u, aim: u });
        self.drawn(&app.gpu);
    }
    /// The finger went on to this point of the page.
    pub(super) fn more(&mut self, q: Pos2) {
        let Some(b) = &mut self.brush else { return };
        let Some(l) = self.doc.layers.iter().find(|l| l.id == b.layer) else { return };
        b.aim = into(l, &l.place(self.t), q) + half(l);
        b.tip += (b.aim - b.tip) * (1.0 - 0.93 * self.steady);
        b.push(b.tip);
    }
    /// Draws only the corner of the layer where the line grew.
    pub(super) fn drawn(&mut self, gpu: &Gpu) {
        let Some(b) = &mut self.brush else { return };
        if b.done == b.line.p.len() {
            return;
        }
        let from = raster::grows(&b.line, b.done);
        b.done = b.line.p.len();
        let mut r = Rect::NOTHING;
        b.line.p[from..].as_chunks::<2>().0.iter().for_each(|q| r.extend_with(pos2(q[0], q[1])));
        let far = raster::reach(&b.line) * b.scale + 3.0;
        let cut = |v: f32, most: u32| v.clamp(0.0, most as f32) as u32;
        let (x0, y0) = (cut((r.min.x * b.scale + b.pad - far).floor(), b.base.w), cut((r.min.y * b.scale + b.pad - far).floor(), b.base.h));
        let (x1, y1) = (cut((r.max.x * b.scale + b.pad + far).ceil(), b.base.w), cut((r.max.y * b.scale + b.pad + far).ceil(), b.base.h));
        if x1 <= x0 || y1 <= y0 {
            return;
        }
        let (w, h) = (x1 - x0, y1 - y0);
        let mut px = Vec::with_capacity((w * h * 4) as usize);
        for y in y0..y1 {
            let a = ((y * b.base.w + x0) * 4) as usize;
            px.extend_from_slice(&b.base.px[a..a + (w * 4) as usize]);
        }
        if let Some(mut m) = sk::PixmapMut::from_bytes(&mut px, w, h) {
            raster::draw_stroke(&mut m, &b.line, sk::Transform::from_row(b.scale, 0.0, 0.0, b.scale, b.pad - x0 as f32, b.pad - y0 as f32));
        }
        self.stage.patch(gpu, b.layer, &Pic { w, h, px }, x0, y0);
    }
    /// The line is done. Without `gpu` it ends where it is.
    pub(super) fn end(&mut self, gpu: Option<&Gpu>) {
        if let (Some(b), Some(g)) = (&mut self.brush, gpu) {
            // a calmed line goes on to where the finger was lifted
            for _ in 0..60 {
                if (b.aim - b.tip).length() * b.scale < 2.0 {
                    break;
                }
                b.tip += (b.aim - b.tip) * 0.25;
                b.push(b.tip);
            }
            self.drawn(g);
        }
        let Some(mut b) = self.brush.take() else { return };
        let here = self.t;
        let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == b.layer) else { return };
        if let Some(mut m) = sk::PixmapMut::from_bytes(&mut b.base.px, b.base.w, b.base.h) {
            raster::draw_stroke(&mut m, &b.line, sk::Transform::from_row(b.scale, 0.0, 0.0, b.scale, b.pad, b.pad));
        }
        l.sheet(here).push(b.line);
        if l.shadow.is_some() || l.blur > 0.0 || l.t0 > 0.0 || l.t1 < 1.0 {
            // it has to be drawn as a whole
            self.stage.brush = None;
        } else {
            let mark = self.stage.settle(l, here);
            self.base = Some((b.layer, mark, b.base));
        }
    }

    // -------------------------------------------------------------------------------------------- bucket and dropper

    /// The page as a picture, and how many dots it has for each unit. `only`: just this layer, without anything behind it.
    fn photo(&mut self, app: &App, k: f32, only: Option<u32>) -> Option<(Pic, f32)> {
        let (w, h) = self.page();
        let k = k.min((3e6 / (w * h)).sqrt());
        let tex = app.gpu.canvas((w * k).ceil() as u32, (h * k).ceil() as u32);
        let one = only.map(|i| {
            let mut d = self.doc.clone();
            d.bg.clear();
            d.layers.iter_mut().for_each(|l| l.on &= l.id == i);
            d
        });
        let mut enc = app.gpu.device.create_command_encoder(&Default::default());
        self.stage.draw(
            &app.gpu,
            &mut enc,
            &Target::canvas(&tex),
            one.as_ref().unwrap_or(&self.doc),
            self.t as i64,
            self.t,
            Eye { scale: k, x: 0.0, y: 0.0 },
            &live::facts(),
        );
        app.gpu.submit([enc.finish()]);
        app.gpu.read(&tex).ok().map(|p| (p, k))
    }

    /// The bucket: colours what hangs together around a point of the page.
    pub(super) fn pour(&mut self, app: &App, q: Pos2) {
        let (w, h) = self.page();
        if !(0.0..w).contains(&q.x) || !(0.0..h).contains(&q.y) {
            return;
        }
        let mine = self.one().filter(|l| l.kind == "draw" && l.on && !l.lock).map(|l| l.id);
        let Some((pic, k)) = self.photo(app, 1.5, mine.filter(|_| !self.every)) else { return };
        let mut m = fill::area(&pic, (q.x * k) as u32, (q.y * k) as u32, self.alike * 0.7);
        // it lies under the lines of its own drawing, but on top of everything else
        fill::wider(&mut m, pic.w as usize, if mine.is_some() && k > 0.8 { 2 } else { 1 });
        let rings = fill::rings(&m, pic.w as usize, 0.7);
        if rings.is_empty() {
            return;
        }
        let Some(i) = self.paper(app, false) else { return };
        self.widen(i);
        let here = self.t;
        let mut s = Line { c: self.ink, b: "area".into(), ..Default::default() };
        let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == i) else { return };
        let p = l.place(here);
        if p.sx == 0.0 || p.sy == 0.0 {
            return;
        }
        for r in &rings {
            if !s.p.is_empty() {
                s.rings.push((s.p.len() / 2) as u32);
            }
            for a in r {
                let u = into(l, &p, pos2(a[0] / k, a[1] / k)) + half(l);
                s.p.extend([tenth(u.x), tenth(u.y)]);
            }
        }
        let all = l.sheet(here);
        let n = all.iter().rposition(|s| s.e || s.b == "area").map_or(0, |n| n + 1);
        all.insert(n, s);
        self.base = None;
    }

    /// The colour under the finger.
    pub(super) fn take(&mut self, app: &App, q: Pos2, f: Pos2, first: bool) {
        if first || self.shot.is_none() {
            self.shot = self.photo(app, self.scale * app.density, None);
        }
        let Some((p, k)) = &self.shot else { return };
        let at = |v: f32, most: u32| (v * k).clamp(0.0, most as f32 - 1.0) as usize;
        let i = (at(q.y, p.h) * p.w as usize + at(q.x, p.w)) * 4;
        let c = &p.px[i..i + 4];
        let full = |v: u8| if c[3] == 0 { 0 } else { (v as u32 * 255 / c[3] as u32).min(255) as u8 };
        self.seen = Some((Ink(full(c[0]), full(c[1]), full(c[2]), if c[3] == 0 { 0 } else { 255 }), f));
    }
    pub(super) fn taken(&mut self) {
        self.shot = None;
        let (Some(slot), Some((c, _))) = (self.drop.take(), self.seen.take()) else { return };
        if c.3 > 0 {
            let a = self.colour_of(slot).3;
            self.give(slot, Ink(c.0, c.1, c.2, if a == 0 { 255 } else { a }));
        }
    }

    // -------------------------------------------------------------------------------------------- outlines point by point

    pub(super) fn start_pen(&mut self) {
        self.leave_pen();
        self.pick(None);
        (self.tool, self.adding) = (Tool::Pen, true);
    }
    /// The points of the chosen shape can be moved now.
    pub(super) fn edit_points(&mut self) {
        self.leave_pen();
        let here = self.t;
        let Some(l) = self.layer().filter(|l| l.kind == "shape") else { return };
        for p in ["w", "h"] {
            let v = l.val(p, here);
            if l.keys.remove(p).is_some() {
                l.set_base(p, v);
            }
        }
        let ways = pen::read(l);
        if !ways.is_empty() {
            (self.ways, self.tool, self.adding, self.node) = (ways, Tool::Pen, false, None);
        }
    }
    /// The pen and the brush are put away.
    pub(super) fn leave_pen(&mut self) {
        if self.tool == Tool::Pen {
            // a single point is nothing
            if let Some(i) = self.sel.filter(|_| self.ways.iter().all(|w| w.nodes.len() < 2)) {
                self.doc.layers.retain(|l| l.id != i || l.shape != "path");
                if self.one().is_none() {
                    self.sel = None;
                }
            }
            self.ways.clear();
            (self.node, self.adding) = (None, false);
        }
        self.tidy();
    }
    /// The layer gets the outline as it is now.
    pub(super) fn bend(&mut self) {
        let Some(s) = self.sel else { return };
        let Some(l) = self.doc.layers.iter_mut().find(|l| l.id == s) else { return };
        if self.wide.is_none() {
            self.wide = Some((s, centred(l)));
        }
        match l.shape.as_str() {
            "ring" => (l.line, l.fill) = (l.fill, Ink::CLEAR),
            "line" => (l.line, l.lw, l.fill) = (l.fill, l.h, Ink::CLEAR),
            _ => {}
        }
        let off = pen::write(l, &self.ways);
        self.ways.iter_mut().flat_map(|w| &mut w.nodes).for_each(|n| n.p -= off);
        self.play = None;
    }

    pub(super) fn pen_down(&mut self, app: &App, q: Pos2, near: f32) -> Grab {
        let hold = |what, n, i, off| Grab::Point(Point { what, n, i, off, from: q, moved: false });
        let here = self.t;
        let Some(l) = self.one() else {
            if !self.adding {
                return Grab::Rest;
            }
            // the first point makes the layer
            let (w, h) = self.page();
            let n = self.doc.layers.iter().filter(|l| l.shape == "path").count() + 1;
            let mut l = Layer::new(0, "shape", &format!("{} {n}", plain(&app.kit, "pen")), w / 2.0, h / 2.0, w, h);
            (l.shape, l.line, l.lw) = ("path".into(), self.ink, (w.min(h) * 0.012).round().max(4.0));
            let i = self.add(l);
            self.wide = Some((i, true));
            self.ways = vec![Way { nodes: vec![pen::Node { p: q, ..Default::default() }], closed: false }];
            self.node = Some((0, 0));
            self.bend();
            return hold(Hold::New, 0, 0, Vec2::ZERO);
        };
        let p = l.place(here);
        if p.sx == 0.0 || p.sy == 0.0 {
            return Grab::Rest;
        }
        let u = (into(l, &p, q) + half(l)).to_pos2();
        let near = near / grown(&p);
        // the handles of the chosen point come first
        if let Some((n, i)) = self.node
            && let Some(m) = self.ways.get(n).and_then(|w| w.nodes.get(i))
        {
            for (what, v) in [(Hold::Behind, m.b), (Hold::Before, m.a)] {
                if v != Vec2::ZERO && (m.p + v).distance(u) < near.min(v.length() * 0.8) {
                    return hold(what, n, i, m.p + v - u);
                }
            }
        }
        let all = self.ways.iter().enumerate().flat_map(|(n, w)| w.nodes.iter().enumerate().map(move |(i, m)| (n, i, m.p.distance(u))));
        if let Some((n, i, _)) = all.filter(|a| a.2 < near).min_by(|a, b| a.2.total_cmp(&b.2)) {
            let w = &mut self.ways[n];
            self.node = Some((n, i));
            if self.adding && i == 0 && !w.closed && w.nodes.len() > 2 {
                w.closed = true;
                self.adding = false;
                let ink = self.ink;
                if let Some(l) = self.layer().filter(|l| l.fill.3 == 0) {
                    l.fill = ink;
                }
                self.bend();
                return hold(Hold::Close, n, 0, Vec2::ZERO);
            }
            let off = w.nodes[i].p - u;
            return hold(Hold::Node, n, i, off);
        }
        if self.adding {
            if self.ways.last().is_none_or(|w| w.closed) {
                self.ways.push(Way::default());
            }
            let n = self.ways.len() - 1;
            self.ways[n].nodes.push(pen::Node { p: u, ..Default::default() });
            let i = self.ways[n].nodes.len() - 1;
            self.node = Some((n, i));
            self.bend();
            return hold(Hold::New, n, i, Vec2::ZERO);
        }
        if let Some((n, i, t, _)) = pen::near(&self.ways, u).filter(|b| b.3 < near) {
            pen::split(&mut self.ways[n], i, t);
            self.node = Some((n, i + 1));
            let off = self.ways[n].nodes[i + 1].p - u;
            self.bend();
            return hold(Hold::Node, n, i + 1, off);
        }
        self.node = None;
        Grab::Rest
    }

    pub(super) fn pen_move(&mut self, g: &mut Point, q: Pos2, step: f32) {
        if !g.moved && q.distance(g.from) < step {
            return;
        }
        g.moved = true;
        let Some(l) = self.one() else { return };
        let u = (into(l, &l.place(self.t), q) + half(l)).to_pos2();
        let Some(m) = self.ways.get_mut(g.n).and_then(|w| w.nodes.get_mut(g.i)) else { return };
        let level = m.a != Vec2::ZERO && m.b != Vec2::ZERO && m.a.normalized().dot(m.b.normalized()) < -0.985;
        match g.what {
            Hold::Node => m.p = u + g.off,
            Hold::New => (m.a, m.b) = (m.p - u, u - m.p),
            Hold::Behind => {
                m.b = u + g.off - m.p;
                if level {
                    m.a = m.b.normalized() * -m.a.length();
                }
            }
            Hold::Before => {
                m.a = u + g.off - m.p;
                if level {
                    m.b = m.a.normalized() * -m.b.length();
                }
            }
            Hold::Close => return,
        }
        self.bend();
    }

    /// Deletes the chosen point.
    pub(super) fn drop_point(&mut self) {
        let Some((n, i)) = self.node.take() else { return };
        let Some(w) = self.ways.get_mut(n).filter(|w| i < w.nodes.len()) else { return };
        w.nodes.remove(i);
        if w.nodes.len() < 2 {
            self.ways.remove(n);
        } else if w.nodes.len() < 3 {
            w.closed = false;
        }
        if self.ways.is_empty() {
            self.leave_pen();
            self.tool = Tool::Move;
        } else {
            self.bend();
        }
        self.commit();
    }

    /// The outline as a thin line with its points, over the page.
    pub(super) fn points(&self, p: &egui::Painter, v: &View) {
        let Some(l) = self.one() else { return };
        let place = l.place(self.t);
        let see = |q: Pos2| v.see(out_of(&place, l.w, l.h, q.to_vec2() - half(l)));
        for (n, w) in self.ways.iter().enumerate() {
            let line: Vec<Pos2> = pen::line(w).into_iter().map(see).collect();
            p.add(Shape::line(line.clone(), Stroke::new(3.2, WHITE)));
            p.add(Shape::line(line, Stroke::new(1.4, SEA)));
            for (i, m) in w.nodes.iter().enumerate() {
                let at = see(m.p);
                let on = self.node == Some((n, i));
                if on {
                    for h in [m.a, m.b].into_iter().filter(|h| *h != Vec2::ZERO) {
                        let to = see(m.p + h);
                        p.line_segment([at, to], Stroke::new(1.2, CORAL));
                        p.circle_filled(to, 6.5, WHITE);
                        p.circle_filled(to, 5.0, CORAL);
                    }
                }
                let first = self.adding && i == 0 && !w.closed && w.nodes.len() > 2;
                p.circle_filled(at, if first { 10.0 } else { 7.5 }, WHITE);
                p.circle_stroke(at, if first { 10.0 } else { 7.5 }, Stroke::new(1.8, if on || first { CORAL } else { SEA }));
                p.circle_filled(at, 3.6, if on || first { CORAL } else { SEA });
            }
        }
    }

    // -------------------------------------------------------------------------------------------- cutting out, taking apart, joining

    fn helper(&mut self, f: impl FnOnce() -> Result<Work, &'static str> + Send + 'static) {
        let (tx, rx) = mpsc::channel();
        self.commit();
        (self.work, self.play) = (Some(rx), None);
        std::thread::spawn(move || {
            let _ = tx.send(f());
        });
    }
    /// Something goes on beside the page.
    pub fn busy(&self) -> bool {
        self.work.is_some()
    }
    pub(super) fn finished(&mut self, app: &mut App) {
        let Some(r) = &self.work else { return };
        let got = match r.try_recv() {
            Err(mpsc::TryRecvError::Empty) => return,
            Err(_) => Err("cannot_do"),
            Ok(w) => w,
        };
        self.work = None;
        match got {
            Ok(w) => self.put_in(w),
            Err(e) => app.tell(e),
        }
    }
    fn put_in(&mut self, w: Work) {
        self.commit();
        let old = w.change.as_ref().map(|l| l.id).into_iter().chain(w.gone.iter().copied()).collect::<Vec<u32>>();
        let at = self.doc.layers.iter().rposition(|l| old.contains(&l.id)).map_or(self.doc.layers.len(), |n| n + 1);
        let mut band = self.doc.layers.get(at.wrapping_sub(1)).map_or(0, |l| l.band);
        if let Some(name) = w.folder.filter(|_| band == 0) {
            band = self.doc.new_band(&name);
        }
        let (n, first) = (w.new.len(), self.doc.next_id());
        for (i, mut l) in w.new.into_iter().enumerate() {
            (l.id, l.band) = (first + i as u32, band);
            self.doc.layers.insert(at + i, l);
        }
        if let Some(l) = w.change
            && let Some(o) = self.doc.layers.iter_mut().find(|o| o.id == l.id)
        {
            *o = l;
        }
        self.doc.layers.retain(|l| !w.gone.contains(&l.id));
        self.tool = Tool::Move;
        self.pick((n > 0).then(|| first + n as u32 - 1));
        self.list = n > 1;
        self.commit();
    }

    /// The part of a picture or drawing inside the line of the scissors becomes a layer of its own.
    pub(super) fn cut_out(&mut self, app: &mut App) {
        let way = std::mem::take(&mut self.lasso);
        if way.len() < 3 {
            return;
        }
        let here = self.t;
        let Some(l) = self.one().cloned() else { return };
        let p = l.place(here);
        if p.sx == 0.0 || p.sy == 0.0 {
            return;
        }
        let way: Vec<Vec2> = way.into_iter().map(|q| into(&l, &p, q) + half(&l)).collect();
        match l.kind.as_str() {
            "image" if l.frames.len() < 2 => {
                let dir = self.dir.clone();
                self.helper(move || cut_picture(&dir, &l, &way, grown(&p) * 1.5, here));
            }
            "draw" => {
                let ring: Vec<f32> = way.iter().flat_map(|q| [q.x, q.y]).collect();
                let mut new = l.clone();
                let Some(old) = self.layer() else { return };
                let sheets = std::iter::once(&mut old.strokes).chain(old.cels.iter_mut().map(|c| &mut c.strokes));
                let news = std::iter::once(&mut new.strokes).chain(new.cels.iter_mut().map(|c| &mut c.strokes));
                let mut any = false;
                for (a, b) in sheets.zip(news) {
                    let is_in = |s: &Line| {
                        let q = s.p.as_chunks::<2>().0;
                        q.iter().filter(|q| inside(&ring, &[], vec2(q[0], q[1]))).count() * 2 >= q.len()
                    };
                    any |= a.iter().any(|s| !s.e && is_in(s));
                    // what was rubbed out stays rubbed out in both
                    a.retain(|s| s.e || !is_in(s));
                    b.retain(|s| s.e || is_in(s));
                }
                if !any {
                    app.tell("nothing_in");
                    return;
                }
                self.wide = Some((l.id, centred(&l)));
                self.tidy();
                new.name = format!("{} 2", l.name);
                self.put_in(Work { new: vec![new], change: self.one().cloned(), ..Default::default() });
                self.wide = self.sel.map(|i| (i, true));
                self.tidy();
            }
            _ => app.tell("cut_other"),
        }
    }

    /// A drawing from a file becomes one layer for each of its parts.
    pub(super) fn take_apart(&mut self, app: &App) {
        let Some(l) = self.one().cloned() else { return };
        let (dir, word, here) = (self.dir.clone(), plain(&app.kit, "layer"), self.t);
        self.helper(move || apart(&dir, &l, &word, here));
    }

    /// Some layers become one picture, the way they look now.
    pub(super) fn merge(&mut self, app: &App, ids: &[u32], name: &str) {
        let mut d = Doc { bg: vec![Ink::CLEAR], layers: self.doc.layers.iter().filter(|l| ids.contains(&l.id)).cloned().collect(), ..self.doc.clone() };
        let Some(low) = d.layers.first_mut() else { return };
        // how the lowest one mixes with what lies behind stays the same for all of them
        let (mask, blend) = (std::mem::take(&mut low.mask), std::mem::take(&mut low.blend));
        let mut r = Rect::NOTHING;
        for l in d.layers.iter().filter(|l| l.on) {
            let p = l.place(self.t);
            let e = raster::edge(l) * grown(&p) + 4.0;
            corners(l, self.t).into_iter().for_each(|q| r = r.union(Rect::from_center_size(q, Vec2::splat(e * 2.0))));
        }
        let (w, h) = self.page();
        // what lies far beside the page is not worth a huge picture
        let r = r.intersect(Rect::from_min_max(pos2(-w, -h), pos2(w * 2.0, h * 2.0)));
        if !r.is_positive() {
            return;
        }
        d.layers.iter_mut().for_each(|l| l.shift(-r.min.x, -r.min.y));
        (d.w, d.h) = (r.width(), r.height());
        let k = (4096.0 / d.w.max(d.h)).min((7e6 / (d.w * d.h)).sqrt()).min(1.5);
        let (dir, gpu, t, gone, name) = (self.dir.clone(), app.gpu.clone(), self.t, ids.to_vec(), name.to_string());
        self.helper(move || {
            let p = page::picture(&gpu, &dir, &d, (d.w * k).ceil() as u32, (d.h * k).ceil() as u32, t as i64, &live::facts()).map_err(|_| "cannot_do")?;
            let (p, x, y) = p.cropped().ok_or("nothing_in")?;
            let (w, h) = (p.w as f32 / k, p.h as f32 / k);
            let src = keep(&dir, &p)?;
            let l = Layer { src, mask, blend, ..Layer::new(0, "image", &name, r.min.x + x as f32 / k + w / 2.0, r.min.y + y as f32 / k + h / 2.0, w, h) };
            Ok(Work { gone, new: vec![l], ..Default::default() })
        });
    }
    /// The layer and the one below it become one.
    pub(super) fn merge_down(&mut self, app: &App, i: u32) {
        let Some(n) = self.doc.layers.iter().position(|l| l.id == i) else { return };
        let Some(m) = self.doc.layers[..n].iter().rposition(|l| l.band == self.doc.layers[n].band && l.on) else { return };
        let here = self.t;
        let (a, b) = (&self.doc.layers[n], &self.doc.layers[m]);
        let (pa, pb) = (a.place(here), b.place(here));
        let plain = |l: &Layer| l.kind == "draw" && l.cels.is_empty() && l.keys.is_empty() && l.shadow.is_none() && l.blur == 0.0 && l.o == 1.0 && !l.mask;
        // two drawings stay lines that can be drawn on
        if plain(a) && plain(b) && a.blend.is_empty() && a.strokes.iter().all(|s| !s.e) && pb.sx != 0.0 && pb.sy != 0.0 {
            let more: Vec<Line> = a
                .strokes
                .iter()
                .map(|s| {
                    let mut s = s.clone();
                    s.w = tenth(s.w * grown(&pa) / grown(&pb));
                    for q in s.p.as_chunks_mut::<2>().0 {
                        let u = into(b, &pb, out_of(&pa, a.w, a.h, vec2(q[0], q[1]) - half(a))) + half(b);
                        *q = [tenth(u.x), tenth(u.y)];
                    }
                    s
                })
                .collect();
            let to = b.id;
            self.doc.layers[m].strokes.extend(more);
            self.doc.layers.remove(n);
            self.wide = Some((to, centred(&self.doc.layers[m])));
            self.pick(Some(to));
            self.commit();
            self.tidy();
            return;
        }
        let (ids, name) = ([b.id, a.id], b.name.clone());
        self.merge(app, &ids, &name);
    }
}

fn centred(l: &Layer) -> bool {
    (l.ax - 0.5).abs() < 0.01 && (l.ay - 0.5).abs() < 0.01
}
/// It turns and grows around its own middle, unless that would change a movement.
pub(super) fn in_the_middle(l: &mut Layer, t: i32) {
    if !["r", "sx", "sy"].iter().any(|p| l.keys.contains_key(*p)) {
        l.recentre(0.5, 0.5, t);
    }
}
/// Writes a picture into the design; gives its name there.
fn keep(dir: &Path, p: &Pic) -> Result<String, &'static str> {
    let assets = dir.join("assets");
    std::fs::create_dir_all(&assets).map_err(|_| "no_room")?;
    let name = format!("{}.png", bring::free(&assets, "p"));
    std::fs::write(assets.join(&name), p.png().map_err(|_| "cannot_do")?).map_err(|_| "no_room")?;
    Ok(name)
}

/// `way` in units of the layer, `fine` = how many dots each of them needs at most.
fn cut_picture(dir: &Path, l: &Layer, way: &[Vec2], fine: f32, t: i32) -> Result<Work, &'static str> {
    let file = std::fs::read(dir.join("assets").join(&l.src)).map_err(|_| "cannot_do")?;
    let p = Pic::from_file(&file).map_err(|_| "cannot_do")?;
    let c = l.cut(p.w as f32, p.h as f32);
    let k = (c[2] - c[0]) * p.w as f32 / (l.w * fine).max(1.0);
    let mut rest = if k > 1.35 {
        let (w, h) = ((p.w as f32 / k).round().max(1.0) as u32, (p.h as f32 / k).round().max(1.0) as u32);
        p.sized(w, h)
    } else {
        p
    };
    let (w, h) = (rest.w as f32, rest.h as f32);
    let mut b = sk::PathBuilder::new();
    for (i, q) in way.iter().enumerate() {
        let (x, y) = ((c[0] + q.x / l.w * (c[2] - c[0])) * w, (c[1] + q.y / l.h * (c[3] - c[1])) * h);
        if i == 0 { b.move_to(x, y) } else { b.line_to(x, y) }
    }
    b.close();
    let line = b.finish().ok_or("nothing_in")?;
    let mut m = sk::Mask::new(rest.w, rest.h).ok_or("cannot_do")?;
    m.fill_path(&line, sk::FillRule::Winding, true, sk::Transform::identity());
    if l.crop.is_some() {
        // only what can be seen
        let r = sk::Rect::from_ltrb(c[0] * w, c[1] * h, c[2] * w, c[3] * h).ok_or("cannot_do")?;
        m.intersect_path(&sk::PathBuilder::from_rect(r), sk::FillRule::Winding, false, sk::Transform::identity());
    }
    let mut part = Pic::new(rest.w, rest.h);
    for ((a, b), m) in part.px.as_chunks_mut::<4>().0.iter_mut().zip(rest.px.as_chunks_mut::<4>().0).zip(m.data()).filter(|a| *a.1 > 0) {
        for (a, b) in a.iter_mut().zip(b) {
            *a = ((*b as u32 * *m as u32 + 127) / 255) as u8;
            *b -= *a;
        }
    }
    let (part, x, y) = part.cropped().ok_or("nothing_in")?;
    let at = |v: f32, all: f32, a: f32, b: f32| (v / all - a) / (b - a);
    let r = [at(x as f32, w, c[0], c[2]), at(y as f32, h, c[1], c[3]), at((x + part.w) as f32, w, c[0], c[2]), at((y + part.h) as f32, h, c[1], c[3])];
    let new =
        Layer { src: keep(dir, &part)?, blend: l.blend.clone(), mask: l.mask, shadow: l.shadow, ..Layer::new(0, "image", &format!("{} 2", l.name), 0.0, 0.0, 1.0, 1.0) };
    let mut new = l.piece(new, r);
    in_the_middle(&mut new, t);
    Ok(Work { new: vec![new], change: Some(Layer { src: keep(dir, &rest)?, ..l.clone() }), ..Default::default() })
}

fn apart(dir: &Path, l: &Layer, word: &str, t: i32) -> Result<Work, &'static str> {
    let path = dir.join("assets").join(&l.src);
    let mut new: Vec<Layer> = match l.kind.as_str() {
        "svg" => {
            let f = svg::open(&path).map_err(|_| "cannot_do")?;
            let o = svg::place(&f, &l.d).ok_or("cannot_do")?;
            let c = l.cut(o[2] - o[0], o[3] - o[1]);
            let at = |v: f32, i: usize| ((v - o[i]) / (o[i + 2] - o[i]) - c[i]) / (c[i + 2] - c[i]);
            let all = svg::apart(&f, &l.d, &l.src, word).map_err(|e| if e == "too_many_parts" { "too_many_parts" } else { "cannot_do" })?;
            all.into_iter()
                .map(|(mut n, b)| {
                    if l.fill.3 > 0 {
                        // it has one colour, and so do its parts
                        if n.kind == "svg" || n.fill.3 > 0 {
                            n.fill = l.fill;
                        }
                        n.fill2 = Ink::CLEAR;
                        if n.line.3 > 0 {
                            n.line = l.fill;
                        }
                    }
                    l.piece(n, [at(b[0], 0), at(b[1], 1), at(b[2], 0), at(b[3], 1)])
                })
                .collect()
        }
        "lottie" => {
            let f = lottie::open(&path).map_err(|_| "cannot_do")?;
            let (only, _) = page::lottie_piece(&l.d);
            if only.is_some() {
                return Err("one_piece");
            }
            let c = l.cut(f.w, f.h);
            let at = |v: f32, i: usize| (v - c[i]) / (c[i + 2] - c[i]);
            let parts = f.parts();
            if parts.len() > svg::MOST {
                return Err("too_many_parts");
            }
            parts
                .into_iter()
                .filter_map(|(i, name)| {
                    let b = f.reach(i)?;
                    let name = if name.trim().is_empty() { format!("{word} {}", i + 1) } else { name.chars().take(40).collect() };
                    let n = Layer {
                        src: l.src.clone(),
                        d: format!("{i} {} {} {} {}", b[0], b[1], b[2], b[3]),
                        len: l.len,
                        speed: l.speed,
                        from: l.from,
                        fill: l.fill,
                        ..Layer::new(0, "lottie", &name, 0.0, 0.0, 1.0, 1.0)
                    };
                    Some(l.piece(n, [at(b[0], 0), at(b[1], 1), at(b[2], 0), at(b[3], 1)]))
                })
                .collect()
        }
        _ => return Err("one_piece"),
    };
    if new.is_empty() || (new.len() < 2 && new[0].kind == l.kind) {
        return Err("one_piece");
    }
    // what it mixes with stays the business of the lowest one
    (new[0].mask, new[0].blend) = (l.mask, l.blend.clone());
    new.iter_mut().for_each(|n| in_the_middle(n, t));
    Ok(Work { gone: vec![l.id], folder: (new.len() > 1).then(|| l.name.clone()), new, ..Default::default() })
}
