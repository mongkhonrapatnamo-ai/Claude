//! An icon first has to know which app it opens. What it looks like is chosen in gallery.rs.

use crate::{
    app::{App, Other},
    gallery::Gallery,
    kit::*,
    state,
};
use egui::{Rect, Sense, Ui, pos2, vec2};
use serde_json::json;

pub struct Setup {
    /// the widget's number; 0 = it still has to get its place
    id: i32,
    /// the design it is for; "" = that is chosen afterwards
    project: String,
    now: String,
    asked: bool,
}

impl Setup {
    /// The phone wants to know what an icon on the home screen shows.
    pub fn new(id: i32, app: &App) -> Setup {
        Setup { id, project: String::new(), now: app.st.widgets.get(&id).map(|w| w.app.clone()).unwrap_or_default(), asked: false }
    }
    /// An icon from the library is to be put on the home screen.
    pub fn pin(_: &App, project: &str) -> Setup {
        Setup { id: 0, project: project.into(), now: String::new(), asked: false }
    }
    /// True: there was a page to go back to.
    pub fn back(&mut self) -> bool {
        false
    }

    /// False: it is done.
    pub fn ui(&mut self, ui: &mut Ui, app: &mut App, all: Rect) -> bool {
        if !self.asked {
            self.asked = true;
            app.search.clear();
            app.cmd(json!({"do": "apps"}));
        }
        let mut stay = true;
        let body = Rect::from_min_max(all.min + vec2(0.0, app.top), all.max - vec2(0.0, app.bottom));
        ui.scope_builder(egui::UiBuilder::new().max_rect(body.shrink2(vec2(SIDE, 0.0))).id_salt("setup"), |ui| {
            ui.set_clip_rect(body);
            let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 56.0), Sense::hover());
            if app.kit.tap(ui, pos2(r.min.x + 6.0, r.center().y), "back", 24.0, INK, app.kit.w("back")) {
                stay = false;
                if self.id != 0 {
                    app.cmd(json!({"do": "setup", "ok": false}));
                }
                return;
            }
            let g = short(ui.painter(), app.kit.w("which_app"), font(20.0, 600), INK, r.width() - 40.0);
            ui.painter().galley(pos2(r.min.x + 34.0, r.center().y - g.size().y / 2.0), g, INK);
            let marks = if self.now.is_empty() { vec![] } else { vec![self.now.clone()] };
            let Some(a) = app.app_list(ui, &marks, false, Some("no_app")) else { return };
            if !self.project.is_empty() {
                app.cmd(json!({"do": "pin", "kind": "icon", "project": self.project, "app": a.pkg, "label": a.label}));
                stay = false;
                return;
            }
            self.now = a.pkg.clone();
            app.gallery = Some(Gallery::icon(app, self.id, &a));
        });
        stay
    }
}

/// This widget shows that design from now on.
pub fn give(app: &mut App, id: i32, project: &str, other: &Other) {
    state::change(|s| {
        let w = s.widgets.entry(id).or_default();
        (w.project, w.app, w.label) = (project.into(), other.pkg.clone(), other.label.clone());
    });
    app.setup = None;
    app.cmd(json!({"do": "setup", "ok": true, "id": id}));
}
