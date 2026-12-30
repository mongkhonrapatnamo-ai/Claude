//! The four pages: your screen, library, studio, connect.

use crate::{
    app::{App, Sheet, fits},
    kit::*,
    live,
    paper::Paper,
    state::{Place, Turn},
    store::{self, Item},
};
use egui::{Align2, Color32, Pos2, Rect, Sense, Stroke, StrokeKind, Ui, Vec2, pos2, vec2};
use serde_json::json;
use std::{sync::atomic::Ordering::Relaxed, time::Duration};

const RED: Color32 = Color32::from_rgb(0xc2, 0x3b, 0x1e);
pub const TURNS: [(Turn, &str); 5] = [(Turn::Never, "off"), (Turn::Wake, "turn_wake"), (Turn::Hour, "turn_hour"), (Turn::Day, "turn_day"), (Turn::Times, "turn_times")];
pub const TIMES: [&str; 4] = ["morning", "midday", "evening", "night"];

/// Minutes and seconds.
pub fn long(ms: i32) -> String {
    let s = (ms + 500) / 1000;
    format!("{}:{:02}", s / 60, s % 60)
}

impl App {
    pub(crate) fn pages(&mut self, ui: &mut Ui) {
        let all = ui.max_rect();
        ui.painter().rect_filled(all, 0.0, WHITE);
        if let Some(mut g) = self.gallery.take() {
            let more = g.ui(ui, self, all);
            if more && self.gallery.is_none() {
                self.gallery = Some(g);
            }
        } else if let Some(mut s) = self.setup.take() {
            let more = s.ui(ui, self, all);
            if more && self.setup.is_none() {
                self.setup = Some(s);
            }
        } else if let Some(mut f) = self.framer.take() {
            let more = f.ui(ui, self, all);
            if more && self.framer.is_none() {
                self.framer = Some(f);
            }
        } else if let Some(mut e) = self.editor.take() {
            let go = e.ui(ui, self, all);
            self.editor = Some(e);
            if go {
                self.leave();
            }
        } else {
            self.tabs(ui, all);
        }
        self.over(ui, all);
        self.making(ui, all);
        self.toast(ui, all);
    }
    /// How far a clip or GIF is that is being made, with a button to give it up.
    fn making(&mut self, ui: &mut Ui, all: Rect) {
        let Some(way) = self.film.clone() else { return };
        if self.editor.is_some() || self.framer.is_some() || self.gallery.is_some() || self.setup.is_some() || !self.sheets.is_empty() {
            return;
        }
        let part = way.done.load(Relaxed) as f32 / way.of.load(Relaxed).max(1) as f32;
        let r = Rect::from_min_size(pos2(all.min.x + SIDE, all.max.y - self.bottom - 62.0 - 72.0), vec2(all.width() - SIDE * 2.0, 60.0));
        let p = ui.painter();
        p.rect_filled(r, radius(18.0), WHITE);
        p.rect_stroke(r, radius(18.0), Stroke::new(1.0, LINE), StrokeKind::Inside);
        self.kit.icon(p, "film", pos2(r.min.x + 26.0, r.min.y + 24.0), 20.0, SEA);
        let t = format!("{} {} %", self.kit.w("making").replace('\u{200b}', ""), (part * 100.0) as u32);
        p.text(pos2(r.min.x + 46.0, r.min.y + 24.0), Align2::LEFT_CENTER, t, font(14.5, 500), INK);
        let line = Rect::from_min_max(pos2(r.min.x + 16.0, r.max.y - 16.0), pos2(r.max.x - 56.0, r.max.y - 11.0));
        p.rect_filled(line, radius(2.5), LINE);
        p.rect_filled(line.with_max_x(line.min.x + line.width() * part.clamp(0.02, 1.0)), radius(2.5), SEA);
        ui.interact(r, id("making"), Sense::click_and_drag());
        if self.kit.tap(ui, pos2(r.max.x - 26.0, r.center().y), "close", 20.0, SOFT, self.kit.w("cancel")) {
            way.stop.store(true, Relaxed);
        }
    }

    fn tabs(&mut self, ui: &mut Ui, all: Rect) {
        let bar = 62.0 + self.bottom;
        let body = Rect::from_min_max(all.min + vec2(0.0, self.top), all.max - vec2(0.0, bar));
        ui.scope_builder(egui::UiBuilder::new().max_rect(body.shrink2(vec2(SIDE, 0.0))).id_salt(self.tab), |ui| {
            ui.set_clip_rect(body);
            match self.tab {
                0 => self.screen(ui),
                1 => self.library(ui),
                2 => self.studio(ui),
                _ => self.connect(ui),
            }
        });
        let b = Rect::from_min_max(pos2(all.min.x, all.max.y - bar), all.max);
        ui.painter().rect_filled(b, 0.0, WHITE);
        ui.painter().line_segment([b.left_top(), b.right_top()], Stroke::new(1.0, LINE));
        if !self.picks.is_empty() && self.tab == 1 {
            return self.picked_bar(ui, b);
        }
        for (i, k) in ["screen", "library", "studio", "connect"].into_iter().enumerate() {
            let w = b.width() / 4.0;
            let r = Rect::from_min_size(b.min + vec2(w * i as f32, 0.0), vec2(w, 62.0));
            let a = ui.interact(r, id(("tab", i)), Sense::click());
            let on = self.tab == i;
            let c = if on { INK } else { SOFT };
            let m = pos2(r.center().x, r.min.y + 24.0);
            if on {
                ui.painter().rect_filled(Rect::from_center_size(m, vec2(56.0, 30.0)), radius(15.0), FOAM);
            }
            self.kit.icon(ui.painter(), k, m, 24.0, if on { SEA } else { SOFT });
            ui.painter().text(pos2(m.x, r.min.y + 49.0), Align2::CENTER_CENTER, self.kit.w(k), font(12.0, if on { 600 } else { 500 }), c);
            named(&a, self.kit.w(k));
            if a.clicked() {
                self.tab = i;
                self.picks.clear();
            }
        }
    }

    pub(crate) fn scrolled(&mut self, ui: &mut Ui, f: impl FnOnce(&mut Self, &mut Ui)) {
        down(ui, "page", |ui| {
            f(self, ui);
            ui.add_space(28.0);
        });
    }

    // -------------------------------------------------------------------------------------------- your screen

    fn screen(&mut self, ui: &mut Ui) {
        self.scrolled(ui, |a, ui| {
            // the clock on both pictures goes on even when nothing moves
            ui.ctx().request_repaint_after(Duration::from_millis(60_000 - a.clock().rem_euclid(60_000) as u64 + 20));
            a.kit.title(ui, "your_screen");
            a.previews(ui);
            ui.add_space(12.0);
            let full = ui.available_width();
            if a.phone.set {
                let (r, _) = ui.allocate_exact_size(vec2(full, 24.0), Sense::hover());
                a.kit.icon(ui.painter(), "check", pos2(r.min.x + 12.0, r.center().y), 20.0, SEA);
                let g = short(ui.painter(), a.kit.w("paper_on"), font(14.0, 500), SOFT, full - 30.0);
                ui.painter().galley(pos2(r.min.x + 28.0, r.center().y - g.size().y / 2.0), g, SOFT);
            } else {
                if a.kit.pill(ui, a.kit.w("set_paper"), "check", true, full) {
                    a.cmd(json!({"do": "paper"}));
                }
                ui.add_space(10.0);
                a.kit.say(ui, a.kit.w("paper_note"), 13.5, 400, SOFT);
            }
            ui.add_space(14.0);
            a.new_widget(ui);
            ui.add_space(14.0);
            a.turns(ui);
            a.kit.section(ui, "widgets");
            a.widgets(ui);
            ui.add_space(22.0);
            let half = (full - 12.0) / 2.0;
            ui.horizontal(|ui| {
                if a.kit.pill(ui, a.kit.w("draw_new"), "brush", false, half) {
                    a.tab = 2;
                }
                ui.add_space(12.0);
                if a.kit.pill(ui, a.kit.w("add_shot"), "plus", true, half) {
                    a.ask_for("new", "media", true);
                }
            });
        });
    }

    /// Both screens as they look now. A tap chooses another wallpaper.
    fn previews(&mut self, ui: &mut Ui) {
        let w = (ui.available_width() - 16.0) / 2.0;
        let h = w * self.size.1 as f32 / self.size.0 as f32;
        let (all, _) = ui.allocate_exact_size(vec2(ui.available_width(), h + 50.0), Sense::hover());
        let now = self.clock();
        let same = self.st.lock.is_empty();
        for (i, k) in ["home", "lock"].into_iter().enumerate() {
            let q = Rect::from_min_size(all.min + vec2((w + 16.0) * i as f32, 0.0), vec2(w, h));
            let hit = ui.interact(q.with_max_y(all.max.y), id(("show", i)), Sense::click());
            named(&hit, self.kit.w(k));
            let which = Paper::wanted(&self.files, i == 1, now).unwrap_or_default();
            ui.painter().rect_filled(q, radius(26.0), BACK);
            if ui.is_rect_visible(q) {
                self.play(ui, q, k, &which, 26.0, None);
            }
            let dark = self.dark(&which);
            let p = ui.painter();
            p.rect_stroke(q, radius(26.0), Stroke::new(1.0, LINE), StrokeKind::Inside);
            if i == 1 {
                let n = live::facts().now;
                let c = if dark { Color32::from_white_alpha(235) } else { Color32::from_rgba_unmultiplied(16, 21, 28, 200) };
                p.text(pos2(q.center().x, q.min.y + h * 0.155), Align2::CENTER_CENTER, format!("{:02}:{:02}", n.h, n.mi), font(w * 0.24, 500), c);
            } else {
                let s = w * 0.155;
                for j in 0..4 {
                    let c = pos2(q.min.x + w * (0.16 + 0.227 * j as f32), q.max.y - w * 0.2);
                    let ink = if dark { Color32::from_white_alpha(120) } else { Color32::from_black_alpha(34) };
                    p.rect_filled(Rect::from_center_size(c, Vec2::splat(s)), radius(s * 0.3), ink);
                }
            }
            let under = pos2(q.center().x, q.max.y + 17.0);
            p.text(under, Align2::CENTER_CENTER, self.kit.w(k), font(14.0, 600), INK);
            let name = if i == 1 && same { self.kit.w("same_home").to_string() } else { self.item(&which).map(|i| i.name).unwrap_or_default() };
            let g = short(p, &name, font(13.0, 400), SOFT, w - 8.0);
            p.galley(pos2(q.center().x - g.size().x / 2.0, under.y + 11.0), g, SOFT);
            if hit.clicked() {
                self.push(Sheet::Paper(if i == 0 { Place::Home } else { Place::Lock }));
            }
        }
    }

    /// Wallpapers that take turns by themselves.
    fn turns(&mut self, ui: &mut Ui) {
        card(ui, 16.0, |ui| {
            let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 26.0), Sense::hover());
            self.kit.icon(ui.painter(), "loop", pos2(r.min.x + 11.0, r.center().y), 21.0, SEA);
            ui.painter().text(pos2(r.min.x + 32.0, r.center().y), Align2::LEFT_CENTER, self.kit.w("turns"), font(16.5, 600), INK);
            ui.add_space(12.0);
            let all = TURNS.map(|(t, w)| (t.key(), self.kit.w(w)));
            if let Some(k) = self.kit.choices(ui, &all, self.st.turn.key()) {
                let t = Turn::ALL.into_iter().find(|t| t.key() == k).unwrap_or_default();
                self.take_turns(t);
            }
            ui.add_space(12.0);
            if self.st.turn == Turn::Never {
                return self.kit.say(ui, self.kit.w("turns_note"), 13.5, 400, SOFT);
            }
            self.strip(ui);
        });
    }
    pub(crate) fn take_turns(&mut self, t: Turn) {
        let now = self.clock();
        let mut more: Vec<String> = vec![];
        if t != Turn::Never && self.st.set.len() < 2 {
            // begins with the user's own pictures; without any, with everything there is
            let papers = |own: bool| self.items.iter().filter(|i| i.kind == "paper" && (i.shot || !own)).map(|i| i.id.clone()).collect::<Vec<_>>();
            more = papers(true);
            if more.len() < 2 {
                more = papers(false);
            }
        }
        self.change(|s| {
            if !more.is_empty() {
                let seen = s.behind(false, now).to_string();
                s.put(&seen);
                more.iter().for_each(|m| s.put(m));
            }
            s.take(t, now);
        });
    }
    /// The ones that take turns, in their order.
    fn strip(&mut self, ui: &mut Ui) {
        let seen = Paper::wanted(&self.files, false, self.clock()).unwrap_or_default();
        let times = self.st.turn == Turn::Times;
        let list = self.st.set.clone();
        along(ui, "strip", |ui| {
            let high = if times { 124.0 } else { 100.0 };
            let (r, a) = ui.allocate_exact_size(vec2(58.0, high), Sense::click());
            let q = r.with_max_y(r.min.y + 96.0);
            ui.painter().rect_filled(q, radius(14.0), if a.is_pointer_button_down_on() { LINE } else { FOAM });
            self.kit.icon(ui.painter(), "plus", q.center(), 24.0, SEA);
            named(&a, self.kit.w("choose"));
            if a.clicked() {
                self.push(Sheet::Turns);
            }
            for o in list {
                ui.add_space(10.0);
                let (r, a) = ui.allocate_exact_size(vec2(58.0, high), Sense::click());
                if !ui.is_rect_visible(r) {
                    continue;
                }
                let q = r.with_max_y(r.min.y + 96.0);
                let Some(i) = self.item(&o.id) else { continue };
                ui.painter().rect_filled(q, radius(14.0), BACK);
                self.thumb(ui, q, &i, 14.0, true);
                let p = ui.painter();
                let on = o.id == seen;
                p.rect_stroke(q, radius(14.0), Stroke::new(if on { 2.5 } else { 1.0 }, if on { SEA } else { LINE }), StrokeKind::Inside);
                if times {
                    p.text(
                        pos2(q.center().x, q.max.y + 15.0),
                        Align2::CENTER_CENTER,
                        self.kit.w(TIMES[o.time.min(3) as usize]),
                        font(12.5, 500),
                        if on { SEA } else { SOFT },
                    );
                }
                named(&a, &i.name);
                if a.clicked() {
                    self.push(if times { Sheet::Time(o.id) } else { Sheet::Item(o.id) });
                }
            }
        });
    }

    /// The way to the ready-made ones.
    pub(crate) fn new_widget(&mut self, ui: &mut Ui) {
        let (r, a) = ui.allocate_exact_size(vec2(ui.available_width(), 84.0), Sense::click());
        ui.painter().rect_filled(r, radius(20.0), if a.is_pointer_button_down_on() { LINE } else { FOAM });
        // a little home screen: a wide widget, a small one, two icons
        let o = r.left_center() + vec2(16.0, -24.0);
        for (x, y, w, h, c) in [
            (0.0, 0.0, 48.0, 22.0, SEA),
            (0.0, 26.0, 22.0, 22.0, INK),
            (26.0, 26.0, 9.0, 9.0, CORAL),
            (39.0, 26.0, 9.0, 9.0, SOFT),
            (26.0, 39.0, 9.0, 9.0, SOFT),
            (39.0, 39.0, 9.0, 9.0, SEA),
        ] {
            ui.painter().rect_filled(Rect::from_min_size(o + vec2(x, y), vec2(w, h)), radius(if w > 10.0 { 6.0 } else { 3.0 }), c);
        }
        let x = o.x + 64.0;
        let g = short(ui.painter(), self.kit.w("new_widget"), font(17.0, 600), INK, r.max.x - x - 48.0);
        ui.painter().galley(pos2(x, r.min.y + 14.0), g, INK);
        let t = self.kit.fit(ui, self.kit.w("ready_note"), &font(13.0, 400), r.max.x - x - 48.0);
        let g = ui.painter().layout_no_wrap(t.to_string(), font(13.0, 400), SOFT);
        ui.painter().galley(pos2(x, r.min.y + 38.0), g, SOFT);
        self.kit.icon(ui.painter(), "next", pos2(r.max.x - 26.0, r.center().y), 22.0, SOFT);
        named(&a, self.kit.w("new_widget"));
        if a.clicked() {
            self.gallery();
        }
    }

    fn widgets(&mut self, ui: &mut Ui) {
        let list: Vec<Item> = self.items.iter().filter(|i| i.kind != "paper").cloned().collect();
        self.kit.say(ui, self.kit.w("widgets_note"), 13.5, 400, SOFT);
        ui.add_space(12.0);
        along(ui, "widgets", |ui| {
            for i in list {
                let (r, a) = ui.allocate_exact_size(vec2(136.0, 136.0), Sense::click());
                ui.add_space(10.0);
                if !ui.is_rect_visible(r) {
                    continue;
                }
                let q = r.with_max_y(r.min.y + 108.0);
                ui.painter().rect_filled(q, radius(18.0), if a.is_pointer_button_down_on() { LINE } else { BACK });
                self.thumb(ui, q.shrink(10.0), &i, 0.0, false);
                let g = short(ui.painter(), &i.name, font(13.0, 500), INK, 128.0);
                ui.painter().galley(pos2(q.center().x - g.size().x / 2.0, q.max.y + 7.0), g, INK);
                named(&a, &i.name);
                if a.clicked() {
                    self.push(Sheet::Item(i.id));
                }
            }
        });
    }

    // -------------------------------------------------------------------------------------------- library

    /// Pictures in rows. Gives the one that was tapped. `marks`: which ones are chosen, when several can be.
    pub(crate) fn grid(&mut self, ui: &mut Ui, list: &[Item], columns: usize, marks: Option<&[String]>) -> Option<String> {
        let w = (ui.available_width() - 12.0 * (columns - 1) as f32) / columns as f32;
        let h = w * 1.5;
        let mut hit = None;
        let shown = crate::sheets::seen(self);
        for row in list.chunks(columns) {
            let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), h + 36.0), Sense::hover());
            if !ui.is_rect_visible(r) {
                continue;
            }
            for (j, i) in row.iter().enumerate() {
                let q = Rect::from_min_size(r.min + vec2((w + 12.0) * j as f32, 0.0), vec2(w, h));
                let a = ui.interact(q, id(("cell", &i.id, marks.is_some())), Sense::click());
                named(&a, &i.name);
                let paper = i.kind == "paper";
                ui.painter().rect_filled(q, radius(18.0), if paper { BACK } else { FOAM });
                self.thumb(ui, if paper { q } else { q.shrink(10.0) }, i, 18.0, paper);
                let p = ui.painter();
                let on = marks.is_some_and(|m| m.contains(&i.id));
                p.rect_stroke(q, radius(18.0), Stroke::new(if on { 3.0 } else { 1.0 }, if on { SEA } else { LINE }), StrokeKind::Inside);
                // what kind of thing it is, in the corner
                let word = if i.clip > 0 {
                    format!("\u{25b6}{}", long(i.clip))
                } else if i.film {
                    "GIF".into()
                } else if i.solid {
                    "3D".into()
                } else if i.moves {
                    "\u{25b6}".into()
                } else {
                    String::new()
                };
                if !word.is_empty() {
                    badge(p, q.left_bottom() + vec2(8.0, -8.0), &word);
                }
                if let Some(m) = marks {
                    let c = q.right_top() + vec2(-19.0, 19.0);
                    let n = m.iter().position(|x| *x == i.id);
                    p.circle_filled(c, 12.0, if n.is_some() { SEA } else { Color32::from_white_alpha(210) });
                    p.circle_stroke(c, 12.0, Stroke::new(1.5, if n.is_some() { SEA } else { SOFT }));
                    if n.is_some() {
                        self.kit.icon(p, "check", c, 15.0, WHITE);
                    }
                } else if shown.contains(&i.id) {
                    let c = q.left_top() + vec2(18.0, 18.0);
                    p.circle_filled(c, 11.0, SEA);
                    self.kit.icon(p, "check", c, 14.0, WHITE);
                }
                let g = short(p, &i.name, font(13.0, 500), INK, w);
                p.galley(pos2(q.center().x - g.size().x / 2.0, q.max.y + 7.0), g, INK);
                if marks.is_none() && self.long(ui, &a) {
                    self.picks = vec![i.id.clone()];
                } else if self.tapped(&a) {
                    hit = Some(i.id.clone());
                }
            }
        }
        hit
    }

    fn library(&mut self, ui: &mut Ui) {
        let picking = !self.picks.is_empty();
        if picking {
            ui.add_space(14.0);
            let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 44.0), Sense::hover());
            let t = format!("{} {}", self.kit.w("chosen"), self.picks.len());
            ui.painter().text(r.left_center(), Align2::LEFT_CENTER, t, font(24.0, 700), INK);
            if self.kit.tap(ui, pos2(r.max.x - 16.0, r.center().y), "close", 24.0, INK, self.kit.w("cancel")) {
                self.picks.clear();
            }
            ui.add_space(12.0);
        } else {
            self.kit.title(ui, "library");
            let full = ui.available_width();
            let half = (full - 10.0) / 2.0;
            ui.horizontal(|ui| {
                if self.kit.pill(ui, self.kit.w("add_shot"), "plus", true, half) {
                    self.ask_for("new", "media", true);
                }
                ui.add_space(10.0);
                if self.kit.pill(ui, self.kit.w("from_link"), "link", false, half) {
                    self.cmd(json!({"do": "link"}));
                }
            });
            ui.add_space(12.0);
        }
        self.bar(ui);
        if !picking && self.phone.walls.is_some_and(|n| n > 0) && !self.st.notes.contains_key("walls_done") && self.moving.is_none() {
            self.walls_card(ui);
            ui.add_space(12.0);
        }
        let names =
            [("all", "all"), ("paper", "papers"), ("shot", "shots"), ("widget", "widgets"), ("icon", "icons"), ("solid", "three")].map(|(k, w)| (k, self.kit.w(w)));
        if let Some(k) = above(ui, "page", |ui| self.kit.chips_wide(ui, "filter", &names, &self.filter, SIDE)) {
            self.filter = k;
        }
        ui.add_space(14.0);
        let list: Vec<Item> = self
            .items
            .iter()
            .filter(|i| match self.filter.as_str() {
                "solid" => i.solid,
                "shot" => i.shot,
                "all" => true,
                k => i.kind == k,
            })
            .cloned()
            .collect();
        self.scrolled(ui, |a, ui| {
            if !picking && matches!(a.filter.as_str(), "widget" | "icon") {
                a.new_widget(ui);
                ui.add_space(14.0);
            }
            if list.is_empty() {
                ui.add_space(30.0);
                a.kit.say(ui, a.kit.w(if a.filter == "shot" { "empty_shots" } else { "empty" }), 15.0, 500, SOFT);
            }
            let marks = a.picks.clone();
            if let Some(i) = a.grid(ui, &list, 3, picking.then_some(&marks[..])) {
                if !picking {
                    a.push(Sheet::Item(i));
                } else if let Some(n) = a.picks.iter().position(|p| *p == i) {
                    a.picks.remove(n);
                } else {
                    a.picks.push(i);
                }
            }
        });
    }
    /// How far files are that are on their way.
    fn bar(&mut self, ui: &mut Ui) {
        let Some((n, of)) = self.progress() else { return };
        let k = if self.moving.is_some() { "moving_in" } else { "adding" };
        let t = format!("{} {} / {of}", self.kit.w(k), (n + 1).min(of));
        self.kit.say(ui, &t, 14.0, 500, SOFT);
        ui.add_space(6.0);
        let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 6.0), Sense::hover());
        ui.painter().rect_filled(r, radius(3.0), LINE);
        ui.painter().rect_filled(r.with_max_x(r.min.x + r.width() * ((n as f32 + 0.3) / of as f32).min(1.0)), radius(3.0), SEA);
        ui.add_space(14.0);
    }
    /// What can be done with several at once.
    fn picked_bar(&mut self, ui: &mut Ui, b: Rect) {
        let papers = self.picks.iter().filter(|p| self.item(p).is_some_and(|i| fits(&i, "paper"))).count();
        let all: [(&str, &str, bool); 3] = [("turns", "loop", papers > 1), ("send", "send", true), ("delete", "trash", true)];
        for (i, (k, icon, on)) in all.into_iter().enumerate() {
            let w = b.width() / 3.0;
            let r = Rect::from_min_size(b.min + vec2(w * i as f32, 0.0), vec2(w, 62.0));
            let a = ui.interact(r, id(("many", i)), Sense::click());
            let c = match (on, k) {
                (false, _) => LINE,
                (_, "delete") => RED,
                _ => INK,
            };
            self.kit.icon(ui.painter(), icon, pos2(r.center().x, r.min.y + 23.0), 24.0, c);
            ui.painter().text(pos2(r.center().x, r.min.y + 48.0), Align2::CENTER_CENTER, self.kit.w(k), font(12.5, 500), c);
            named(&a, self.kit.w(k));
            if !on || !a.clicked() {
                continue;
            }
            let ids = std::mem::take(&mut self.picks);
            match k {
                "send" => self.send(ids),
                "delete" => self.push(Sheet::Delete(ids)),
                _ => {
                    let now = self.clock();
                    let ids: Vec<String> = ids.into_iter().filter(|p| self.item(p).is_some_and(|i| i.kind == "paper")).collect();
                    self.change(|s| {
                        // these ones and no others; by the day until something else is chosen
                        s.set.clear();
                        ids.iter().for_each(|i| s.put(i));
                        s.home = ids[0].clone();
                        let t = if s.turn == Turn::Never { Turn::Day } else { s.turn };
                        s.turn = Turn::Never;
                        s.take(t, now);
                    });
                    self.tab = 0;
                    self.tell("turns_on");
                    if !self.phone.set {
                        self.cmd(json!({"do": "paper"}));
                    }
                }
            }
        }
    }
    pub(crate) fn walls_card(&mut self, ui: &mut Ui) {
        card(ui, 16.0, |ui| {
            self.kit.say(ui, self.kit.w("walls_title"), 16.0, 600, INK);
            ui.add_space(4.0);
            self.kit.say(ui, self.kit.w("walls_note"), 13.5, 400, SOFT);
            ui.add_space(12.0);
            let w = ui.available_width();
            let t = format!("{} ({})", self.kit.w("walls_go"), self.phone.walls.unwrap_or(0));
            if self.kit.pill(ui, &t, "bring", false, w) {
                self.cmd(json!({"do": "walls"}));
            }
        });
    }

    // -------------------------------------------------------------------------------------------- studio

    fn studio(&mut self, ui: &mut Ui) {
        self.scrolled(ui, |a, ui| {
            a.kit.title(ui, "studio");
            let full = ui.available_width();
            if let Some(i) = a.item(&a.st.last) {
                let (r, hit) = ui.allocate_exact_size(vec2(full, 124.0), Sense::click());
                ui.painter().rect_filled(r, radius(20.0), if hit.is_pointer_button_down_on() { LINE } else { FOAM });
                let q = Rect::from_min_size(r.min + vec2(14.0, 14.0), vec2(68.0, 96.0));
                let paper = i.kind == "paper";
                ui.painter().rect_filled(q, radius(12.0), WHITE);
                a.thumb(ui, if paper { q } else { q.shrink(6.0) }, &i, 12.0, paper);
                let p = ui.painter();
                p.text(pos2(q.max.x + 16.0, r.center().y - 14.0), Align2::LEFT_CENTER, a.kit.w("go_on"), font(13.5, 500), SOFT);
                let g = short(p, &i.name, font(19.0, 600), INK, r.max.x - q.max.x - 60.0);
                p.galley(pos2(q.max.x + 16.0, r.center().y + 10.0 - g.size().y / 2.0), g, INK);
                a.kit.icon(p, "next", pos2(r.max.x - 28.0, r.center().y), 24.0, SOFT);
                named(&hit, a.kit.w("go_on"));
                if hit.clicked() {
                    a.open(&i.id);
                }
            }
            ui.add_space(12.0);
            a.new_widget(ui);
            a.kit.section(ui, "start_new");
            let w = (full - 20.0) / 3.0;
            let all = [
                ("paper", "n_paper"),
                ("three", "n_three"),
                ("icon", "n_icon"),
                ("wide", "n_wide"),
                ("small", "n_small"),
                ("bar", "n_bar"),
                ("big", "n_big"),
                ("tall", "n_tall"),
                ("half", "n_half"),
            ];
            for row in all.chunks(3) {
                let (r, _) = ui.allocate_exact_size(vec2(full, 118.0), Sense::hover());
                for (j, (k, word)) in row.iter().enumerate() {
                    let q = Rect::from_min_size(r.min + vec2((w + 10.0) * j as f32, 0.0), vec2(w, 108.0));
                    let hit = ui.interact(q, id(("new", k)), Sense::click());
                    let p = ui.painter();
                    p.rect_filled(q, radius(18.0), if hit.is_pointer_button_down_on() { LINE } else { BACK });
                    a.kind_of_page(p, pos2(q.center().x, q.min.y + 40.0), k);
                    p.text(pos2(q.center().x, q.min.y + 77.0), Align2::CENTER_CENTER, a.kit.w(word), font(13.5, 600), INK);
                    let (_, _, x, y) = store::SIZES.iter().find(|s| s.0 == *k).copied().unwrap_or_default();
                    let size = if x == 0 { a.kit.w("whole_screen").to_string() } else { format!("{x} × {y}") };
                    p.text(pos2(q.center().x, q.min.y + 94.0), Align2::CENTER_CENTER, size, font(12.0, 400), SOFT);
                    named(&hit, a.kit.w(word));
                    if hit.clicked() {
                        a.fresh(k, word);
                    }
                }
            }
            ui.add_space(10.0);
            if a.kit.pill(ui, a.kit.w("bring_in"), "bring", false, full) {
                a.ask_for("new", "any", true);
            }
            ui.add_space(8.0);
            a.kit.say(ui, a.kit.w("bring_note"), 13.0, 400, SOFT);
        });
    }
    /// A small drawing of how a page lies on the home screen.
    fn kind_of_page(&self, p: &egui::Painter, c: Pos2, what: &str) {
        let line = Stroke::new(1.6, SEA);
        if what == "three" {
            return self.kit.icon(p, "cube", c, 34.0, SEA);
        }
        let (_, _, x, y) = store::SIZES.iter().find(|s| s.0 == what).copied().unwrap_or_default();
        if x == 0 {
            p.rect_filled(Rect::from_center_size(c, vec2(24.0, 44.0)), radius(5.0), SEA);
            return;
        }
        // the phone's four columns, with the page in the middle
        let s = 11.0;
        let o = c - vec2(s * 2.0, s * 2.0);
        for i in 0..4 {
            for j in 0..4 {
                p.circle_filled(o + vec2(s * (i as f32 + 0.5), s * (j as f32 + 0.5)), 1.3, Color32::from_rgb(0xb4, 0xbf, 0xca));
            }
        }
        let (x, y) = (x.min(4), y.min(4));
        let at = o + vec2(((4 - x) / 2) as f32 * s, ((4 - y) / 2) as f32 * s);
        let r = Rect::from_min_size(at, vec2(x as f32 * s, y as f32 * s)).shrink(1.0);
        p.rect_filled(r, radius(3.0), FOAM);
        p.rect_stroke(r, radius(3.0), line, StrokeKind::Inside);
    }

    // -------------------------------------------------------------------------------------------- connect

    fn connect(&mut self, ui: &mut Ui) {
        self.scrolled(ui, |a, ui| {
            a.kit.title(ui, "connect");
            let what = a.what.clone();
            let full = ui.available_width();
            a.calendar_card(ui);
            ui.add_space(12.0);
            card(ui, 16.0, |ui| {
                a.kit.say(ui, a.kit.w("music_title"), 16.0, 600, INK);
                ui.add_space(4.0);
                a.kit.say(ui, a.kit.w("music_note"), 13.5, 400, SOFT);
            });
            ui.add_space(12.0);
            card(ui, 18.0, |ui| {
                a.kit.say(ui, a.kit.w("sheet_title"), 18.0, 600, INK);
                ui.add_space(6.0);
                a.kit.say(ui, a.kit.w("sheet_note"), 14.0, 400, SOFT);
                ui.add_space(12.0);
                let n = [
                    ("paper", "n_paper"),
                    ("wide", "n_wide"),
                    ("small", "n_small"),
                    ("icon", "n_icon"),
                    ("bar", "n_bar"),
                    ("big", "n_big"),
                    ("tall", "n_tall"),
                    ("half", "n_half"),
                ]
                .map(|(i, w)| (i, a.kit.w(w)));
                if let Some(p) = a.kit.choices(ui, &n, &what) {
                    a.what = p;
                }
                ui.add_space(14.0);
                let w = ui.available_width();
                if a.kit.pill(ui, a.kit.w("sheet"), "share", true, w) {
                    a.sheet_file(what.clone());
                }
            });
            ui.add_space(14.0);
            if a.kit.pill(ui, a.kit.w("bring_in"), "bring", false, full) {
                a.ask_for("new", "any", true);
            }
            ui.add_space(14.0);
            for (n, k) in [(1, "ibis"), (2, "blender"), (3, "block")] {
                a.guide(ui, n, k);
                ui.add_space(12.0);
            }
            a.kit.section(ui, "other_apps");
            card(ui, 16.0, |ui| {
                a.kit.say(ui, a.kit.w("link_title"), 16.0, 600, INK);
                ui.add_space(4.0);
                a.kit.say(ui, a.kit.w(if a.phone.link { "link_note" } else { "link_none" }), 13.5, 400, SOFT);
                if a.phone.link {
                    ui.add_space(12.0);
                    let w = ui.available_width();
                    if a.kit.pill(ui, a.kit.w("from_link"), "link", false, w) {
                        a.cmd(json!({"do": "link"}));
                    }
                }
            });
            if a.phone.walls.is_some_and(|n| n > 0) {
                ui.add_space(12.0);
                a.walls_card(ui);
            }
            if a.phone.plays {
                a.kit.section(ui, "widgets");
                let on = a.st.notes.contains_key("simple");
                if a.kit.switch(ui, a.kit.w("simple_title"), on) {
                    a.change(|s| {
                        let _ = if on { s.notes.remove("simple") } else { s.notes.insert("simple".into(), "1".into()) };
                    });
                    a.cmd(json!({"do": "saved", "id": ""}));
                }
                a.kit.say(ui, a.kit.w("simple_note"), 13.5, 400, SOFT);
            }
            a.kit.section(ui, "language");
            if let Some(l) = a.kit.segments(ui, &[("en", "English"), ("th", "ไทย")], if a.kit.thai { "th" } else { "en" }, full) {
                a.change(|s| s.lang = l);
                a.cmd(json!({"do": "saved", "id": ""}));
            }
            a.kit.section(ui, "about");
            for k in ["about_r", "about_all"] {
                a.kit.say(ui, a.kit.w(k), 14.0, 400, SOFT);
                ui.add_space(8.0);
            }
            let g = format!("Saltpaper {}  {}", a.phone.version, a.gpu.name());
            a.kit.say(ui, &g, 13.0, 400, SOFT);
            ui.add_space(12.0);
            if a.kit.pill(ui, a.kit.w("notices"), "info", false, full) {
                a.cmd(json!({"do": "notices"}));
            }
        });
    }

    /// Whether widgets may show the plans of the user, and the button that asks the phone for it.
    pub(crate) fn calendar_card(&mut self, ui: &mut Ui) {
        card(ui, 16.0, |ui| {
            self.kit.say(ui, self.kit.w("cal_title"), 16.0, 600, INK);
            ui.add_space(4.0);
            self.kit.say(ui, self.kit.w(if self.phone.calendar { "cal_on" } else { "cal_note" }), 13.5, 400, SOFT);
            if !self.phone.calendar {
                ui.add_space(12.0);
                let w = ui.available_width();
                if self.kit.pill(ui, self.kit.w("cal_allow"), "check", true, w) {
                    self.cmd(json!({"do": "allow", "what": "calendar"}));
                }
            }
        });
    }
    /// Clocks with our own letters and hands go on by themselves on the home screen.
    pub(crate) fn plays(&self) -> bool {
        self.phone.plays && !self.st.notes.contains_key("simple")
    }

    /// Steps for another app, folded until they are wanted.
    fn guide(&mut self, ui: &mut Ui, n: usize, k: &str) {
        let open = self.step == n;
        let mut hit = false;
        card(ui, 18.0, |ui| {
            let (r, h) = ui.allocate_exact_size(vec2(ui.available_width(), 26.0), Sense::click());
            hit = h.clicked();
            ui.painter().text(r.left_center(), Align2::LEFT_CENTER, self.kit.w(k), font(16.5, 600), INK);
            self.kit.icon(ui.painter(), if open { "up" } else { "down" }, pos2(r.max.x - 12.0, r.center().y), 22.0, SOFT);
            named(&h, self.kit.w(k));
            if !open {
                return;
            }
            for i in 1..=4 {
                let key = format!("{k}_{i}");
                let text = self.kit.w(&key);
                if text == key {
                    continue;
                }
                ui.add_space(10.0);
                let top = ui.cursor().min;
                ui.painter().circle_filled(top + vec2(11.0, 11.0), 11.0, FOAM);
                ui.painter().text(top + vec2(11.0, 11.0), Align2::CENTER_CENTER, i, font(12.5, 600), SEA);
                let w = ui.available_width() - 34.0;
                let t = self.kit.fit(ui, text, &font(14.0, 400), w);
                let g = ui.painter().layout_no_wrap(t.to_string(), font(14.0, 400), SOFT);
                ui.allocate_exact_size(vec2(1.0, g.size().y.max(22.0)), Sense::hover());
                ui.painter().galley(top + vec2(34.0, 1.0), g, SOFT);
            }
        });
        if hit {
            self.step = if open { 0 } else { n };
        }
    }
}

/// A few letters on dark ground, over a picture.
/// A few words on a dark field in the lower left corner of a picture. "▶" in front becomes a drawn triangle, the letters don't have it.
pub fn badge(p: &egui::Painter, corner: Pos2, t: &str) {
    let (play, t) = t.strip_prefix('\u{25b6}').map_or((false, t), |t| (true, t));
    let g = p.layout_no_wrap(t.into(), font(11.0, 600), WHITE);
    let sign = if !play {
        0.0
    } else if t.is_empty() {
        8.0
    } else {
        12.0
    };
    let h = g.size().y.max(13.0) + 6.0;
    let r = Rect::from_min_size(corner - vec2(0.0, h), vec2(g.size().x + sign + 13.0, h));
    p.rect_filled(r, radius(h / 2.0), Color32::from_black_alpha(130));
    if play {
        let c = pos2(r.min.x + 7.0, r.center().y);
        p.add(egui::Shape::convex_polygon(vec![c + vec2(0.0, -4.5), c + vec2(7.5, 0.0), c + vec2(0.0, 4.5)], WHITE, Stroke::NONE));
    }
    p.galley(pos2(r.min.x + 6.5 + sign, r.center().y - g.size().y / 2.0), g, WHITE);
}
