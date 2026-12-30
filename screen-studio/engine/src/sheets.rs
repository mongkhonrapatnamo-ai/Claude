//! What slides over the pages from the bottom: choosing a wallpaper, what can be done with a design, questions.

use crate::{
    app::{After, App, Sheet, fits},
    kit::*,
    pages::{TIMES, long},
    paper::Paper,
    state::{Place, Turn},
    store::{self, Item},
};
use egui::{Align2, Color32, Rect, Sense, Ui, Vec2, pos2, vec2};
use serde_json::json;

const RED: Color32 = Color32::from_rgb(0xc2, 0x3b, 0x1e);

impl App {
    pub(crate) fn over(&mut self, ui: &mut Ui, all: Rect) {
        let f = self.ctx.animate_bool(id("sheet"), !self.sheets.is_empty());
        let Some(sheet) = self.sheets.last().cloned() else { return };
        let hit = ui.interact(all, id("dim"), Sense::click_and_drag());
        ui.painter().rect_filled(all, 0.0, Color32::from_black_alpha((90.0 * f) as u8));
        // as high as what is in it, which is known from the last picture
        let key = id(("sheet high", std::mem::discriminant(&sheet)));
        let most = all.height() - self.top - 56.0;
        let known: Option<f32> = ui.data(|d| d.get_temp(key));
        let h = (known.unwrap_or(most * 0.6) + 26.0 + self.bottom).min(most);
        let r = Rect::from_min_size(pos2(all.min.x, all.max.y - h * f), vec2(all.width(), h));
        ui.painter().rect_filled(Rect::from_min_max(r.min, r.max + vec2(0.0, 30.0)), radius(28.0), WHITE);
        ui.painter().rect_filled(Rect::from_center_size(pos2(r.center().x, r.min.y + 11.0), vec2(38.0, 4.0)), radius(2.0), LINE);
        ui.interact(r, id("panel"), Sense::click_and_drag());
        let inner = Rect::from_min_max(r.min + vec2(SIDE, 26.0), r.max - vec2(SIDE, self.bottom));
        let used = ui
            .scope_builder(egui::UiBuilder::new().max_rect(inner).id_salt(("sheet", self.sheets.len())), |ui| {
                ui.set_clip_rect(inner.expand2(vec2(SIDE, 0.0)));
                down(ui, "sheet", |ui| {
                    self.sheet(ui, &sheet);
                    ui.add_space(18.0);
                })
                .content_size
                .y
            })
            .inner;
        if known.is_none_or(|k| (k - used).abs() > 0.5) {
            ui.data_mut(|d| d.insert_temp(key, used));
            ui.ctx().request_repaint();
        }
        if hit.clicked() {
            self.sheets.pop();
        }
    }

    fn sheet(&mut self, ui: &mut Ui, s: &Sheet) {
        match s {
            Sheet::Paper(p) => self.choose_paper(ui, *p),
            Sheet::Item(i) => self.actions(ui, i),
            Sheet::Delete(i) => self.sure(ui, i),
            Sheet::Turns => self.choose_turns(ui),
            Sheet::Time(i) => self.time(ui, i),
        }
    }
    /// The words at the top of a sheet with a button that closes it.
    fn head(&mut self, ui: &mut Ui, text: &str) {
        let w = ui.available_width();
        let (r, _) = ui.allocate_exact_size(vec2(w, 40.0), Sense::hover());
        let g = short(ui.painter(), text, font(20.0, 600), INK, w - 44.0);
        ui.painter().galley(pos2(r.min.x, r.center().y - g.size().y / 2.0), g, INK);
        if self.kit.tap(ui, pos2(r.max.x - 12.0, r.center().y), "close", 22.0, SOFT, self.kit.w("close")) {
            self.sheets.pop();
        }
        ui.add_space(8.0);
    }

    fn choose_paper(&mut self, ui: &mut Ui, place: Place) {
        let lock = place == Place::Lock;
        self.head(ui, self.kit.w(if lock { "for_lock" } else { "for_home" }));
        let w = ui.available_width();
        if self.kit.pill(ui, self.kit.w("add_shot"), "plus", false, w) {
            self.sheets.clear();
            self.ask_for("new", "media", true);
        }
        ui.add_space(8.0);
        if lock && !self.st.lock.is_empty() {
            if self.kit.row(ui, "home", self.kit.w("same_home"), INK, "") {
                self.change(|s| s.lock.clear());
                self.sheets.clear();
                self.tell("set_done");
            }
            ui.add_space(6.0);
        }
        let list: Vec<Item> = self.items.iter().filter(|i| fits(i, "paper")).cloned().collect();
        if let Some(i) = self.grid(ui, &list, 3, None) {
            self.sheets.clear();
            self.choose(&i, place);
        }
    }

    fn choose_turns(&mut self, ui: &mut Ui) {
        self.head(ui, self.kit.w("turns_which"));
        let w = ui.available_width();
        if self.kit.pill(ui, self.kit.w("add_shot"), "plus", false, w) {
            self.sheets.clear();
            self.ask_for("new", "media", true);
        }
        ui.add_space(14.0);
        let list: Vec<Item> = self.items.iter().filter(|i| fits(i, "paper")).cloned().collect();
        let marks: Vec<String> = self.st.set.iter().map(|o| o.id.clone()).collect();
        if let Some(i) = self.grid(ui, &list, 3, Some(&marks)) {
            let now = self.clock();
            self.change(|s| if marks.contains(&i) { s.out(&i, now) } else { s.put(&i) });
        }
    }

    /// For which time of the day one of them is.
    fn time(&mut self, ui: &mut Ui, which: &str) {
        let (Some(i), Some(one)) = (self.item(which), self.st.set.iter().find(|o| o.id == which).cloned()) else {
            self.sheets.pop();
            return;
        };
        self.head(ui, &i.name);
        self.kit.say(ui, self.kit.w("time_for"), 14.0, 400, SOFT);
        ui.add_space(12.0);
        let now = one.time.min(3) as usize;
        for (n, icon) in ["sunrise", "sun", "sunset", "moon"].into_iter().enumerate() {
            let on = n == now;
            if self.kit.row(ui, icon, self.kit.w(TIMES[n]), if on { SEA } else { INK }, if on { "check" } else { "" }) {
                self.change(|s| {
                    if let Some(o) = s.set.iter_mut().find(|o| o.id == which) {
                        o.time = n as u8;
                    }
                });
                self.sheets.pop();
            }
        }
        if self.kit.row(ui, "more", self.kit.w("more_about"), INK, "") {
            self.sheets.pop();
            self.push(Sheet::Item(which.into()));
        }
        if self.kit.row(ui, "minus", self.kit.w("turns_out"), RED, "") {
            let now = self.clock();
            self.change(|s| s.out(which, now));
            self.sheets.pop();
        }
    }

    /// Everything that can be done with one design.
    fn actions(&mut self, ui: &mut Ui, which: &str) {
        let Some(i) = self.item(which) else {
            self.sheets.pop();
            return;
        };
        let paper = i.kind == "paper";
        let full = ui.available_width();
        let (r, _) = ui.allocate_exact_size(vec2(full, 92.0), Sense::hover());
        let q = Rect::from_min_size(r.min, vec2(62.0, 92.0));
        ui.painter().rect_filled(q, radius(14.0), if paper { BACK } else { FOAM });
        self.thumb(ui, if paper { q } else { q.shrink(6.0) }, &i, 14.0, paper);
        let x = q.max.x + 14.0;
        let name = Rect::from_min_max(pos2(x, r.min.y + 14.0), pos2(r.max.x - 40.0, r.min.y + 52.0));
        let a = ui.interact(name, id("rename"), Sense::click());
        let g = short(ui.painter(), &i.name, font(19.0, 600), INK, name.width() - 26.0);
        let end = x + g.size().x + 14.0;
        ui.painter().galley(pos2(x, name.center().y - g.size().y / 2.0), g, INK);
        self.kit.icon(ui.painter(), "brush", pos2(end, name.center().y), 17.0, SOFT);
        named(&a, self.kit.w("rename"));
        if a.clicked() {
            self.naming = Some(i.id.clone());
            self.cmd(json!({"do": "type", "text": i.name, "one": true}));
        }
        let g = short(ui.painter(), &self.about(&i), font(13.5, 400), SOFT, r.max.x - x);
        ui.painter().galley(pos2(x, name.max.y + 2.0), g, SOFT);
        if self.kit.tap(ui, pos2(r.max.x - 12.0, r.min.y + 20.0), "close", 22.0, SOFT, self.kit.w("close")) {
            self.sheets.pop();
        }
        ui.add_space(14.0);
        if paper {
            let w = (full - 16.0) / 3.0;
            let mut to = None;
            ui.horizontal(|ui| {
                for (k, p) in [("home", Place::Home), ("lock", Place::Lock), ("both", Place::Both)] {
                    if self.kit.pill(ui, self.kit.w(k), "", p == Place::Both, w) {
                        to = Some(p);
                    }
                    ui.add_space(8.0);
                }
            });
            if let Some(p) = to {
                self.sheets.clear();
                return self.choose(&i.id, p);
            }
        } else if self.kit.pill(ui, self.kit.w("put"), "check", true, full) {
            self.sheets.clear();
            return self.pin(&i.id);
        }
        if i.scene == "town" {
            ui.add_space(18.0);
            self.kit.say(ui, self.kit.w("weather"), 15.0, 600, INK);
            ui.add_space(8.0);
            let all = [("", "by_season"), ("clear", "fair"), ("snow", "snow"), ("rain", "rain"), ("blossom", "blossom")].map(|(k, w)| (k, self.kit.w(w)));
            if let Some(w) = self.kit.choices(ui, &all, &i.weather) {
                self.weather(&i.id, &w);
            }
            ui.add_space(8.0);
            self.kit.say(ui, self.kit.w("scene_note"), 13.5, 400, SOFT);
            ui.add_space(6.0);
        }
        ui.add_space(8.0);
        let turning = self.st.set.iter().any(|o| o.id == i.id);
        let rows = [
            ("frame", "size", i.shot),
            ("change_look", "drop", i.made),
            ("edit", "brush", true),
            (if turning { "turns_out" } else { "turns_in" }, "loop", paper && self.st.turn != Turn::Never),
            ("copy", "copy", true),
            ("send", "send", true),
            ("save_pic", "picture", i.clip == 0),
            ("as_gif", "gif", i.moves && !i.shot),
            ("as_clip", "film", i.moves && !(i.shot && i.clip > 0)),
            ("delete", "trash", true),
        ];
        for (k, icon, on) in rows {
            if !on || !self.kit.row(ui, icon, self.kit.w(k), if k == "delete" { RED } else { INK }, "") {
                continue;
            }
            let which = i.id.clone();
            self.sheets.clear();
            match k {
                "frame" => self.framer = crate::framer::Framer::open(self, &which, false),
                "change_look" => self.gallery = crate::gallery::Gallery::change(self, &which),
                "edit" => self.open(&which),
                "copy" => self.copy(&which),
                "send" => self.send(vec![which]),
                "save_pic" => self.save_picture(&which),
                "as_gif" | "as_clip" => self.save_film(&which, k == "as_gif"),
                "delete" => self.push(Sheet::Delete(vec![which])),
                _ => {
                    let now = self.clock();
                    self.change(|s| if turning { s.out(&which, now) } else { s.put(&which) });
                }
            }
        }
    }
    /// One line about a design: what it is and how large.
    fn about(&self, i: &Item) -> String {
        let mut t = vec![];
        if i.clip > 0 {
            t.push(format!("{} {}", self.kit.w("clip"), long(i.clip)));
        } else if i.film {
            t.push("GIF".into());
        } else if i.solid {
            t.push("3D".into());
        }
        let size = store::SIZES.iter().find(|s| s.0 == store::nearest(i.w, i.h, &i.kind)).map_or((0, 0), |s| (s.2, s.3));
        t.push(match i.kind.as_str() {
            "paper" => self.kit.w("n_paper").to_string(),
            "icon" => self.kit.w("n_icon").to_string(),
            _ => format!("{} {} × {}", self.kit.w("widget"), size.0, size.1),
        });
        t.push(format!("{} × {}", i.w.round(), i.h.round()));
        t.join("  ·  ")
    }

    fn sure(&mut self, ui: &mut Ui, which: &[String]) {
        let n = which.len();
        self.kit.say(ui, self.kit.w("del_ask"), 20.0, 600, INK);
        ui.add_space(6.0);
        let names: Vec<String> = which.iter().take(3).filter_map(|w| self.item(w)).map(|i| i.name).collect();
        let t = if n > 3 { format!("{} + {}", names.join(", "), n - 3) } else { names.join(", ") };
        self.kit.say(ui, &t, 15.0, 500, INK);
        ui.add_space(6.0);
        self.kit.say(ui, self.kit.w("del_note"), 13.5, 400, SOFT);
        ui.add_space(18.0);
        let half = (ui.available_width() - 12.0) / 2.0;
        ui.horizontal(|ui| {
            if self.kit.pill(ui, self.kit.w("cancel"), "", false, half) {
                self.sheets.pop();
            }
            ui.add_space(12.0);
            if self.kit.pill(ui, self.kit.w("delete"), "trash", true, half) {
                self.sheets.clear();
                self.delete(which);
            }
        });
    }

    /// What was wanted when the editor was left.
    pub(crate) fn then(&mut self, a: After) {
        match a {
            After::Pin(i) => self.pin(&i),
            After::Use(i) => self.push(Sheet::Item(i)),
        }
    }
}

/// Clock and icons as they lie over a wallpaper, so that one sees where the picture is covered.
pub fn hints(p: &egui::Painter, all: Rect, dark: bool, clock: &str) {
    let c = |a: u8| if dark { Color32::from_white_alpha(a) } else { Color32::from_black_alpha(a) };
    p.text(pos2(all.center().x, all.min.y + all.height() * 0.17), Align2::CENTER_CENTER, clock, font(56.0, 500), c(if dark { 215 } else { 150 }));
    for row in 0..2 {
        for i in 0..4 {
            let m = pos2(all.min.x + all.width() * (0.125 + 0.25 * i as f32), all.min.y + all.height() * (0.46 + 0.11 * row as f32));
            p.rect_filled(Rect::from_center_size(m, Vec2::splat(52.0)), radius(15.0), c(if dark { 80 } else { 46 }));
        }
    }
}

/// The wallpaper that is seen now on both screens.
pub fn seen(app: &App) -> [String; 2] {
    let now = app.clock();
    [false, true].map(|l| Paper::wanted(app.files(), l, now).unwrap_or_default())
}
