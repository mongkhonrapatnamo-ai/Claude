//! A widget's own page: which design it shows, and for an icon which app it opens.

use crate::{
    app::{App, Other},
    kit::*,
    state::{self, Widget},
    store::Item,
};
use egui::{Align2, Rect, Sense, Ui, Vec2, pos2, vec2};
use serde_json::{Value, json};

#[derive(PartialEq, Clone, Copy)]
enum Step {
    App,
    Design,
}

pub struct Setup {
    /// the widget's number; 0 = it still has to get its place
    id: i32,
    icon: bool,
    /// size of the widget in cells, when known
    wide: bool,
    step: Step,
    project: String,
    app: Other,
    asked: bool,
}

impl Setup {
    /// The phone wants to know what a widget shows.
    pub fn new(v: &Value, app: &App) -> Setup {
        let id = v["id"].as_i64().unwrap_or(0) as i32;
        let icon = v["kind"].as_str() == Some("icon");
        let old = app.st.widgets.get(&id).cloned().unwrap_or_default();
        Setup {
            id,
            icon,
            wide: v["w"].as_f64().unwrap_or(0.0) > v["h"].as_f64().unwrap_or(0.0) * 1.3,
            step: if icon { Step::App } else { Step::Design },
            project: old.project,
            app: Other { pkg: old.app, label: old.label, icon: 0 },
            asked: false,
        }
    }
    /// An icon is to be put on the home screen: first it has to know which app it opens.
    pub fn pin(_: &App, project: &str) -> Setup {
        Setup { id: 0, icon: true, wide: false, step: Step::App, project: project.into(), app: Other::default(), asked: false }
    }
    /// True: there was a page to go back to.
    pub fn back(&mut self) -> bool {
        let to = self.icon && self.step == Step::Design;
        if to {
            self.step = Step::App;
        }
        to
    }

    /// False: it is done.
    pub fn ui(&mut self, ui: &mut Ui, app: &mut App, all: Rect) -> bool {
        if self.icon && !self.asked {
            self.asked = true;
            app.search.clear();
            app.cmd(json!({"do": "apps"}));
        }
        let mut stay = true;
        let body = Rect::from_min_max(all.min + vec2(0.0, app.top), all.max - vec2(0.0, app.bottom));
        ui.scope_builder(egui::UiBuilder::new().max_rect(body.shrink2(vec2(SIDE, 0.0))).id_salt(("setup", self.step == Step::App)), |ui| {
            ui.set_clip_rect(body);
            let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 56.0), Sense::hover());
            if app.kit.tap(ui, pos2(r.min.x + 6.0, r.center().y), "back", 24.0, INK, app.kit.w("back")) && !self.back() {
                stay = false;
                if self.id != 0 {
                    app.cmd(json!({"do": "setup", "ok": false}));
                }
            }
            let t = app.kit.w(if self.step == Step::App { "which_app" } else { "which_design" }).to_string();
            let g = short(ui.painter(), &t, font(20.0, 600), INK, r.width() - 40.0);
            ui.painter().galley(pos2(r.min.x + 34.0, r.center().y - g.size().y / 2.0), g, INK);
            if stay {
                stay = if self.step == Step::App { self.apps(ui, app) } else { self.designs(ui, app) };
            }
        });
        stay
    }

    fn apps(&mut self, ui: &mut Ui, app: &mut App) -> bool {
        let full = ui.available_width();
        let (r, a) = ui.allocate_exact_size(vec2(full, 46.0), Sense::click());
        ui.painter().rect_filled(r, radius(23.0), BACK);
        app.kit.icon(ui.painter(), "search", pos2(r.min.x + 24.0, r.center().y), 20.0, SOFT);
        let empty = app.search.is_empty();
        let t = if empty { app.kit.w("search").to_string() } else { app.search.clone() };
        ui.painter().text(pos2(r.min.x + 44.0, r.center().y), Align2::LEFT_CENTER, t.replace('\u{200b}', ""), font(15.0, 500), if empty { SOFT } else { INK });
        named(&a, app.kit.w("search"));
        if a.clicked() {
            let t = app.search.clone();
            app.cmd(json!({"do": "type", "text": t, "one": true, "all": true}));
        }
        ui.add_space(8.0);
        let want = app.search.trim().to_lowercase();
        let list: Vec<Other> = app.apps.iter().filter(|a| want.is_empty() || a.label.to_lowercase().contains(&want)).cloned().collect();
        let mut hit: Option<Other> = None;
        app.scrolled(ui, |app, ui| {
            if want.is_empty() && app.kit.row(ui, "app", app.kit.w("no_app"), INK, "") {
                hit = Some(Other::default());
            }
            if app.apps.is_empty() {
                ui.add_space(24.0);
                app.kit.say(ui, app.kit.w("reading_apps"), 14.0, 400, SOFT);
            }
            for a in list {
                let (r, x) = ui.allocate_exact_size(vec2(full, 58.0), Sense::click());
                if !ui.is_rect_visible(r) {
                    continue;
                }
                if x.is_pointer_button_down_on() {
                    ui.painter().rect_filled(r, radius(14.0), BACK);
                }
                let q = Rect::from_center_size(pos2(r.min.x + 22.0, r.center().y), Vec2::splat(42.0));
                app.app_icon(ui, q, &a.pkg, a.icon);
                let g = short(ui.painter(), &a.label, font(16.0, 500), INK, full - 90.0);
                ui.painter().galley(pos2(r.min.x + 56.0, r.center().y - g.size().y / 2.0), g, INK);
                if a.pkg == self.app.pkg {
                    app.kit.icon(ui.painter(), "check", pos2(r.max.x - 16.0, r.center().y), 20.0, SEA);
                }
                named(&x, &a.label);
                if x.clicked() {
                    hit = Some(a);
                }
            }
        });
        let Some(a) = hit else { return true };
        self.app = a;
        if self.id == 0 {
            app.cmd(json!({"do": "pin", "kind": "icon", "project": self.project, "app": self.app.pkg, "label": self.app.label}));
            return false;
        }
        self.step = Step::Design;
        true
    }

    fn designs(&mut self, ui: &mut Ui, app: &mut App) -> bool {
        let slot = if self.icon { "icon" } else { "widget" };
        let mut list: Vec<Item> = app.items.iter().filter(|i| crate::app::fits(i, slot)).cloned().collect();
        // the ones that have the widget's own shape come first
        let far = |i: &Item| self.wide != (i.w > i.h * 1.3);
        list.sort_by_key(far);
        let marks = vec![self.project.clone()];
        let mut hit = None;
        app.scrolled(ui, |app, ui| {
            if list.is_empty() {
                app.kit.say(ui, app.kit.w("empty"), 15.0, 500, SOFT);
            }
            hit = app.grid(ui, &list, if self.icon { 3 } else { 2 }, Some(&marks));
        });
        let Some(p) = hit else { return true };
        let w = Widget { project: p, app: self.app.pkg.clone(), label: self.app.label.clone(), kind: String::new() };
        let n = self.id;
        state::change(|s| {
            let kind = s.widgets.get(&n).map(|w| w.kind.clone()).unwrap_or_default();
            s.widgets.insert(n, Widget { kind, ..w });
        });
        app.cmd(json!({"do": "setup", "ok": true, "id": n}));
        false
    }
}
