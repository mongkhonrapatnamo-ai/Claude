//! Ready-made widgets: one is chosen, gets a look and what the user puts in, and goes to the home screen. The same page makes icons for apps.

use crate::{
    app::{App, From, Other},
    doc::{Doc, Ink, Layer},
    kit::*,
    live,
    paper::Paper,
    raster,
    ready::{self, GROUPS, Look, Made, Own, PLACES, Ready, STYLES},
    setup,
    store::{self, Item},
    words,
};
use egui::{Align2, Color32, Rect, Sense, Shape, Stroke, StrokeKind, Ui, Vec2, pos2, vec2};
use serde_json::json;
use std::{
    collections::HashMap,
    hash::{Hash, Hasher},
    path::{Path, PathBuf},
};

/// Which page of it is seen.
#[derive(Clone, Copy, PartialEq, Debug)]
enum Step {
    All,
    One,
    /// chooses apps: several, or the one an icon stands for
    Apps,
    /// what a tap on the widget opens
    Tap,
    /// one of the cities
    Place(usize),
    /// designs from the library
    Mine,
}

pub struct Gallery {
    /// a new number for every page that is opened anew, so that it begins at its top
    page: u64,
    top: u64,
    step: Step,
    /// the page it was opened on: going back from there leaves
    from: Step,
    group: &'static str,
    which: &'static Ready,
    size: &'static str,
    /// the size the waiting widget has, "" = any
    want: &'static str,
    pub look: Look,
    pub own: Own,
    /// what a tap opens; "" = as the widget has it
    tap: String,
    /// the widget on the home screen that waits for a design; 0 = none
    id: i32,
    /// the design that is being changed, or the one that was made here last
    design: String,
    /// only to change that design
    change: bool,
    docs: HashMap<&'static str, Drawn>,
    colours: bool,
    typing: bool,
    /// the user has chosen the apps, or they were found on the phone
    asked: bool,
}
struct Drawn {
    stamp: u64,
    doc: Doc,
    /// it has words that are different in Thai
    speaks: bool,
}

/// Files of a widget that is not in the library yet.
pub fn table(files: &Path) -> PathBuf {
    files.join("extra").join("new")
}
/// The number of the design on that table.
pub const NEW: &str = "new";

fn size_of(s: &str) -> &'static str {
    store::SIZES.iter().map(|q| q.0).find(|q| *q == s).unwrap_or("")
}

impl Gallery {
    pub fn new(app: &App) -> Gallery {
        let look = app.st.notes.get("look").and_then(|s| Made::read(s)).map_or(Look { thai: app.kit.thai, ..Default::default() }, |m| m.look);
        let _ = std::fs::remove_dir_all(table(app.files()));
        let _ = std::fs::create_dir_all(table(app.files()).join("assets"));
        let n = store::now();
        Gallery {
            page: n,
            top: n,
            step: Step::All,
            from: Step::All,
            group: "",
            which: &ready::ALL[0],
            size: "",
            want: "",
            look,
            own: Own::default(),
            tap: String::new(),
            id: 0,
            design: String::new(),
            change: false,
            docs: HashMap::new(),
            colours: false,
            typing: false,
            asked: false,
        }
    }
    /// A widget has its place already and waits for a design.
    pub fn place(app: &App, id: i32, size: &str) -> Gallery {
        Gallery { id, want: size_of(size), ..Gallery::new(app) }
    }
    /// An icon for this app. `id`: the widget that waits for it, or 0.
    pub fn icon(app: &App, id: i32, other: &Other) -> Gallery {
        let mut g = Gallery { id, step: Step::One, from: Step::One, asked: true, ..Gallery::new(app) };
        g.choose("icon");
        if !other.pkg.is_empty() {
            g.own.apps = vec![(other.pkg.clone(), other.label.clone())];
        }
        g.own_pictures(app);
        g
    }
    /// Gives a widget that was made here another look.
    pub fn change(app: &App, design: &str) -> Option<Gallery> {
        let d = store::load(app.files(), design).ok()?;
        let m = Made::read(&d.made)?;
        let mut g = Gallery { step: Step::One, from: Step::One, design: design.into(), change: true, asked: true, ..Gallery::new(app) };
        g.which = ready::find(&m.key)?;
        g.size = size_of(&m.size);
        (g.look, g.own) = (m.look, m.own);
        if d.tap != g.which.make(g.size, &g.look, &g.own).tap {
            g.tap = d.tap;
        }
        let to = table(app.files()).join("assets");
        for f in std::fs::read_dir(app.dir(design).join("assets")).into_iter().flatten().flatten() {
            let _ = std::fs::copy(f.path(), to.join(f.file_name()));
        }
        Some(g)
    }
    fn choose(&mut self, key: &str) {
        if let Some(r) = ready::find(key) {
            self.top += 1;
            self.which = r;
            self.size = self.size_for(r);
        }
    }
    fn size_for(&self, r: &Ready) -> &'static str {
        if r.sizes.contains(&self.want) { self.want } else { r.sizes[0] }
    }

    /// True: there was a page to go back to.
    pub fn back(&mut self) -> bool {
        if self.step == self.from {
            return false;
        }
        self.step = match self.step {
            Step::Mine => self.from,
            Step::One => Step::All,
            _ => Step::One,
        };
        true
    }
    /// It is closed without an answer for the widget that waits.
    pub fn leave(&self, app: &mut App) {
        if self.id != 0 && app.setup.is_none() {
            app.cmd(json!({"do": "setup", "ok": false}));
        }
    }
    /// What was typed is for the widget and not for a search.
    pub fn typing(&self) -> bool {
        self.typing
    }
    pub fn typed(&mut self, t: &str, done: bool) {
        self.own.title = t.chars().take(400).collect();
        if done {
            self.typing = false;
        }
    }
    /// The picture the user has chosen lies on the table now.
    pub fn photo(&mut self, l: &Layer) -> bool {
        let ok = l.kind == "image";
        if ok {
            self.own.photo = l.src.clone();
        }
        ok
    }
    /// The apps of this phone are known now.
    fn found(&mut self, app: &App) {
        if self.asked || app.apps.is_empty() {
            return;
        }
        self.asked = true;
        if self.own.apps.is_empty() {
            let all: Vec<(String, String)> = app.apps.iter().map(|a| (a.pkg.clone(), a.label.clone())).collect();
            self.own.apps = ready::usual(&all);
        }
    }
    /// The apps' own pictures come along into the design.
    fn own_pictures(&self, app: &App) {
        let to = table(app.files()).join("assets");
        for (pkg, _) in &self.own.apps {
            let from = crate::ask::home().cache.join("apps").join(format!("{pkg}.png"));
            let to = to.join(ready::picture_of(pkg));
            if !to.is_file() && from.is_file() {
                let _ = std::fs::copy(from, to);
            }
        }
    }

    fn doc(&mut self, r: &'static Ready, size: &'static str) -> &Drawn {
        let mut h = std::collections::hash_map::DefaultHasher::new();
        (r.key, size, format!("{:?}{:?}", self.look, self.own)).hash(&mut h);
        let stamp = h.finish();
        if self.docs.get(r.key).is_none_or(|d| d.stamp != stamp) {
            let doc = r.make(size, &self.look, &self.own);
            let other = r.make(size, &Look { thai: !self.look.thai, ..self.look.clone() }, &self.own);
            let speaks = doc.layers.iter().zip(&other.layers).any(|(a, b)| (&a.text, &a.live) != (&b.text, &b.live));
            self.docs.insert(r.key, Drawn { stamp, doc, speaks });
        }
        &self.docs[r.key]
    }

    // -------------------------------------------------------------------------------------------- pages

    /// False: it is done.
    pub fn ui(&mut self, ui: &mut Ui, app: &mut App, all: Rect) -> bool {
        self.found(app);
        let mut stay = true;
        let body = Rect::from_min_max(all.min + vec2(0.0, app.top), all.max - vec2(0.0, app.bottom));
        ui.scope_builder(egui::UiBuilder::new().max_rect(body.shrink2(vec2(SIDE, 0.0))).id_salt(("gallery", self.page, format!("{:?}", self.step))), |ui| {
            ui.set_clip_rect(body);
            let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 56.0), Sense::hover());
            if app.kit.tap(ui, pos2(r.min.x + 6.0, r.center().y), "back", 24.0, INK, app.kit.w("back")) && !self.back() {
                stay = false;
                return;
            }
            let t = match self.step {
                Step::All => app.kit.w("new_widget").to_string(),
                Step::Mine => app.kit.w("own_designs").to_string(),
                Step::One => app.kit.w(&format!("r_{}", self.which.key)).to_string(),
                Step::Apps if self.many() > 1 => format!("{}  {} / {}", app.kit.w("which_apps"), self.own.apps.len().min(self.many()), self.many()),
                Step::Apps | Step::Tap => app.kit.w("which_app").to_string(),
                Step::Place(_) => app.kit.w("which_city").to_string(),
            };
            let g = short(ui.painter(), &t, font(20.0, 600), INK, r.width() - 40.0);
            ui.painter().galley(pos2(r.min.x + 34.0, r.center().y - g.size().y / 2.0), g, INK);
            match self.step {
                Step::All => self.all(ui, app),
                Step::One => stay = self.one(ui, app, body),
                Step::Apps => self.apps(ui, app, body),
                Step::Tap => self.tapped(ui, app),
                Step::Place(n) => self.places(ui, app, n),
                Step::Mine => stay = self.mine(ui, app),
            }
        });
        if !stay {
            self.leave(app);
        }
        stay
    }

    /// Round samples of every look.
    fn styles(&mut self, ui: &mut Ui, app: &App) {
        let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 72.0), Sense::hover());
        let mut row = ui.new_child(egui::UiBuilder::new().max_rect(r.expand2(vec2(SIDE, 0.0))).id_salt("styles"));
        along(&mut row, "styles", |ui| {
            ui.add_space(SIDE - 8.0);
            for (n, s) in STYLES.iter().enumerate() {
                let (r, a) = ui.allocate_exact_size(vec2(60.0, 72.0), Sense::click());
                let on = n == self.look.style;
                let c = pos2(r.center().x, r.min.y + 26.0);
                let ([top, low], ink) = s.face();
                disc(ui, c, 20.0, col(top), col(low));
                ui.painter().circle_stroke(c, 20.0, Stroke::new(1.0, LINE));
                ui.painter().text(c, Align2::CENTER_CENTER, "Aa", font(15.0, 600), col(ink));
                if on {
                    ui.painter().circle_stroke(c, 24.0, Stroke::new(2.5, SEA));
                }
                let name = app.kit.w(&format!("s_{}", s.key)).replace('\u{200b}', "");
                ui.painter().text(pos2(c.x, r.max.y - 9.0), Align2::CENTER_CENTER, &name, font(12.0, if on { 600 } else { 500 }), if on { INK } else { SOFT });
                named(&a, &name);
                if a.clicked() {
                    self.look.style = n;
                    // a colour that was chosen for another card may not be seen on this one
                    self.look.accent = None;
                }
            }
            ui.add_space(SIDE - 8.0);
        });
    }

    fn all(&mut self, ui: &mut Ui, app: &mut App) {
        above(ui, "page", |ui| self.styles(ui, app));
        ui.add_space(8.0);
        let mut groups = vec![("", app.kit.w("all"))];
        let keys = GROUPS.map(|g| (g, format!("g_{g}")));
        let (want, plays) = (self.want, app.plays());
        let fits = move |r: &Ready| (want.is_empty() || r.sizes.contains(&want)) && (plays || !r.runs());
        groups.extend(keys.iter().filter(|(g, _)| ready::ALL.iter().any(|r| r.group == *g && fits(r))).map(|(g, w)| (*g, app.kit.w(w))));
        if let Some(k) = above(ui, "page", |ui| app.kit.chips_wide(ui, "groups", &groups, self.group, SIDE)) {
            self.group = GROUPS.into_iter().find(|g| *g == k).unwrap_or("");
        }
        ui.add_space(14.0);
        let list: Vec<&'static Ready> = ready::ALL.iter().filter(|r| (self.group.is_empty() || r.group == self.group) && fits(r)).collect();
        app.scrolled(ui, |app, ui| {
            if self.id != 0 && app.kit.row(ui, "library", app.kit.w("own_designs"), INK, "next") {
                self.step = Step::Mine;
            }
            let w = (ui.available_width() - 12.0) / 2.0;
            for row in list.chunks(2) {
                let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), w + 34.0), Sense::hover());
                if !ui.is_rect_visible(r) {
                    continue;
                }
                for (j, k) in row.iter().enumerate() {
                    let q = Rect::from_min_size(r.min + vec2((w + 12.0) * j as f32, 0.0), vec2(w, w));
                    let a = ui.interact(q, id(("ready", k.key)), Sense::click());
                    let name = app.kit.w(&format!("r_{}", k.key)).to_string();
                    named(&a, &name);
                    backdrop(ui, app, q, 20.0);
                    self.small(ui, app, k, q.shrink(12.0));
                    if a.is_pointer_button_down_on() {
                        ui.painter().rect_filled(q, radius(20.0), Color32::from_black_alpha(28));
                    }
                    let g = short(ui.painter(), &name, font(14.0, 500), INK, w);
                    ui.painter().galley(pos2(q.center().x - g.size().x / 2.0, q.max.y + 6.0), g, INK);
                    if a.clicked() {
                        self.choose(k.key);
                        self.step = Step::One;
                        if k.asks.iter().any(|a| matches!(*a, "app" | "apps")) {
                            app.search.clear();
                            app.cmd(json!({"do": "apps"}));
                            // an icon is nothing without an app
                            if k.key == "icon" && self.own.apps.is_empty() {
                                self.asked = true;
                                self.step = Step::Apps;
                            }
                        }
                    }
                }
            }
        });
    }
    /// A small picture of one of them in the middle of `r`.
    fn small(&mut self, ui: &Ui, app: &mut App, k: &'static Ready, r: Rect) {
        let size = self.size_for(k);
        let d = self.doc(k, size);
        let q = whole(r, d.doc.w, d.doc.h, if k.key == "icon" || size == "icon" { 0.62 } else { 1.0 });
        let dots = ((q.width() * app.density) as u32, (q.height() * app.density) as u32);
        let dir = table(app.files());
        if let Some((t, _)) = app.thumbs.get(&format!("ready:{}", k.key), d.stamp, || From::Doc(Box::new((d.doc.clone(), dir, dots)))) {
            ui.painter().add(egui::epaint::RectShape::filled(q, 0.0, WHITE).with_texture(t, Rect::from_min_max(egui::Pos2::ZERO, pos2(1.0, 1.0))));
        }
    }

    /// How many apps there is room for.
    fn many(&self) -> usize {
        if self.which.asks.contains(&"app") { 1 } else { ready::places(self.size) }
    }

    /// One of them: large on the wallpaper, below it everything that can be changed. False: done.
    fn one(&mut self, ui: &mut Ui, app: &mut App, body: Rect) -> bool {
        let full = ui.available_width();
        let tall = matches!(self.size, "big" | "tall");
        let high = (body.height() * if tall { 0.42 } else { 0.3 }).min(full * 0.94);
        let (r, _) = ui.allocate_exact_size(vec2(full, high), Sense::hover());
        backdrop(ui, app, r, 24.0);
        let (which, size) = (self.which, self.size);
        let d = self.doc(which, size);
        let (doc, speaks) = (d.doc.clone(), d.speaks);
        // as large as on the home screen when there is room: a cell of it is about 96 dp wide
        let real = app.size.0 as f32 / app.density / 1080.0;
        let q = whole(r.shrink(14.0), doc.w, doc.h, 1.0);
        let q = Rect::from_center_size(q.center(), q.size() * (doc.w * real / q.width()).min(1.0));
        app.play(ui, q, "ready", NEW, 0.0, Some(&doc));
        if size == "icon" {
            // icons have their app's name under them
            let label = self.own.apps.first().map(|a| a.1.clone()).unwrap_or_default();
            ui.painter().text(pos2(q.center().x, q.max.y + 2.0), Align2::CENTER_CENTER, label, font(12.0, 500), WHITE);
        }

        let foot = Rect::from_min_max(pos2(body.min.x, body.max.y - 72.0), body.max);
        let page = Rect::from_min_max(pos2(body.min.x + SIDE, r.max.y), pos2(body.max.x - SIDE, foot.min.y));
        ui.scope_builder(egui::UiBuilder::new().max_rect(page).id_salt(("options", self.top)), |ui| {
            ui.set_clip_rect(page.expand2(vec2(SIDE, 0.0)));
            app.scrolled(ui, |app, ui| self.options(ui, app, speaks, !doc.layers.iter().any(|l| !l.tap.is_empty())));
        });

        ui.painter().rect_filled(foot, 0.0, WHITE);
        ui.painter().line_segment([foot.left_top(), foot.right_top()], Stroke::new(1.0, LINE));
        let mut stay = true;
        ui.scope_builder(egui::UiBuilder::new().max_rect(foot.shrink2(vec2(SIDE, 12.0))).id_salt("foot"), |ui| {
            ui.horizontal(|ui| {
                let side = 112.0;
                let word = if self.change {
                    "save_look"
                } else if self.id != 0 {
                    "use_here"
                } else {
                    "put"
                };
                if app.kit.pill(ui, app.kit.w(word), "check", true, if self.id == 0 { full - side - 10.0 } else { full }) {
                    stay = !self.put(app);
                }
                if self.id == 0 {
                    ui.add_space(10.0);
                    if app.kit.pill(ui, app.kit.w("edit_short"), "brush", false, side)
                        && let Some(id) = self.keep(app)
                    {
                        app.open(&id);
                        stay = false;
                    }
                }
            });
        });
        stay
    }

    fn options(&mut self, ui: &mut Ui, app: &mut App, speaks: bool, whole: bool) {
        let full = ui.available_width();
        let asks = self.which.asks;
        let head = |ui: &mut Ui, app: &App, k: &str| {
            ui.add_space(18.0);
            app.kit.say(ui, app.kit.w(k), 15.0, 600, INK);
            ui.add_space(8.0);
        };
        if self.which.sizes.len() > 1 && self.id == 0 && !self.change {
            head(ui, app, "size");
            let all: Vec<(&str, String)> = self
                .which
                .sizes
                .iter()
                .map(|s| {
                    let q = store::SIZES.iter().find(|q| q.0 == *s).copied().unwrap_or_default();
                    (*s, format!("{} × {}", q.2, q.3))
                })
                .collect();
            let all: Vec<(&str, &str)> = all.iter().map(|(a, b)| (*a, b.as_str())).collect();
            if let Some(s) = app.kit.choices(ui, &all, self.size) {
                self.size = size_of(&s);
            }
        }
        if self.which.key == "plan" && !app.phone.calendar {
            ui.add_space(18.0);
            app.calendar_card(ui);
        }
        if self.which.key == "icon" && !self.change {
            ui.add_space(8.0);
            if app.kit.row(ui, "library", app.kit.w("own_designs"), INK, "next") {
                self.step = Step::Mine;
            }
        }
        if self.which.key != "scene" && self.which.key != "photo" {
            head(ui, app, "style");
            self.styles(ui, app);
        }

        // what the user puts in
        for a in asks {
            match *a {
                "title" => {
                    let note = self.which.key == "note";
                    head(ui, app, if note { "your_text" } else { "until_what" });
                    let now = self.own.title.clone();
                    if field(ui, app, &now, app.kit.w("write_here"), if note { 3 } else { 1 }) {
                        self.typing = true;
                        app.cmd(json!({"do": "type", "text": now, "one": !note, "all": true}));
                    }
                }
                "date" => {
                    head(ui, app, "until_when");
                    if let Some(d) = calendar(ui, app, self.own.date) {
                        self.own.date = d;
                    }
                }
                "places" => {
                    head(ui, app, "cities");
                    let n = if self.size == "small" { 2 } else { 3 };
                    self.own.places.resize(3, 0);
                    for i in 0..n {
                        let p = &PLACES[self.own.places[i].min(PLACES.len() - 1)];
                        if app.kit.row(ui, "globe", if app.kit.thai { p.2 } else { p.1 }, INK, "next") {
                            app.search.clear();
                            self.step = Step::Place(i);
                        }
                    }
                }
                "app" | "apps" => {
                    head(ui, app, if *a == "app" { "which_app" } else { "which_apps" });
                    let names: Vec<&str> = self.own.apps.iter().take(self.many()).map(|a| a.1.as_str()).collect();
                    let t = if names.is_empty() { app.kit.w("choose").to_string() } else { names.join(", ") };
                    if app.kit.row(ui, "app", &t, INK, "next") {
                        app.search.clear();
                        app.cmd(json!({"do": "apps"}));
                        self.step = Step::Apps;
                    }
                    if *a == "apps" {
                        if app.kit.switch(ui, app.kit.w("own_icons"), self.own.real) {
                            self.own.real = !self.own.real;
                            self.own_pictures(app);
                        }
                        if self.size != "small" && app.kit.switch(ui, app.kit.w("names_under"), self.own.names) {
                            self.own.names = !self.own.names;
                        }
                    }
                }
                "glyph" => self.glyphs(ui, app),
                "photo" => {
                    head(ui, app, "picture");
                    if app.kit.pill(ui, app.kit.w("choose_photo"), "picture", false, full) {
                        app.ask_for("ready", "image", false);
                    }
                }
                "scene" => {
                    head(ui, app, "l_scene");
                    let all = [("town", app.kit.w("town")), ("winter", app.kit.w("winter"))];
                    if let Some(k) = app.kit.segments(ui, &all, self.own.scene, full) {
                        self.own.scene = if k == "winter" { "winter" } else { "town" };
                    }
                }
                "hand" => {
                    ui.add_space(12.0);
                    if app.kit.switch(ui, app.kit.w("second_hand"), self.own.hand) {
                        self.own.hand = !self.own.hand;
                    }
                }
                "hours" => {
                    head(ui, app, "l_time");
                    let all = [("24", app.kit.w("hours24")), ("12", app.kit.w("hours12"))];
                    if let Some(k) = app.kit.segments(ui, &all, if self.own.twelve { "12" } else { "24" }, full) {
                        self.own.twelve = k == "12";
                    }
                }
                _ => {}
            }
        }

        if self.which.key != "scene" && self.which.key != "photo" {
            head(ui, app, "accent");
            self.accents(ui, app);
        }
        if self.which.key != "icon" {
            head(ui, app, "font");
            if let Some(f) = app.fonts_row(ui, if self.look.thai { "กขค 12" } else { "Aa 12" }, &self.look.font) {
                self.look.font = f;
            }
        }
        if STYLES[self.look.style].key != "clear" || matches!(self.which.key, "scene" | "photo" | "search" | "shelf") {
            ui.add_space(14.0);
            app.kit.slider(ui, app.kit.w("corner"), &mut self.look.round, 0.0, 1.0, |v| format!("{}%", (v * 100.0).round()));
        }
        if speaks {
            head(ui, app, "widget_words");
            if let Some(k) = app.kit.segments(ui, &[("en", "English"), ("th", "ไทย")], if self.look.thai { "th" } else { "en" }, full) {
                self.look.thai = k == "th";
            }
        }
        if whole && self.which.key != "icon" {
            head(ui, app, "when_tapped");
            let name = self.tap.strip_prefix("app:").map(|p| app.apps.iter().find(|a| a.pkg == p).map_or(p.to_string(), |a| a.label.clone()));
            if app.kit.row(ui, "app", &name.unwrap_or(app.kit.w("tap_usual").to_string()), INK, "next") {
                app.search.clear();
                app.cmd(json!({"do": "apps"}));
                self.step = Step::Tap;
            }
        }
    }

    /// The colour that stands out: the look's own, a ready one, or any.
    fn accents(&mut self, ui: &mut Ui, app: &App) {
        let style = &STYLES[self.look.style];
        let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 46.0), Sense::hover());
        let mut row = ui.new_child(egui::UiBuilder::new().max_rect(r.expand2(vec2(SIDE, 0.0))).id_salt("accents"));
        along(&mut row, "accents", |ui| {
            ui.add_space(SIDE - 4.0);
            let all = [None].into_iter().chain(PALETTE.map(|c| Some(Ink::rgb(c))));
            for (n, c) in all.enumerate() {
                let (r, a) = ui.allocate_exact_size(vec2(44.0, 46.0), Sense::click());
                let m = r.center();
                ui.painter().circle_filled(m, 15.0, col(c.unwrap_or(style.accent())));
                ui.painter().circle_stroke(m, 15.0, Stroke::new(1.0, LINE));
                if self.look.accent == c {
                    ui.painter().circle_stroke(m, 19.0, Stroke::new(2.5, SEA));
                }
                if c.is_none() {
                    // a small bow says: as it was
                    ui.painter().circle_filled(m + vec2(11.0, 11.0), 8.0, WHITE);
                    app.kit.icon(ui.painter(), "loop", m + vec2(11.0, 11.0), 12.0, SOFT);
                }
                named(&a, &if n == 0 { app.kit.w("reset").to_string() } else { c.unwrap().hex() });
                if a.clicked() {
                    self.look.accent = c;
                }
            }
            let (r, a) = ui.allocate_exact_size(vec2(44.0, 46.0), Sense::click());
            ui.painter().circle_filled(r.center(), 15.0, BACK);
            app.kit.icon(ui.painter(), if self.colours { "minus" } else { "plus" }, r.center(), 18.0, INK);
            named(&a, app.kit.w("any_colour"));
            if a.clicked() {
                self.colours = !self.colours;
            }
            ui.add_space(SIDE - 4.0);
        });
        if self.colours {
            let mut c = self.look.accent.unwrap_or(style.accent());
            if app.kit.colours(ui, &mut c, false) != Did::Nothing {
                self.look.accent = Some(c);
            }
        }
    }

    /// The drawing on an icon.
    fn glyphs(&mut self, ui: &mut Ui, app: &App) {
        ui.add_space(18.0);
        app.kit.say(ui, app.kit.w("drawing"), 15.0, 600, INK);
        ui.add_space(8.0);
        let full = ui.available_width();
        let suits = self.own.apps.first().and_then(|a| words::glyph_for(&a.0));
        let now = if self.own.glyph.is_empty() { suits.unwrap_or("abc") } else { self.own.glyph.as_str() }.to_string();
        let mut all: Vec<&'static str> = vec!["own", "abc"];
        all.extend(suits);
        all.extend(words::glyphs().filter(|g| Some(*g) != suits));
        let n = (full / 56.0).floor().max(1.0);
        let step = full / n;
        for row in all.chunks(n as usize) {
            let (r, _) = ui.allocate_exact_size(vec2(full, step), Sense::hover());
            if !ui.is_rect_visible(r) {
                continue;
            }
            for (i, g) in row.iter().enumerate() {
                let q = Rect::from_min_size(r.min + vec2(step * i as f32, 0.0), Vec2::splat(step)).shrink(4.0);
                let a = ui.interact(q, id(("glyph", *g)), Sense::click());
                let on = now == *g;
                ui.painter().rect_filled(q, radius(14.0), if on { FOAM } else { BACK });
                if on {
                    ui.painter().rect_stroke(q, radius(14.0), Stroke::new(2.0, SEA), StrokeKind::Inside);
                }
                match *g {
                    "own" => app.kit.icon(ui.painter(), "picture", q.center(), 24.0, SOFT),
                    "abc" => {
                        ui.painter().text(q.center(), Align2::CENTER_CENTER, "Ab", font(17.0, 600), INK);
                    }
                    g => app.kit.glyph(ui.painter(), g, q.center(), 26.0, INK),
                }
                named(&a, if *g == "own" { app.kit.w("own_icon") } else { g });
                if a.clicked() {
                    self.own.glyph = if Some(*g) == suits { String::new() } else { g.to_string() };
                    self.own_pictures(app);
                }
            }
        }
    }

    fn apps(&mut self, ui: &mut Ui, app: &mut App, body: Rect) {
        let many = self.many();
        self.own.apps.truncate(many.max(self.own.apps.len()));
        let marks: Vec<String> = self.own.apps.iter().take(many).map(|a| a.0.clone()).collect();
        let foot = Rect::from_min_max(pos2(body.min.x, body.max.y - 72.0), body.max);
        let mut hit = None;
        let page = Rect::from_min_max(ui.cursor().min, pos2(body.max.x - SIDE, if many > 1 { foot.min.y } else { body.max.y }));
        ui.scope_builder(egui::UiBuilder::new().max_rect(page).id_salt("list"), |ui| {
            ui.set_clip_rect(page.expand2(vec2(SIDE, 0.0)));
            hit = app.app_list(ui, &marks, many > 1, None);
        });
        if let Some(a) = hit {
            let one = (a.pkg.clone(), a.label.clone());
            if many == 1 {
                self.own.apps = vec![one];
                self.own.glyph.clear();
                self.step = Step::One;
            } else if let Some(n) = self.own.apps.iter().position(|x| x.0 == a.pkg) {
                self.own.apps.remove(n);
            } else if self.own.apps.len() < many {
                self.own.apps.push(one);
            } else {
                app.tell("no_more_room");
            }
            self.own_pictures(app);
        }
        if many > 1 {
            ui.painter().rect_filled(foot, 0.0, WHITE);
            ui.painter().line_segment([foot.left_top(), foot.right_top()], Stroke::new(1.0, LINE));
            ui.scope_builder(egui::UiBuilder::new().max_rect(foot.shrink2(vec2(SIDE, 12.0))).id_salt("foot"), |ui| {
                let w = ui.available_width();
                if app.kit.pill(ui, app.kit.w("done"), "check", true, w) {
                    self.step = Step::One;
                }
            });
        }
    }
    fn tapped(&mut self, ui: &mut Ui, app: &mut App) {
        let marks: Vec<String> = self.tap.strip_prefix("app:").map(String::from).into_iter().collect();
        if let Some(a) = app.app_list(ui, &marks, false, Some("tap_usual")) {
            self.tap = if a.pkg.is_empty() { String::new() } else { format!("app:{}", a.pkg) };
            self.step = Step::One;
        }
    }
    fn places(&mut self, ui: &mut Ui, app: &mut App, which: usize) {
        app.search_field(ui);
        ui.add_space(8.0);
        let want = app.search.trim().to_lowercase();
        app.scrolled(ui, |app, ui| {
            for (n, p) in PLACES.iter().enumerate() {
                if !want.is_empty() && ![p.0, p.1, p.2].iter().any(|t| t.to_lowercase().contains(&want)) {
                    continue;
                }
                let on = self.own.places.get(which) == Some(&n);
                if app.kit.row(ui, "globe", if app.kit.thai { p.2 } else { p.1 }, if on { SEA } else { INK }, if on { "check" } else { "" }) {
                    self.own.places[which] = n;
                    self.step = Step::One;
                }
            }
        });
    }

    /// Designs from the library instead of the ready-made ones.
    fn mine(&mut self, ui: &mut Ui, app: &mut App) -> bool {
        let icon = self.which.key == "icon" && self.from == Step::One || self.want == "icon";
        let mut list: Vec<Item> = app.items.iter().filter(|i| crate::app::fits(i, if icon { "icon" } else { "widget" })).cloned().collect();
        // the ones that have the widget's own shape come first
        list.sort_by_key(|i| !self.want.is_empty() && store::nearest(i.w, i.h, &i.kind) != self.want);
        let marks: Vec<String> = app.st.widgets.get(&self.id).map(|w| w.project.clone()).into_iter().collect();
        let mut hit = None;
        app.scrolled(ui, |app, ui| {
            if list.is_empty() {
                app.kit.say(ui, app.kit.w("empty"), 15.0, 500, SOFT);
            }
            hit = app.grid(ui, &list, if icon { 3 } else { 2 }, Some(&marks));
        });
        let Some(p) = hit else { return true };
        let a = self.own.apps.first().filter(|_| icon).map(|a| Other { pkg: a.0.clone(), label: a.1.clone(), icon: 0 }).unwrap_or_default();
        if self.id == 0 {
            app.cmd(json!({"do": "pin", "kind": "icon", "project": p, "app": a.pkg, "label": a.label}));
        } else {
            setup::give(app, self.id, &p, &a);
            self.id = 0;
        }
        false
    }

    // -------------------------------------------------------------------------------------------- into the library

    /// Writes the design down together with its files. Gives its number.
    fn keep(&mut self, app: &mut App) -> Option<String> {
        let mut d = self.which.make(self.size, &self.look, &self.own);
        d.made = Made { key: self.which.key.into(), size: self.size.into(), look: self.look.clone(), own: self.own.clone() }.text();
        if !self.tap.is_empty() {
            d.tap = self.tap.clone();
        }
        match self.which.key {
            "icon" => d.name = self.own.apps.first().map(|a| a.1.clone()).unwrap_or(d.name),
            "count" | "note" if !self.own.title.trim().is_empty() => d.name = self.own.title.trim().lines().next().unwrap_or_default().chars().take(40).collect(),
            _ => {}
        }
        // one that is on a home screen already stays as it is, unless just that is wanted
        let free = !app.st.widgets.values().any(|w| w.project == self.design);
        let over = store::has(app.files(), &self.design) && (self.change || free);
        let files = app.files().to_path_buf();
        let id = if over { self.design.clone() } else { store::new_id() };
        let made = (|| {
            if !over {
                store::room(&files)?;
            }
            let to = store::dir(&files, &id).join("assets");
            std::fs::create_dir_all(&to).map_err(|_| "no_room")?;
            for f in d.files() {
                if f == "shark.glb" {
                    store::shark(&files, &id)?;
                } else {
                    std::fs::copy(table(&files).join("assets").join(f), to.join(f)).map_err(|e| log::warn!("{f}: {e}")).ok();
                }
            }
            store::save(&files, &id, &d)
        })();
        if let Err(e) = made {
            if !over {
                store::delete(&files, &id);
            }
            app.tell(if e == "too_many" { "too_many" } else { "no_room" });
            return None;
        }
        store::tidy(&files, &id, &d);
        self.design = id.clone();
        let look = Made { look: self.look.clone(), ..Default::default() }.text();
        app.change(|s| {
            s.notes.insert("look".into(), look);
        });
        app.refresh();
        Some(id)
    }
    /// The main button. True: this page has done its work.
    fn put(&mut self, app: &mut App) -> bool {
        if self.which.key == "icon" && self.own.apps.is_empty() && self.id == 0 {
            app.search.clear();
            self.step = Step::Apps;
            return false;
        }
        let Some(id) = self.keep(app) else { return false };
        let (pkg, label) = self.own.apps.first().filter(|_| self.which.key == "icon").cloned().unwrap_or_default();
        if self.change {
            app.cmd(json!({"do": "saved", "id": id}));
            app.tell("saved_look");
            return true;
        }
        if self.id != 0 {
            setup::give(app, self.id, &id, &Other { pkg, label, icon: 0 });
            self.id = 0;
            return true;
        }
        app.cmd(json!({"do": "pin", "kind": self.size, "project": id, "app": pkg, "label": label}));
        false
    }
}

// ------------------------------------------------------------------------------------------------ pieces

/// As large as it can be in `r` without being cut; `k` makes it smaller.
fn whole(r: Rect, w: f32, h: f32, k: f32) -> Rect {
    let f = (r.width() / w).min(r.height() / h) * k;
    Rect::from_center_size(r.center(), vec2(w, h) * f)
}
/// The user's own wallpaper, so that one sees how a widget looks on it.
fn backdrop(ui: &Ui, app: &mut App, r: Rect, round: f32) {
    let paper = Paper::wanted(app.files(), false, app.clock()).and_then(|p| app.item(&p));
    ui.painter().rect_filled(r, radius(round), Color32::from_rgb(0x9f, 0xc4, 0xdc));
    if let Some(i) = paper {
        app.thumb(ui, r, &i, round, true);
    }
    ui.painter().rect_stroke(r, radius(round), Stroke::new(1.0, LINE), StrokeKind::Inside);
}
/// A round field with one colour above and one below.
fn disc(ui: &Ui, c: egui::Pos2, r: f32, top: Color32, low: Color32) {
    if top == low {
        ui.painter().circle_filled(c, r, top);
        return;
    }
    let mut m = egui::Mesh::default();
    let n = 40;
    m.colored_vertex(c, top.lerp_to_gamma(low, 0.5));
    for i in 0..=n {
        let a = i as f32 / n as f32 * std::f32::consts::TAU;
        let v = vec2(a.sin(), -a.cos());
        m.colored_vertex(c + v * r, top.lerp_to_gamma(low, (v.y + 1.0) / 2.0));
        if i > 0 {
            m.add_triangle(0, i, i + 1);
        }
    }
    ui.painter().add(Shape::mesh(m));
}
/// A box with what was typed; a tap opens the keyboard.
fn field(ui: &mut Ui, app: &App, text: &str, hint: &str, rows: usize) -> bool {
    let w = ui.available_width();
    let empty = text.trim().is_empty();
    let t = app.kit.fit(ui, if empty { hint } else { text }, &font(15.5, 500), w - 36.0);
    let shown: Vec<&str> = t.lines().take(rows).collect();
    let g = ui.painter().layout_no_wrap(shown.join("\n"), font(15.5, 500), if empty { SOFT } else { INK });
    let (r, a) = ui.allocate_exact_size(vec2(w, g.size().y.max(20.0) + 28.0), Sense::click());
    ui.painter().rect_filled(r, radius(16.0), if a.is_pointer_button_down_on() { LINE } else { BACK });
    ui.painter().with_clip_rect(r.shrink(6.0)).galley(pos2(r.min.x + 18.0, r.center().y - g.size().y / 2.0), g, INK);
    named(&a, hint);
    a.clicked()
}

/// One month to choose a day from.
fn calendar(ui: &mut Ui, app: &App, day: (i32, i32, i32)) -> Option<(i32, i32, i32)> {
    let keep = ui.scope_id().with("month");
    let (mut y, mut m): (i32, i32) = ui.data(|d| d.get_temp(keep)).unwrap_or((day.0, day.1));
    let full = ui.available_width();
    let thai = app.kit.thai;
    let mut hit = None;
    card(ui, 12.0, |ui| {
        let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 44.0), Sense::hover());
        let there = live::Now { y, mo: m, d: 1, ..Default::default() };
        let t = live::time(if thai { "MMMM BBBB" } else { "MMMM yyyy" }, &there, thai);
        ui.painter().text(r.center(), Align2::CENTER_CENTER, t, font(16.0, 600), INK);
        let step = |v: i32| {
            let n = y * 12 + m - 1 + v;
            (n.div_euclid(12), n.rem_euclid(12) + 1)
        };
        let mut to = None;
        for (x, by, icon, w) in [
            (20.0, -12, "back2", "year_back"),
            (62.0, -1, "back", "month_back"),
            (r.width() - 62.0, 1, "next", "month_next"),
            (r.width() - 20.0, 12, "next2", "year_next"),
        ] {
            if app.kit.tap(ui, pos2(r.min.x + x, r.center().y), icon, 20.0, SOFT, app.kit.w(w)) {
                to = Some(step(by));
            }
        }
        if let Some(t) = to {
            (y, m) = t;
        }
        let w = ui.available_width() / 7.0;
        let first = live::days(y, m, 1);
        let start = live::facts().monday as usize;
        let (r, _) = ui.allocate_exact_size(vec2(w * 7.0, 24.0), Sense::hover());
        for i in 0..7 {
            let t = live::day_letter(i + start, thai);
            ui.painter().text(pos2(r.min.x + w * (i as f32 + 0.5), r.center().y), Align2::CENTER_CENTER, t, font(12.5, 500), SOFT);
        }
        let lead = ((first + 4).rem_euclid(7) - start as i64).rem_euclid(7);
        let many = live::days(y + m / 12, m % 12 + 1, 1) - first;
        let today = live::facts().now.days();
        for row in 0..(lead + many + 6) / 7 {
            let (r, _) = ui.allocate_exact_size(vec2(w * 7.0, 40.0), Sense::hover());
            for i in 0..7 {
                let d = row * 7 + i - lead + 1;
                if !(1..=many).contains(&d) {
                    continue;
                }
                let c = pos2(r.min.x + w * (i as f32 + 0.5), r.center().y);
                let a = ui.interact(Rect::from_center_size(c, vec2(w, 40.0)), id(("day", y, m, d)), Sense::click());
                let on = (y, m, d as i32) == day;
                if on {
                    ui.painter().circle_filled(c, 17.0, SEA);
                } else if first + d - 1 == today {
                    ui.painter().circle_stroke(c, 17.0, Stroke::new(1.5, SEA));
                }
                ui.painter().text(c, Align2::CENTER_CENTER, d, font(15.0, 500), if on { WHITE } else { INK });
                named(&a, &format!("{d}"));
                if a.clicked() {
                    hit = Some((y, m, d as i32));
                }
            }
        }
    });
    let _ = full;
    ui.data_mut(|d| d.insert_temp(keep, (y, m)));
    hit
}

impl App {
    /// Opens the page with the ready-made widgets.
    pub fn gallery(&mut self) {
        self.sheets.clear();
        self.gallery = Some(Gallery::new(self));
    }

    /// Where one types to find something in a list.
    pub(crate) fn search_field(&mut self, ui: &mut Ui) {
        let (r, a) = ui.allocate_exact_size(vec2(ui.available_width(), 46.0), Sense::click());
        ui.painter().rect_filled(r, radius(23.0), BACK);
        self.kit.icon(ui.painter(), "search", pos2(r.min.x + 24.0, r.center().y), 20.0, SOFT);
        let empty = self.search.is_empty();
        let t = if empty { self.kit.w("search").to_string() } else { self.search.clone() };
        ui.painter().text(pos2(r.min.x + 44.0, r.center().y), Align2::LEFT_CENTER, t.replace('\u{200b}', ""), font(15.0, 500), if empty { SOFT } else { INK });
        named(&a, self.kit.w("search"));
        if a.clicked() {
            let t = self.search.clone();
            self.cmd(json!({"do": "type", "text": t, "one": true, "all": true}));
        }
    }
    /// The apps of this phone. `none`: the words of a line at the top that chooses no app. Gives the one that was tapped.
    pub(crate) fn app_list(&mut self, ui: &mut Ui, marks: &[String], many: bool, none: Option<&str>) -> Option<Other> {
        self.search_field(ui);
        ui.add_space(8.0);
        let full = ui.available_width();
        let want = self.search.trim().to_lowercase();
        let mut list: Vec<Other> = self.apps.iter().filter(|a| want.is_empty() || a.label.to_lowercase().contains(&want)).cloned().collect();
        if many {
            // the chosen ones first, in their order
            list.sort_by_key(|a| marks.iter().position(|m| *m == a.pkg).unwrap_or(usize::MAX));
        }
        let mut hit: Option<Other> = None;
        self.scrolled(ui, |app, ui| {
            if let Some(k) = none.filter(|_| want.is_empty())
                && app.kit.row(ui, "app", app.kit.w(k), INK, if marks.is_empty() { "check" } else { "" })
            {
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
                let n = marks.iter().position(|m| *m == a.pkg);
                let c = pos2(r.max.x - 16.0, r.center().y);
                if many {
                    ui.painter().circle_filled(c, 12.0, if n.is_some() { SEA } else { WHITE });
                    ui.painter().circle_stroke(c, 12.0, Stroke::new(1.5, if n.is_some() { SEA } else { LINE }));
                    if let Some(n) = n {
                        ui.painter().text(c, Align2::CENTER_CENTER, n + 1, font(12.5, 600), WHITE);
                    }
                } else if n.is_some() {
                    app.kit.icon(ui.painter(), "check", c, 20.0, SEA);
                }
                named(&x, &a.label);
                if x.clicked() {
                    hit = Some(a);
                }
            }
        });
        hit
    }

    /// The letters `sample` in every font. Gives the one that was tapped.
    pub(crate) fn fonts_row(&mut self, ui: &mut Ui, sample: &str, now: &str) -> Option<String> {
        let mut hit = None;
        let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 74.0), Sense::hover());
        let mut row = ui.new_child(egui::UiBuilder::new().max_rect(r.expand2(vec2(SIDE, 0.0))).id_salt("fonts"));
        let names = crate::fonts::names();
        along(&mut row, "fonts", |ui| {
            ui.add_space(SIDE);
            for n in names {
                let on = n == now || (now.is_empty() && n == "Anuphan");
                let (r, a) = ui.allocate_exact_size(vec2(96.0, 74.0), Sense::click());
                ui.add_space(8.0);
                if !ui.is_rect_visible(r) {
                    continue;
                }
                let q = r.with_max_y(r.min.y + 52.0);
                ui.painter().rect_filled(q, radius(14.0), if on { FOAM } else { BACK });
                if on {
                    ui.painter().rect_stroke(q, radius(14.0), Stroke::new(2.0, SEA), StrokeKind::Inside);
                }
                let doc = || {
                    let mut d = Doc::new("", "widget", 240.0, 110.0);
                    d.bg = vec![Ink::CLEAR];
                    let mut l = Layer::new(1, "text", "", 120.0, 55.0, 240.0, 110.0);
                    (l.text, l.font, l.size, l.weight, l.fill) = (sample.to_string(), n.clone(), 62.0, 600, Ink::rgb(0x10151c));
                    let w = raster::text_size(&l, &l.text).0;
                    l.size *= (216.0 / w.max(1.0)).min(1.0);
                    d.layers.push(l);
                    d
                };
                let s = whole(q, 240.0, 110.0, 1.0);
                let dots = ((s.width() * self.density) as u32, (s.height() * self.density) as u32);
                let dir = table(&self.files);
                if let Some((t, _)) = self.thumbs.get(&format!("font:{n}:{sample}"), 1, || From::Doc(Box::new((doc(), dir, dots)))) {
                    ui.painter().add(egui::epaint::RectShape::filled(s, 0.0, WHITE).with_texture(t, Rect::from_min_max(egui::Pos2::ZERO, pos2(1.0, 1.0))));
                }
                let g = short(ui.painter(), &n, font(11.5, 500), if on { INK } else { SOFT }, 94.0);
                ui.painter().galley(pos2(r.center().x - g.size().x / 2.0, q.max.y + 4.0), g, INK);
                named(&a, &n);
                if a.clicked() {
                    hit = Some(if n == "Anuphan" { String::new() } else { n });
                }
            }
            ui.add_space(SIDE - 8.0);
        });
        hit
    }
}
