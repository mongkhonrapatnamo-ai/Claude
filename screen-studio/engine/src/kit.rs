//! The look: colours, letters, icons and the few controls the whole app is made of.

use crate::{doc::Ink, words};
use egui::{Align2, Color32, CornerRadius, FontFamily, FontId, Id, Pos2, Rect, Response, Sense, Shape, Stroke, StrokeKind, Ui, Vec2, pos2, vec2};
use std::{
    cell::RefCell,
    collections::HashMap,
    hash::{Hash, Hasher},
    sync::Arc,
};

pub const INK: Color32 = Color32::from_rgb(0x10, 0x15, 0x1c);
pub const SOFT: Color32 = Color32::from_rgb(0x58, 0x62, 0x6f);
pub const LINE: Color32 = Color32::from_rgb(0xdf, 0xe4, 0xea);
pub const SEA: Color32 = Color32::from_rgb(0x00, 0x68, 0xb0);
pub const CORAL: Color32 = Color32::from_rgb(0xff, 0x76, 0x57);
pub const FOAM: Color32 = Color32::from_rgb(0xee, 0xf6, 0xfb);
pub const BACK: Color32 = Color32::from_rgb(0xee, 0xf1, 0xf4);
pub const WHITE: Color32 = Color32::WHITE;
pub const SIDE: f32 = 20.0;

/// The colours offered everywhere.
pub const PALETTE: [u32; 16] =
    [0xffffff, 0xeef6fb, 0x9bd3ee, 0x3fa9dc, 0x0068b0, 0x063e6d, 0x10151c, 0x58626f, 0xc9d2db, 0xff7657, 0xf9a8b8, 0xffd24a, 0xf6e7c8, 0x4cb08a, 0xa9d8a0, 0x8b7bd8];

/// What a control did in this frame.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Did {
    Nothing,
    Moving,
    Done,
    /// the colour is to be taken from the page
    Pick,
}
impl Did {
    /// Something has a new value now.
    pub fn new(self) -> bool {
        matches!(self, Did::Moving | Did::Done)
    }
    /// Of two controls that belong together.
    pub fn or(self, other: Did) -> Did {
        if self == Did::Nothing || other == Did::Done { if other == Did::Nothing { self } else { other } } else { self }
    }
}

pub struct Kit {
    icons: HashMap<&'static str, Vec<Vec<Pos2>>>,
    /// the drawings for apps
    glyphs: HashMap<&'static str, Vec<Vec<Pos2>>>,
    pub thai: bool,
    rows: RefCell<HashMap<(u64, u32), Arc<str>>>,
}

pub fn font(size: f32, weight: u16) -> FontId {
    FontId::new(
        size,
        FontFamily::Name(
            match weight {
                0..450 => "w4",
                450..550 => "w5",
                550..650 => "w6",
                _ => "w7",
            }
            .into(),
        ),
    )
}
pub fn col(c: Ink) -> Color32 {
    Color32::from_rgba_unmultiplied(c.0, c.1, c.2, c.3)
}
pub fn radius(r: f32) -> CornerRadius {
    CornerRadius::same(r.min(255.0) as u8)
}

pub fn style(ctx: &egui::Context) {
    let mut f = egui::FontDefinitions::empty();
    for (n, w) in [("w4", 400), ("w5", 500), ("w6", 600), ("w7", 700)] {
        f.font_data.insert(n.into(), Arc::new(egui::FontData::from_owned(crate::fonts::own(w))));
        f.families.insert(FontFamily::Name(n.into()), vec![n.into()]);
    }
    f.families.insert(FontFamily::Proportional, vec!["w4".into()]);
    f.families.insert(FontFamily::Monospace, vec!["w4".into()]);
    ctx.set_fonts(f);
    ctx.set_theme(egui::Theme::Light);
    ctx.all_styles_mut(|s| {
        s.spacing.item_spacing = Vec2::ZERO;
        s.spacing.interact_size = vec2(1.0, 1.0);
        s.visuals = egui::Visuals::light();
        s.visuals.panel_fill = WHITE;
        s.interaction.selectable_labels = false;
        s.animation_time = 0.18;
    });
    ctx.options_mut(|o| {
        o.input_options.max_click_dist = 10.0;
        o.input_options.max_click_duration = f64::INFINITY;
    });
}

// ------------------------------------------------------------------------------------------------ what moves under the finger

const HIDDEN: egui::scroll_area::ScrollBarVisibility = egui::scroll_area::ScrollBarVisibility::AlwaysHidden;

/// A page that moves up and down. egui's own rule waits for the first touch before it believes in fingers, and then misses that one: here they always count.
pub fn down<R>(ui: &mut Ui, key: &str, f: impl FnOnce(&mut Ui) -> R) -> egui::scroll_area::ScrollAreaOutput<R> {
    let out = above(ui, key, |ui| {
        egui::ScrollArea::vertical().id_salt(key).scroll_bar_visibility(HIDDEN).scroll_source(egui::scroll_area::ScrollSource::ALL).auto_shrink(false).show(ui, f)
    });
    let slot = ui.scope_id().with(("down", key));
    ui.data_mut(|d| d.insert_temp(slot, out.id.with("area")));
    out
}
/// What stands above such a page and does not move with it: a finger that goes up or down on it still moves the page.
pub fn above<R>(ui: &mut Ui, key: &str, f: impl FnOnce(&mut Ui) -> R) -> R {
    let (slot, page) = (ui.scope_id().with(("down", key)), id("page"));
    let (mine, was) = ui.data(|d| (d.get_temp::<Id>(slot), d.get_temp::<Id>(page)));
    let put = |ui: &Ui, i: Option<Id>| {
        ui.data_mut(|d| match i {
            Some(i) => {
                d.insert_temp(page, i);
            }
            None => {
                d.remove::<Id>(page);
            }
        });
    };
    put(ui, mine);
    let r = f(ui);
    put(ui, was);
    r
}
/// A row in it that moves sideways.
pub fn along(ui: &mut Ui, key: &str, f: impl FnOnce(&mut Ui)) {
    let out = egui::ScrollArea::horizontal()
        .id_salt(key)
        .scroll_bar_visibility(HIDDEN)
        .scroll_source(egui::scroll_area::ScrollSource::ALL)
        .auto_shrink([false, true])
        .show(ui, |ui| ui.horizontal(|ui| f(ui)));
    if ui.ctx().dragged_id() == Some(out.id.with("area")) {
        passes_on(ui);
    }
}
/// A finger that goes up or down moves the page, whatever it came down on. Which way it goes is decided once, at the beginning. True = the page has it now.
fn passes_on(ui: &Ui) -> bool {
    let (from, at, since) = ui.input(|i| (i.pointer.press_origin(), i.pointer.latest_pos(), i.pointer.press_start_time()));
    let (Some(from), Some(at), Some(since)) = (from, at, since) else { return false };
    let (d, way) = (at - from, id("way"));
    if d.length() < 6.0 || ui.data(|x| x.get_temp::<f64>(way)) == Some(since) {
        return false;
    }
    if d.y.abs() > d.x.abs()
        && let Some(p) = ui.data(|x| x.get_temp::<Id>(id("page")))
    {
        ui.ctx().set_dragged_id(p);
        return true;
    }
    ui.data_mut(|x| x.insert_temp(way, since));
    false
}

impl Kit {
    #[allow(clippy::new_without_default)]
    pub fn new() -> Kit {
        Kit {
            icons: words::icons().map(|(k, d)| (k, path(d))).collect(),
            glyphs: words::glyphs().filter_map(|k| Some((k, path(words::glyph(k)?)))).collect(),
            thai: crate::state::thai(),
            rows: Default::default(),
        }
    }
    pub fn w<'a>(&self, k: &'a str) -> &'a str {
        words::get(k, self.thai)
    }

    pub fn icon(&self, p: &egui::Painter, name: &str, c: Pos2, size: f32, color: Color32) {
        self.lines(p, self.icons.get(name), c, size, color);
    }
    /// One of the drawings for apps.
    pub fn glyph(&self, p: &egui::Painter, name: &str, c: Pos2, size: f32, color: Color32) {
        self.lines(p, self.glyphs.get(name), c, size, color);
    }
    fn lines(&self, p: &egui::Painter, all: Option<&Vec<Vec<Pos2>>>, c: Pos2, size: f32, color: Color32) {
        let k = size / 24.0;
        let o = c - Vec2::splat(size / 2.0);
        for l in all.into_iter().flatten() {
            let pts: Vec<Pos2> = l.iter().map(|q| o + q.to_vec2() * k).collect();
            let s = Stroke::new(1.7 * k.max(0.8), color);
            if pts.len() == 2 && pts[0].distance(pts[1]) < 0.1 {
                p.circle_filled(pts[0], 1.6 * k, color);
            } else if pts.len() > 2 && pts[0].distance(pts[pts.len() - 1]) < 0.05 {
                p.add(Shape::closed_line(pts[..pts.len() - 1].to_vec(), s));
            } else {
                p.add(Shape::line(pts, s));
            }
        }
    }

    /// Breaks a paragraph into rows that fit. Thai words are separated by invisible marks in the word list.
    pub fn fit(&self, ui: &Ui, text: &str, f: &FontId, width: f32) -> Arc<str> {
        let mut h = std::collections::hash_map::DefaultHasher::new();
        (text, f.size.to_bits(), &f.family).hash(&mut h);
        let key = (h.finish(), width as u32);
        if let Some(r) = self.rows.borrow().get(&key) {
            return r.clone();
        }
        let wide = |s: &str| ui.painter().layout_no_wrap(s.into(), f.clone(), INK).size().x;
        let mut out = String::new();
        let mut row = String::new();
        for (i, para) in text.split('\n').enumerate() {
            if i > 0 {
                out.push_str(row.trim_end());
                out.push('\n');
                row.clear();
            }
            for w in para.split_inclusive([' ', '\u{200b}']) {
                let w = w.trim_end_matches('\u{200b}');
                if !row.is_empty() && wide(&format!("{row}{}", w.trim_end())) > width {
                    out.push_str(row.trim_end());
                    out.push('\n');
                    row.clear();
                }
                row.push_str(w);
            }
        }
        out.push_str(row.trim_end());
        let r: Arc<str> = out.into();
        self.rows.borrow_mut().insert(key, r.clone());
        r
    }

    /// A paragraph as wide as the page.
    pub fn say(&self, ui: &mut Ui, text: &str, size: f32, weight: u16, color: Color32) {
        let w = ui.available_width();
        let t = self.fit(ui, text, &font(size, weight), w);
        let g = ui.painter().layout_no_wrap(t.to_string(), font(size, weight), color);
        let (r, _) = ui.allocate_exact_size(vec2(w, g.size().y), Sense::hover());
        ui.painter().galley(r.min, g, color);
    }
    pub fn title(&self, ui: &mut Ui, k: &str) {
        ui.add_space(14.0);
        self.say(ui, self.w(k), 30.0, 700, INK);
        ui.add_space(14.0);
    }
    pub fn section(&self, ui: &mut Ui, k: &str) {
        ui.add_space(26.0);
        self.say(ui, self.w(k), 18.0, 600, INK);
        ui.add_space(10.0);
    }

    /// The main button: black and round, or white with a thin line.
    pub fn pill(&self, ui: &mut Ui, text: &str, icon: &str, full: bool, width: f32) -> bool {
        let f = font(15.0, 600);
        let (r, a) = ui.allocate_exact_size(vec2(width, 48.0), Sense::click());
        let p = ui.painter();
        let down = a.is_pointer_button_down_on();
        let (bg, fg) = if full { (if down { Color32::from_rgb(0x3a, 0x44, 0x50) } else { INK }, WHITE) } else { (if down { BACK } else { WHITE }, INK) };
        p.rect_filled(r, radius(24.0), bg);
        if !full {
            p.rect_stroke(r, radius(24.0), Stroke::new(1.2, LINE), StrokeKind::Inside);
        }
        let g = p.layout_no_wrap(text.replace('\u{200b}', ""), f, fg);
        let wide = g.size().x + if icon.is_empty() { 0.0 } else { 28.0 };
        let mut x = r.center().x - wide / 2.0;
        if !icon.is_empty() {
            self.icon(p, icon, pos2(x + 10.0, r.center().y), 20.0, fg);
            x += 28.0;
        }
        p.galley(pos2(x, r.center().y - g.size().y / 2.0), g, fg);
        named(&a, text);
        a.clicked()
    }

    pub fn chip(&self, ui: &mut Ui, text: &str, on: bool) -> bool {
        let g = ui.painter().layout_no_wrap(text.replace('\u{200b}', ""), font(14.0, 500), if on { WHITE } else { INK });
        let (r, a) = ui.allocate_exact_size(vec2(g.size().x + 28.0, 36.0), Sense::click());
        let p = ui.painter();
        p.rect_filled(
            r,
            radius(18.0),
            if on {
                INK
            } else if a.is_pointer_button_down_on() {
                LINE
            } else {
                BACK
            },
        );
        p.galley(pos2(r.min.x + 14.0, r.center().y - g.size().y / 2.0), g, INK);
        named(&a, text);
        a.clicked()
    }

    /// A row of choices that scrolls sideways when it doesn't fit.
    pub fn chips(&self, ui: &mut Ui, id: &str, all: &[(&str, &str)], now: &str) -> Option<String> {
        self.chips_wide(ui, id, all, now, 0.0)
    }
    /// The same row, but it runs on to the edges of the page, which are `side` away.
    pub fn chips_wide(&self, ui: &mut Ui, key: &str, all: &[(&str, &str)], now: &str, side: f32) -> Option<String> {
        let mut hit = None;
        let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 36.0), Sense::hover());
        // on its own, so that the page around it does not grow with it
        let mut row = ui.new_child(egui::UiBuilder::new().max_rect(r.expand2(vec2(side, 0.0))).id_salt(key));
        along(&mut row, key, |ui| {
            ui.add_space(side);
            for (k, t) in all {
                if self.chip(ui, t, *k == now) {
                    hit = Some(k.to_string());
                }
                ui.add_space(8.0);
            }
            ui.add_space((side - 8.0).max(0.0));
        });
        hit
    }
    /// All choices in sight, in as many rows as they need.
    pub fn choices(&self, ui: &mut Ui, all: &[(&str, &str)], now: &str) -> Option<String> {
        let mut hit = None;
        ui.scope(|ui| {
            ui.spacing_mut().item_spacing = vec2(8.0, 8.0);
            ui.horizontal_wrapped(|ui| {
                for (k, t) in all {
                    if self.chip(ui, t, *k == now) {
                        hit = Some(k.to_string());
                    }
                }
            });
        });
        hit
    }

    /// Two or three choices in one box.
    pub fn segments(&self, ui: &mut Ui, all: &[(&str, &str)], now: &str, width: f32) -> Option<String> {
        let (r, _) = ui.allocate_exact_size(vec2(width, 38.0), Sense::hover());
        ui.painter().rect_filled(r, radius(19.0), BACK);
        let w = width / all.len() as f32;
        let mut hit = None;
        for (i, (k, t)) in all.iter().enumerate() {
            let c = Rect::from_min_size(pos2(r.min.x + w * i as f32, r.min.y), vec2(w, 38.0));
            let a = ui.interact(c, ui.scope_id().with((*k, i)), Sense::click());
            let p = ui.painter();
            if *k == now {
                p.rect_filled(c.shrink(3.0), radius(16.0), WHITE);
                p.rect_stroke(c.shrink(3.0), radius(16.0), Stroke::new(1.0, LINE), StrokeKind::Inside);
            }
            p.text(c.center(), Align2::CENTER_CENTER, t.replace('\u{200b}', ""), font(14.0, 600), if *k == now { INK } else { SOFT });
            named(&a, t);
            if a.clicked() {
                hit = Some(k.to_string());
            }
        }
        hit
    }

    /// Icon in a touch area of its own.
    pub fn tap(&self, ui: &Ui, c: Pos2, icon: &str, size: f32, color: Color32, name: &str) -> bool {
        let r = Rect::from_center_size(c, Vec2::splat(44.0));
        let a = ui.interact(r, ui.scope_id().with((icon, c.x as i32, c.y as i32)), Sense::click());
        if a.is_pointer_button_down_on() {
            ui.painter().circle_filled(c, 21.0, BACK);
        }
        self.icon(ui.painter(), icon, c, size, color);
        named(&a, name);
        a.clicked()
    }

    /// One row: name, line with a round handle, number.
    pub fn slider(&self, ui: &mut Ui, name: &str, v: &mut f32, lo: f32, hi: f32, show: impl Fn(f32) -> String) -> Did {
        let w = ui.available_width();
        let (r, _) = ui.allocate_exact_size(vec2(w, 40.0), Sense::hover());
        let left = 92.0;
        let right = 52.0;
        let t = Rect::from_min_max(pos2(r.min.x + left, r.min.y), pos2(r.max.x - right, r.max.y));
        let a = ui.interact(t.expand2(vec2(10.0, 0.0)), ui.scope_id().with(name), Sense::click_and_drag());
        let mut did = Did::Nothing;
        let x0 = t.min.x + 10.0;
        let x1 = t.max.x - 10.0;
        let gone = a.dragged() && passes_on(ui);
        if let Some(p) = a.interact_pointer_pos()
            && (a.dragged() || a.clicked())
            && !gone
        {
            *v = lo + ((p.x - x0) / (x1 - x0)).clamp(0.0, 1.0) * (hi - lo);
            did = Did::Moving;
        }
        if a.drag_stopped() || a.clicked() {
            did = Did::Done;
        }
        let p = ui.painter();
        let y = r.center().y;
        let f = ((*v - lo) / (hi - lo)).clamp(0.0, 1.0);
        let x = x0 + (x1 - x0) * f;
        let from = if lo < 0.0 && hi > 0.0 { x0 + (x1 - x0) * (-lo / (hi - lo)) } else { x0 };
        p.text(pos2(r.min.x, y), Align2::LEFT_CENTER, name.replace('\u{200b}', ""), font(13.5, 500), SOFT);
        p.line_segment([pos2(x0, y), pos2(x1, y)], Stroke::new(4.0, LINE));
        p.circle_filled(pos2(x0, y), 2.0, LINE);
        p.circle_filled(pos2(x1, y), 2.0, LINE);
        p.line_segment([pos2(from, y), pos2(x, y)], Stroke::new(4.0, SEA));
        p.circle_filled(pos2(x, y), 11.0, WHITE);
        p.circle_stroke(pos2(x, y), 10.0, Stroke::new(if a.dragged() { 3.0 } else { 2.0 }, SEA));
        p.text(pos2(r.max.x, y), Align2::RIGHT_CENTER, show(*v), font(13.5, 500), INK);
        named(&a, name);
        did
    }

    /// Ready colours in two rows, then any colour with three lines.
    pub fn colours(&self, ui: &mut Ui, c: &mut Ink, clear: bool) -> Did {
        self.colours_and(ui, c, clear, false)
    }
    /// The same with a dropper that takes a colour from the page, and the colour as it is now.
    pub fn colours_and(&self, ui: &mut Ui, c: &mut Ink, clear: bool, dropper: bool) -> Did {
        let mut did = Did::Nothing;
        let w = ui.available_width();
        let step = w / if dropper { 9.0 } else { 8.0 };
        for row in 0..2 {
            let (r, _) = ui.allocate_exact_size(vec2(w, 42.0), Sense::hover());
            for i in 0..8 {
                let q = Ink::rgb(PALETTE[row * 8 + i]);
                let m = pos2(r.min.x + step * (i as f32 + 0.5), r.center().y);
                let a = ui.interact(Rect::from_center_size(m, vec2(step, 42.0)), ui.scope_id().with(("c", row, i)), Sense::click());
                let p = ui.painter();
                p.circle_filled(m, 15.0, col(q));
                p.circle_stroke(m, 15.0, Stroke::new(1.0, LINE));
                if (c.0, c.1, c.2) == (q.0, q.1, q.2) && c.3 > 0 {
                    p.circle_stroke(m, 18.0, Stroke::new(2.0, SEA));
                }
                named(&a, &q.hex());
                if a.clicked() {
                    *c = Ink(q.0, q.1, q.2, if c.3 == 0 { 255 } else { c.3 });
                    did = Did::Done;
                }
            }
            if dropper {
                let m = pos2(r.max.x - step / 2.0, r.center().y);
                if row == 0 {
                    let a = ui.interact(Rect::from_center_size(m, vec2(step, 42.0)), ui.scope_id().with("dropper"), Sense::click());
                    if a.is_pointer_button_down_on() {
                        ui.painter().circle_filled(m, 18.0, BACK);
                    }
                    self.icon(ui.painter(), "dropper", m, 22.0, INK);
                    named(&a, self.w("take_colour"));
                    if a.clicked() {
                        did = Did::Pick;
                    }
                } else {
                    let b = Rect::from_center_size(m, Vec2::splat(30.0));
                    ui.painter().rect_filled(b, radius(9.0), WHITE);
                    ui.painter().rect_filled(b, radius(9.0), col(*c));
                    ui.painter().rect_stroke(b, radius(9.0), Stroke::new(1.5, INK), StrokeKind::Inside);
                }
            }
        }
        let (mut h, mut s, mut v) = hsv(*c);
        let keep = ui.scope_id().with("hue");
        if s < 0.02 || v < 0.02 {
            h = ui.data(|d| d.get_temp(keep)).unwrap_or(h);
        }
        let mut a = c.3 as f32 / 255.0;
        let before = (h, s, v);
        let pct = |v: f32| format!("{}%", (v * 100.0).round());
        let d = [
            self.slider(ui, if self.thai { "เฉดสี" } else { "Hue" }, &mut h, 0.0, 359.0, |v| format!("{}°", v.round())),
            self.slider(ui, if self.thai { "ความสด" } else { "Strength" }, &mut s, 0.0, 1.0, pct),
            self.slider(ui, if self.thai { "ความสว่าง" } else { "Brightness" }, &mut v, 0.0, 1.0, pct),
        ];
        for x in d {
            if x != Did::Nothing {
                if before != (h, s, v) {
                    let k = rgb(h, s, v);
                    *c = Ink(k.0, k.1, k.2, if c.3 == 0 { 255 } else { c.3 });
                    ui.data_mut(|d| d.insert_temp(keep, h));
                }
                did = x;
            }
        }
        if clear {
            let x = self.slider(ui, self.w("fade"), &mut a, 0.0, 1.0, pct);
            if x != Did::Nothing {
                c.3 = (a * 255.0).round() as u8;
                did = x;
            }
        }
        did
    }

    /// Small buttons side by side, each an icon with its word below. Gives the number of the one that was tapped.
    pub fn strip(&self, ui: &mut Ui, all: &[(&str, &str)]) -> Option<usize> {
        self.strip_on(ui, all, usize::MAX, 8)
    }
    /// The same with one of them switched on; `most` = how many stand in a row.
    pub fn strip_on(&self, ui: &mut Ui, all: &[(&str, &str)], on: usize, most: usize) -> Option<usize> {
        let mut hit = None;
        let step = ui.available_width() / most.min(all.len().max(1)) as f32;
        for (row, part) in all.chunks(most).enumerate() {
            let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 56.0), Sense::hover());
            for (i, (icon, word)) in part.iter().enumerate() {
                let n = row * most + i;
                let c = Rect::from_min_size(r.min + vec2(step * i as f32, 0.0), vec2(step, 54.0));
                let a = ui.interact(c, ui.scope_id().with(("strip", *icon, n)), Sense::click());
                let p = ui.painter();
                if a.is_pointer_button_down_on() || on == n {
                    p.rect_filled(c.shrink2(vec2(1.5, 0.0)), radius(14.0), if on == n { FOAM } else { BACK });
                }
                let k = if on == n { SEA } else { INK };
                self.icon(p, icon, pos2(c.center().x, c.min.y + 19.0), 21.0, k);
                small_word(p, word, pos2(c.center().x, c.min.y + 41.0), step - 2.0, if on == n { SEA } else { SOFT });
                named(&a, word);
                if a.clicked() {
                    hit = Some(n);
                }
            }
        }
        hit
    }

    /// One line of a list: icon and words. `tail` is an icon at the end.
    pub fn row(&self, ui: &mut Ui, icon: &str, text: &str, color: Color32, tail: &str) -> bool {
        let (r, a) = ui.allocate_exact_size(vec2(ui.available_width(), 54.0), Sense::click());
        let p = ui.painter();
        if a.is_pointer_button_down_on() {
            p.rect_filled(r, radius(14.0), BACK);
        }
        self.icon(p, icon, pos2(r.min.x + 16.0, r.center().y), 23.0, color);
        let end = if tail.is_empty() { 8.0 } else { 36.0 };
        let g = short(p, text, font(16.0, 500), color, r.width() - 46.0 - end);
        p.galley(pos2(r.min.x + 46.0, r.center().y - g.size().y / 2.0), g, color);
        if !tail.is_empty() {
            self.icon(p, tail, pos2(r.max.x - 16.0, r.center().y), 20.0, SOFT);
        }
        named(&a, text);
        a.clicked()
    }

    /// Words with a switch at the end of the line.
    pub fn switch(&self, ui: &mut Ui, text: &str, on: bool) -> bool {
        let w = ui.available_width();
        let t = self.fit(ui, text, &font(15.0, 500), w - 66.0);
        let g = ui.painter().layout_no_wrap(t.to_string(), font(15.0, 500), INK);
        let (r, a) = ui.allocate_exact_size(vec2(w, g.size().y.max(28.0) + 16.0), Sense::click());
        let f = ui.ctx().animate_bool(a.id, on);
        let p = ui.painter();
        p.galley(pos2(r.min.x, r.center().y - g.size().y / 2.0), g, INK);
        let b = Rect::from_center_size(pos2(r.max.x - 25.0, r.center().y), vec2(50.0, 30.0));
        p.rect_filled(b, radius(15.0), LINE.lerp_to_gamma(SEA, f));
        p.circle_filled(pos2(b.min.x + 15.0 + 20.0 * f, b.center().y), 12.0, WHITE);
        named(&a, text);
        a.clicked()
    }

    /// Words that can be tapped, without a box around them.
    pub fn link(&self, ui: &mut Ui, text: &str, color: Color32) -> bool {
        let (r, a) = ui.allocate_exact_size(vec2(ui.available_width(), 44.0), Sense::click());
        let c = if a.is_pointer_button_down_on() { SOFT } else { color };
        ui.painter().text(r.center(), Align2::CENTER_CENTER, text.replace('\u{200b}', ""), font(15.0, 600), c);
        named(&a, text);
        a.clicked()
    }
}

/// One line of words that ends in … when it doesn't fit.
pub fn short(p: &egui::Painter, text: &str, f: FontId, color: Color32, width: f32) -> Arc<egui::Galley> {
    let mut job = egui::text::LayoutJob::simple_singleline(text.replace('\u{200b}', ""), f, color);
    job.wrap = egui::text::TextWrapping::truncate_at_width(width.max(1.0));
    p.layout_job(job)
}

/// A white box with round corners; gives the inside.
pub fn card<R>(ui: &mut Ui, pad: f32, f: impl FnOnce(&mut Ui) -> R) -> R {
    let w = ui.available_width();
    let top = ui.cursor().min;
    let r = ui.scope_builder(egui::UiBuilder::new().max_rect(Rect::from_min_size(top + vec2(pad, pad), vec2(w - pad * 2.0, 4000.0))), |ui| f(ui));
    let b = Rect::from_min_size(top, vec2(w, r.response.rect.height() + pad * 2.0));
    ui.allocate_rect(b, Sense::hover());
    ui.painter().rect_stroke(b, radius(20.0), Stroke::new(1.0, LINE), StrokeKind::Inside);
    r.inner
}

/// A word below a picture: it gets smaller when it is too wide.
pub fn small_word(p: &egui::Painter, word: &str, at: Pos2, wide: f32, tint: Color32) {
    let text = word.replace('\u{200b}', "");
    let mut size = 11.0;
    let mut g = p.layout_no_wrap(text.clone(), font(size, 500), tint);
    while g.size().x > wide && size > 8.0 {
        size -= 0.5;
        g = p.layout_no_wrap(text.clone(), font(size, 500), tint);
    }
    p.galley(at - g.size() / 2.0, g, tint);
}

pub fn named(a: &Response, name: &str) {
    a.widget_info(|| egui::WidgetInfo::labeled(egui::Role::Button, true, name));
    NAMES.with_borrow_mut(|n| {
        if let Some(n) = n {
            n.push((name.replace('\u{200b}', ""), a.interact_rect));
        }
    });
}
thread_local! {
    static NAMES: RefCell<Option<Vec<(String, Rect)>>> = const { RefCell::new(None) };
}
/// Where everything with a name was in the last picture, for whoever presses buttons without eyes. The first call begins the list.
pub fn names() -> Vec<(String, Rect)> {
    NAMES.with_borrow_mut(|n| n.replace(vec![])).unwrap_or_default()
}
pub fn id(s: impl std::hash::Hash + std::fmt::Debug) -> Id {
    Id::unique(format!("{s:?}"))
}

pub fn hsv(c: Ink) -> (f32, f32, f32) {
    let [r, g, b] = [c.0, c.1, c.2].map(|v| v as f32 / 255.0);
    let (hi, lo) = (r.max(g).max(b), r.min(g).min(b));
    let d = hi - lo;
    let h = if d == 0.0 {
        0.0
    } else if hi == r {
        60.0 * ((g - b) / d).rem_euclid(6.0)
    } else if hi == g {
        60.0 * ((b - r) / d + 2.0)
    } else {
        60.0 * ((r - g) / d + 4.0)
    };
    (h, if hi == 0.0 { 0.0 } else { d / hi }, hi)
}
pub fn rgb(h: f32, s: f32, v: f32) -> Ink {
    let f = |n: f32| {
        let k = (n + h / 60.0) % 6.0;
        ((v - v * s * k.min(4.0 - k).clamp(0.0, 1.0)) * 255.0).round() as u8
    };
    Ink(f(5.0), f(3.0), f(1.0), 255)
}

/// Reads an icon's outline and turns curves into short lines.
pub fn path(d: &str) -> Vec<Vec<Pos2>> {
    let mut t: Vec<Result<char, f32>> = vec![];
    let b: Vec<char> = d.chars().collect();
    let mut i = 0;
    while i < b.len() {
        if b[i].is_ascii_alphabetic() {
            t.push(Ok(b[i]));
            i += 1;
        } else if b[i].is_ascii_digit() || matches!(b[i], '-' | '.') {
            let s = i;
            i += 1;
            let mut dot = b[s] == '.';
            while i < b.len() && (b[i].is_ascii_digit() || (b[i] == '.' && !dot)) {
                dot |= b[i] == '.';
                i += 1;
            }
            t.push(Err(b[s..i].iter().collect::<String>().parse().unwrap_or(0.0)));
        } else {
            i += 1;
        }
    }
    let mut out: Vec<Vec<Pos2>> = vec![];
    let (mut at, mut start, mut cmd, mut i) = (Pos2::ZERO, Pos2::ZERO, 'M', 0);
    let mut bend: Option<Pos2> = None;
    while i < t.len() {
        if let Ok(c) = t[i] {
            cmd = c;
            i += 1;
            if matches!(c, 'Z' | 'z') {
                if let Some(l) = out.last_mut() {
                    l.push(start);
                }
                at = start;
                continue;
            }
        }
        let mut n = || {
            let v = t.get(i).and_then(|v| v.err()).unwrap_or(0.0);
            i += 1;
            v
        };
        let rel = if cmd.is_lowercase() { at.to_vec2() } else { Vec2::ZERO };
        let last = bend.take();
        match cmd.to_ascii_uppercase() {
            'M' => {
                at = pos2(n(), n()) + rel;
                start = at;
                out.push(vec![at]);
                cmd = if cmd == 'm' { 'l' } else { 'L' };
            }
            'L' => {
                at = pos2(n(), n()) + rel;
                push(&mut out, start, at);
            }
            'H' => {
                at.x = n() + rel.x;
                push(&mut out, start, at);
            }
            'V' => {
                at.y = n() + rel.y;
                push(&mut out, start, at);
            }
            // a smooth curve starts in the direction the last one ended
            'C' | 'S' => {
                let a = if cmd.eq_ignore_ascii_case(&'C') { pos2(n(), n()) + rel } else { last.map_or(at, |b| at + (at - b)) };
                let (b, e) = (pos2(n(), n()) + rel, pos2(n(), n()) + rel);
                for k in 1..=14 {
                    let f = k as f32 / 14.0;
                    let g = 1.0 - f;
                    push(&mut out, start, (at.to_vec2() * g * g * g + a.to_vec2() * 3.0 * g * g * f + b.to_vec2() * 3.0 * g * f * f + e.to_vec2() * f * f * f).to_pos2());
                }
                at = e;
                bend = Some(b);
            }
            'A' => {
                let (rx, ry, _, big, sweep) = (n(), n(), n(), n() > 0.5, n() > 0.5);
                let e = pos2(n(), n()) + rel;
                arc(&mut out, start, at, e, rx, ry, big, sweep);
                at = e;
            }
            _ => {
                i += 1;
            }
        }
    }
    out
}
fn push(o: &mut Vec<Vec<Pos2>>, start: Pos2, p: Pos2) {
    if o.is_empty() {
        o.push(vec![start]);
    }
    o.last_mut().unwrap().push(p);
}
#[allow(clippy::too_many_arguments)]
fn arc(o: &mut Vec<Vec<Pos2>>, start: Pos2, a: Pos2, b: Pos2, rx: f32, ry: f32, big: bool, sweep: bool) {
    let (dx, dy) = ((a.x - b.x) / 2.0 / rx, (a.y - b.y) / 2.0 / ry);
    let d = dx * dx + dy * dy;
    let (rx, ry, dx, dy, d) = if d > 1.0 {
        let s = d.sqrt();
        (rx * s, ry * s, dx / s, dy / s, 1.0)
    } else {
        (rx, ry, dx, dy, d)
    };
    let k = ((1.0 - d) / d.max(1e-9)).max(0.0).sqrt() * if big == sweep { -1.0 } else { 1.0 };
    let (cx, cy) = (k * dy, -k * dx);
    let c = pos2((a.x + b.x) / 2.0 + cx * rx, (a.y + b.y) / 2.0 + cy * ry);
    let (f, t) = ((dy - cy).atan2(dx - cx), (-dy - cy).atan2(-dx - cx));
    let full = std::f32::consts::TAU;
    let mut s = t - f;
    if sweep && s < 0.0 {
        s += full;
    }
    if !sweep && s > 0.0 {
        s -= full;
    }
    let n = ((s.abs() / 0.22).ceil() as usize).max(2);
    for i in 1..=n {
        let q = f + s * i as f32 / n as f32;
        push(o, start, if i == n { b } else { pos2(c.x + rx * q.cos(), c.y + ry * q.sin()) });
    }
}
