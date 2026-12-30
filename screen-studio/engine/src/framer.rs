//! Moves a picture or clip into place on the whole screen: one finger pulls, two bring it closer.

use crate::{
    app::App,
    bring,
    doc::Doc,
    kit::*,
    live,
    sheets::hints,
    state::{self, Place},
    store,
};
use egui::{Color32, Pos2, Rect, Sense, Ui, Vec2, pos2, vec2};
use std::collections::{BTreeMap, BTreeSet};

pub const CLOSEST: f32 = 6.0;

pub struct Framer {
    pub id: String,
    doc: Doc,
    was: Option<[f32; 3]>,
    /// it has just been brought in: where is it wanted?
    fresh: bool,
    /// of the picture itself
    size: (f32, f32),
    /// the fingers on the picture a moment ago, and those that came down on something else
    last: BTreeMap<i32, Pos2>,
    off: BTreeSet<i32>,
    guides: bool,
    high: f32,
}

/// The point between the fingers and how far they are from it.
fn middle(all: &BTreeMap<i32, Pos2>) -> (Pos2, f32) {
    let n = all.len().max(1) as f32;
    let c = (all.values().fold(Vec2::ZERO, |a, p| a + p.to_vec2()) / n).to_pos2();
    (c, all.values().map(|p| p.distance(c)).sum::<f32>() / n)
}

/// What lay under `a` lies under `b` afterwards, `by` times as large. The picture always covers the whole view.
pub fn shift(crop: [f32; 3], size: (f32, f32), view: Vec2, a: Vec2, b: Vec2, by: f32) -> [f32; 3] {
    let [x, y, z] = crop;
    let whole = (view.x / size.0).max(view.y / size.1);
    let edge = |m: f32, long: f32, part: f32| (m - part / 2.0).clamp(0.0, (long - part).max(0.0));
    let k = whole * z;
    let left = edge(x * size.0, size.0, view.x / k);
    let top = edge(y * size.1, size.1, view.y / k);
    let under = (left + a.x / k, top + a.y / k);
    let z = (z * by).clamp(1.0, CLOSEST);
    let k = whole * z;
    let (w, h) = (view.x / k, view.y / k);
    let left = (under.0 - b.x / k).clamp(0.0, (size.0 - w).max(0.0));
    let top = (under.1 - b.y / k).clamp(0.0, (size.1 - h).max(0.0));
    [(left + w / 2.0) / size.0, (top + h / 2.0) / size.1, z]
}

impl Framer {
    pub fn open(app: &mut App, id: &str, fresh: bool) -> Option<Framer> {
        let mut doc = store::load(app.files(), id).ok()?;
        let l = doc.layers.first_mut().filter(|l| matches!(l.kind.as_str(), "image" | "clip"))?;
        let size = bring::size_of(&app.dir(id), l).unwrap_or((l.w, l.h));
        let was = l.crop;
        l.crop.get_or_insert([0.5, 0.5, 1.0]);
        Some(Framer { id: id.into(), doc, was, fresh, size, last: BTreeMap::new(), off: BTreeSet::new(), guides: true, high: 150.0 })
    }
    fn crop(&self) -> [f32; 3] {
        self.doc.layers[0].crop.unwrap_or([0.5, 0.5, 1.0])
    }
    fn save(&mut self, app: &mut App) {
        if self.doc.layers[0].crop != self.was {
            self.was = self.doc.layers[0].crop;
            if store::save(app.files(), &self.id, &self.doc).is_err() {
                return app.tell("no_room");
            }
            state::touch();
        }
    }

    fn fingers(&mut self, app: &App, all: Rect, free: Rect) {
        self.off.retain(|i| app.fingers.contains_key(i));
        let mut now = BTreeMap::new();
        for (i, p) in &app.fingers {
            if !self.last.contains_key(i) && !free.contains(*p) {
                self.off.insert(*i);
            }
            if !self.off.contains(i) {
                now.insert(*i, *p);
            }
        }
        // a finger more or less does not make the picture jump
        if !now.is_empty() && now.keys().eq(self.last.keys()) {
            let ((a, ra), (b, rb)) = (middle(&self.last), middle(&now));
            let by = if now.len() > 1 && ra > 6.0 { rb / ra } else { 1.0 };
            if a != b || by != 1.0 {
                self.doc.layers[0].crop = Some(shift(self.crop(), self.size, all.size(), a - all.min, b - all.min, by));
            }
        }
        self.last = now;
    }

    /// False: it is done.
    pub fn ui(&mut self, ui: &mut Ui, app: &mut App, all: Rect) -> bool {
        let head = app.top + 60.0;
        let panel = Rect::from_min_max(pos2(all.min.x, all.max.y - self.high - app.bottom), all.max);
        self.fingers(app, all, Rect::from_min_max(pos2(all.min.x, all.min.y + head), panel.right_top()));
        app.play(ui, all, "frame", &self.id, 0.0, Some(&self.doc));
        if self.guides {
            let n = live::facts().now;
            hints(ui.painter(), all, app.dark(&self.id), &format!("{:02}:{:02}", n.h, n.mi));
        }
        let mut stay = true;
        // the row on top: back, guides, studio
        let y = all.min.y + app.top + 30.0;
        if round(ui, app, pos2(all.min.x + 34.0, y), "back", "back") {
            stay = false;
        }
        if round(ui, app, pos2(all.max.x - 34.0, y), if self.guides { "eye" } else { "eyeoff" }, "guides") {
            self.guides = !self.guides;
        }
        let word = app.kit.w("in_studio").to_string();
        let g = short(ui.painter(), &word, font(14.0, 600), INK, 200.0);
        let b = Rect::from_min_max(pos2(all.max.x - 66.0 - g.size().x - 52.0, y - 21.0), pos2(all.max.x - 66.0, y + 21.0));
        let a = ui.interact(b, id("in studio"), Sense::click());
        ui.painter().rect_filled(b, radius(21.0), if a.is_pointer_button_down_on() { BACK } else { Color32::from_white_alpha(235) });
        app.kit.icon(ui.painter(), "brush", pos2(b.min.x + 23.0, y), 19.0, INK);
        ui.painter().galley(pos2(b.min.x + 38.0, y - g.size().y / 2.0), g, INK);
        named(&a, &word);
        if a.clicked() {
            self.save(app);
            let i = self.id.clone();
            app.open(&i);
            return false;
        }

        ui.painter().rect_filled(Rect::from_min_max(panel.min, panel.max + vec2(0.0, 30.0)), radius(26.0), WHITE);
        ui.interact(panel, id("frame panel"), Sense::click_and_drag());
        let inner = Rect::from_min_max(panel.min + vec2(SIDE, 16.0), panel.max - vec2(SIDE, app.bottom));
        let used = ui
            .scope_builder(egui::UiBuilder::new().max_rect(inner).id_salt("frame"), |ui| {
                let k = &app.kit;
                k.say(ui, k.w("frame_hint"), 14.0, 500, SOFT);
                ui.add_space(12.0);
                let full = ui.available_width();
                let mut hit = None;
                if self.fresh {
                    let w = (full - 16.0) / 3.0;
                    ui.horizontal(|ui| {
                        for (n, (word, icon)) in [("home", ""), ("lock", ""), ("both", "")].into_iter().enumerate() {
                            if k.pill(ui, k.w(word), icon, n == 2, w) {
                                hit = Some(n);
                            }
                            ui.add_space(8.0);
                        }
                    });
                    ui.add_space(4.0);
                    if k.link(ui, k.w(if app.st.turn == state::Turn::Never { "only_keep" } else { "turn_comes" }), SEA) {
                        hit = Some(3);
                    }
                } else {
                    let w = (full - 12.0) / 2.0;
                    ui.horizontal(|ui| {
                        if k.pill(ui, k.w("cancel"), "", false, w) {
                            hit = Some(4);
                        }
                        ui.add_space(12.0);
                        if k.pill(ui, k.w("done"), "check", true, w) {
                            hit = Some(5);
                        }
                    });
                    ui.add_space(14.0);
                }
                let used = ui.min_rect().height();
                (hit, used)
            })
            .inner;
        if (used.1 + 16.0 - self.high).abs() > 0.5 {
            self.high = used.1 + 16.0;
            ui.ctx().request_repaint();
        }
        match used.0 {
            Some(n @ 0..=2) => {
                self.save(app);
                let i = self.id.clone();
                app.choose(&i, [Place::Home, Place::Lock, Place::Both][n]);
                stay = false;
            }
            Some(3) => {
                self.save(app);
                if app.st.turn != state::Turn::Never {
                    let i = self.id.clone();
                    app.change(|s| s.put(&i));
                }
                app.tell("added");
                stay = false;
            }
            Some(4) => stay = false,
            Some(_) => {
                self.save(app);
                stay = false;
            }
            None => {}
        }
        stay
    }
}

/// An icon on a white disc, over a picture.
fn round(ui: &Ui, app: &App, c: Pos2, icon: &str, word: &str) -> bool {
    let a = ui.interact(Rect::from_center_size(c, Vec2::splat(46.0)), id(("round", word)), Sense::click());
    ui.painter().circle_filled(c, 21.0, if a.is_pointer_button_down_on() { BACK } else { Color32::from_white_alpha(235) });
    app.kit.icon(ui.painter(), icon, c, 23.0, INK);
    named(&a, app.kit.w(word));
    a.clicked()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn stays_under_the_fingers() {
        let (size, view) = ((4000.0, 3000.0), vec2(400.0, 800.0));
        // the picture is as high as the view and can only go sideways
        let c = shift([0.5, 0.5, 1.0], size, view, vec2(200.0, 100.0), vec2(100.0, 300.0), 1.0);
        let k = 800.0 / 3000.0;
        assert!((c[0] - (0.5 + 100.0 / k / 4000.0)).abs() < 1e-4 && (c[1] - 0.5).abs() < 1e-4 && c[2] == 1.0, "{c:?}");
        // never beyond its edge
        let c = shift(c, size, view, vec2(400.0, 0.0), vec2(-9000.0, 0.0), 1.0);
        assert!((c[0] - (1.0 - 200.0 / k / 4000.0)).abs() < 1e-4, "{c:?}");
        // closer: the point between the fingers stays where it is
        let p = vec2(80.0, 640.0);
        let at = |c: [f32; 3]| ((c[0] * size.0) + (p.x - 200.0) / (k * c[2]), (c[1] * size.1) + (p.y - 400.0) / (k * c[2]));
        let a = shift([0.5, 0.5, 1.0], size, view, p, p, 2.5);
        let (m, n) = (at([0.5, 0.5, 1.0]), at(a));
        assert!((m.0 - n.0).abs() < 0.6 && (m.1 - n.1).abs() < 0.6 && a[2] == 2.5, "{m:?} {n:?}");
        assert_eq!(shift(a, size, view, p, p, 100.0)[2], CLOSEST);
        assert_eq!(shift(a, size, view, p, p, 0.01)[2], 1.0);
    }
}
