//! The pages below the tools: everything that can be changed about the tool in hand or about what is chosen.

use super::*;
use crate::{app::From, gpu::MIXES, lottie, svg};

/// Shapes of the box that a picture fills, width by height. 0: like the picture itself; -1: like the page.
const BOXES: [(&str, f32); 7] = [("as_it_is", 0.0), ("1:1", 1.0), ("4:3", 4.0 / 3.0), ("3:4", 0.75), ("16:9", 16.0 / 9.0), ("9:16", 9.0 / 16.0), ("cover_page", -1.0)];

fn pct(v: f32) -> String {
    format!("{}%", (v * 100.0).round())
}
fn whole(v: f32) -> String {
    format!("{}", v.round())
}
/// Sizes that matter more when they are small are chosen by their root.
fn squared(v: f32) -> String {
    whole(v * v)
}

impl Editor {
    fn scroll(&mut self, ui: &mut Ui, f: impl FnOnce(&mut Self, &mut Ui)) {
        let key = format!("{}{:?}{:?}{:?}", self.tab, self.sel, self.band, self.tool);
        down(ui, &key, |ui| {
            f(self, ui);
            ui.add_space(12.0);
        });
    }
    /// A line whose changes make keyframes while animating.
    pub(super) fn dial(&mut self, ui: &mut Ui, k: &Kit, word: &str, prop: &str, lo: f32, hi: f32, unit: &str) {
        let here = self.t;
        let Some(l) = self.one() else { return };
        let mut v = l.val(prop, here);
        if unit == "°" && hi > 90.0 && lo < -90.0 {
            v = (v + 180.0).rem_euclid(360.0) - 180.0;
            if v == -180.0 {
                v = 180.0;
            }
        }
        let d = k.slider(ui, k.w(word), &mut v, lo, hi, |v| match unit {
            "%" => pct(v),
            u => format!("{}{u}", v.round()),
        });
        if d.new() {
            self.set(prop, v);
        }
        if d == Did::Done {
            self.commit();
        }
    }
    /// A line for something that has no keyframes.
    fn line(&mut self, ui: &mut Ui, k: &Kit, word: &str, (mut v, lo, hi): (f32, f32, f32), show: fn(f32) -> String, put: impl FnOnce(&mut Layer, f32)) {
        let old = v;
        let d = k.slider(ui, k.w(word), &mut v, lo, hi, show);
        if d.new()
            && v != old
            && let Some(l) = self.layer()
        {
            put(l, v);
        }
        if d == Did::Done {
            self.commit();
        }
    }

    // -------------------------------------------------------------------------------------------- colours

    pub(super) fn colour_of(&self, s: Slot) -> Ink {
        let l = self.one();
        match s {
            Slot::Ink => self.ink,
            Slot::Fill => l.map_or(Ink::CLEAR, |l| l.ink(true, self.t)),
            Slot::Line => l.map_or(Ink::CLEAR, |l| l.ink(false, self.t)),
            Slot::Fill2 => l.map_or(Ink::CLEAR, |l| l.fill2),
            Slot::Shade => l.and_then(|l| l.shadow).map_or(Ink::CLEAR, |s| s.c),
            Slot::Back(i) => self.doc.bg.get(i).copied().unwrap_or(Ink::WHITE),
            Slot::Mat => l.map_or(Ink::WHITE, |l| {
                let own = l.model.as_ref().and_then(|m| m.mats.get(&self.mat)).and_then(|p| p.c);
                let first = self.model_of(l).and_then(|m| m.mats.iter().find(|m| m.name == self.mat).map(|m| m.base));
                let to = |v: f32| (if v <= 0.0031308 { v * 12.92 } else { 1.055 * v.powf(1.0 / 2.4) - 0.055 } * 255.0).round() as u8;
                own.or(first.map(|b| Ink(to(b[0]), to(b[1]), to(b[2]), 255))).unwrap_or(Ink::WHITE)
            }),
        }
    }
    pub(super) fn give(&mut self, s: Slot, c: Ink) {
        let (here, animate, mat) = (self.t, self.animate, self.mat.clone());
        match s {
            Slot::Ink => self.ink = c,
            Slot::Back(i) => {
                if let Some(b) = self.doc.bg.get_mut(i) {
                    *b = c;
                }
            }
            _ => {
                let Some(l) = self.layer() else { return };
                match s {
                    Slot::Fill => l.set_ink(true, here, c, animate),
                    Slot::Line => l.set_ink(false, here, c, animate),
                    Slot::Fill2 => l.fill2 = c,
                    Slot::Shade => {
                        if let Some(s) = &mut l.shadow {
                            s.c = c;
                        }
                    }
                    _ => {
                        if let Some(m) = &mut l.model {
                            m.mats.entry(mat).or_default().c = Some(c);
                        }
                    }
                }
            }
        }
    }
    pub(super) fn colour(&mut self, ui: &mut Ui, k: &Kit, s: Slot, clear: bool) -> Did {
        let mut c = self.colour_of(s);
        let d = ui.push_id(format!("{s:?}"), |ui| k.colours_and(ui, &mut c, clear, true)).inner;
        if d == Did::Pick {
            self.drop = if self.drop == Some(s) { None } else { Some(s) };
            self.play = None;
        } else if d.new() {
            self.drop = None;
            self.give(s, c);
        }
        if d == Did::Done {
            self.commit();
        }
        d
    }

    // -------------------------------------------------------------------------------------------- tools

    pub(super) fn options(&mut self, ui: &mut Ui, app: &mut App) {
        let k = app.kit.clone();
        if self.animate && matches!(self.tool, Tool::Brush | Tool::Rub | Tool::Fill) {
            self.cel_tools(ui, &k);
        }
        match self.tool {
            Tool::Move => {}
            _ => return self.scroll(ui, |e, ui| e.tool_page(ui, app, &k)),
        }
        if let Some(b) = self.band {
            return self.scroll(ui, |e, ui| e.band_page(ui, app, &k, b));
        }
        let Some(l) = self.one().cloned() else {
            return self.scroll(ui, |e, ui| e.back_page(ui, &k));
        };
        let line = l.shape == "line";
        let all: Vec<&str> = match (l.kind.as_str(), self.animate) {
            ("model", true) => vec!["place", "motions", "curve", "camera", "light", "parts"],
            ("model", false) => vec!["camera", "colour", "light", "pose", "parts", "place", "effects"],
            ("draw", true) => vec!["frames", "place", "motions", "curve"],
            ("shape" | "text", true) => vec!["place", "motions", "curve", "colour", "outline"],
            (_, true) => vec!["place", "motions", "curve"],
            ("shape", _) if line => vec!["place", "colour", "shape", "effects"],
            ("shape", _) => vec!["place", "colour", "outline", "shape", "effects"],
            ("text", _) => vec!["text", "place", "colour", "outline", "effects"],
            ("image" | "clip", _) => vec!["place", "picture", "effects"],
            ("svg" | "lottie", _) => vec!["place", "picture", "colour", "effects"],
            ("month" | "dots" | "moon", _) => vec!["place", "colour", "effects"],
            ("scene", _) if l.shape == "town" => vec!["place", "weather", "effects"],
            _ => vec!["place", "effects"],
        };
        if !all.contains(&self.tab.as_str()) {
            self.tab = if self.animate && l.kind != "draw" { "place" } else { all[0] }.into();
        }
        let tabs: Vec<(&str, &str)> = all.iter().map(|t| (*t, k.w(t))).collect();
        if let Some(t) = k.chips(ui, "tabs", &tabs, &self.tab) {
            (self.tab, self.pivot, self.drop) = (t, false, None);
        }
        ui.add_space(6.0);
        self.scroll(ui, |e, ui| e.tab_page(ui, app, &k, &l));
    }

    /// Small pictures of what can be chosen, with their names. Gives the number of the one that was tapped.
    fn samples(&self, ui: &mut Ui, app: &mut App, k: &Kit, all: &[(String, &str)], now: &str, most: usize, make: impl Fn(&str) -> Doc) -> Option<usize> {
        let mut hit = None;
        let step = ui.available_width() / most as f32;
        for (row, part) in all.chunks(most).enumerate() {
            let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 62.0), Sense::hover());
            for (i, (key, word)) in part.iter().enumerate() {
                let n = row * most + i;
                let c = Rect::from_min_size(r.min + vec2(step * i as f32, 0.0), vec2(step, 60.0)).shrink2(vec2(2.0, 0.0));
                let a = ui.interact(c, id(("sample", key, n)), Sense::click());
                let on = key.rsplit(':').next() == Some(now);
                if on || a.is_pointer_button_down_on() {
                    ui.painter().rect_filled(c, radius(14.0), if on { FOAM } else { BACK });
                }
                let d = make(key.rsplit(':').next().unwrap_or(""));
                let s = Rect::from_center_size(pos2(c.center().x, c.min.y + 23.0), vec2(d.w, d.h) * (34.0 / d.h).min((step - 8.0) / d.w));
                let dots = ((s.width() * app.density) as u32, (s.height() * app.density) as u32);
                if let Some((t, _)) = app.thumbs.get(key, 1, || From::Doc(Box::new((d, self.dir.clone(), dots)))) {
                    ui.painter().image(t, s, Rect::from_min_max(Pos2::ZERO, pos2(1.0, 1.0)), WHITE);
                }
                small_word(ui.painter(), k.w(word), pos2(c.center().x, c.min.y + 50.0), step - 2.0, if on { SEA } else { SOFT });
                named(&a, k.w(word));
                if a.clicked() {
                    hit = Some(n);
                }
            }
        }
        hit
    }
    fn shapes(&self, ui: &mut Ui, app: &mut App, k: &Kit, now: &str, pen: bool) -> Option<&'static str> {
        let names: Vec<&'static str> = raster::SHAPES.into_iter().chain(pen.then_some("pen")).collect();
        let all: Vec<(String, &str)> = names.iter().map(|s| (format!("shape:{s}"), *s)).collect();
        let hit = self.samples(ui, app, k, &all, now, 6, |s| {
            let mut d = Doc::new("", "widget", 100.0, 100.0);
            d.bg = vec![Ink::CLEAR];
            let sea = Ink::rgb(0x0068b0);
            let mut l = new_shape(if s == "pen" { "path" } else { s }, "", (50.0, 50.0), 84.0, sea);
            if s == "pen" {
                (l.d, l.fill, l.line, l.lw) = ("M.05 .85C.1 .2 .5 .1 .5 .5S.8 .95 .95 .15".into(), Ink::CLEAR, sea, 8.0);
            }
            d.layers.push(Layer { id: 1, ..l });
            d
        });
        hit.map(|n| names[n])
    }

    fn tool_page(&mut self, ui: &mut Ui, app: &mut App, k: &Kit) {
        let w = ui.available_width();
        match self.tool {
            Tool::Brush => {
                let all: Vec<(String, &str)> = raster::BRUSHES.iter().zip(BRUSH_WORDS).map(|(b, w)| (format!("brush:{b}"), w)).collect();
                let hit = self.samples(ui, app, k, &all, self.kind, 8, |b| {
                    let mut d = Doc::new("", "widget", 120.0, 90.0);
                    d.bg = vec![Ink::CLEAR];
                    let mut l = Layer::new(1, "draw", "", 60.0, 45.0, 120.0, 90.0);
                    let p = (0..=30).flat_map(|i| [16.0 + i as f32 * 2.93, 45.0 + (i as f32 * 0.21).sin() * -22.0 * (1.0 - i as f32 / 60.0)]).collect();
                    l.strokes.push(Line { c: Ink::rgb(0x0068b0), w: if b == "pixel" { 10.0 } else { 15.0 }, b: b.into(), p, ..Default::default() });
                    d.layers.push(l);
                    d
                });
                if let Some(n) = hit {
                    self.kind = raster::BRUSHES[n];
                }
                let hi = (self.doc.w * 0.35).max(60.0).sqrt();
                let mut v = self.width.sqrt();
                let d = k.slider(ui, k.w("size"), &mut v, 1.0, hi, squared);
                (self.width, self.ring) = (v * v, (d == Did::Moving).then_some(v * v));
                self.colour(ui, k, Slot::Ink, true);
                k.slider(ui, k.w("steady"), &mut self.steady, 0.0, 1.0, pct);
            }
            Tool::Rub => {
                let hi = (self.doc.w * 0.45).max(60.0).sqrt();
                let mut v = self.rub.sqrt();
                let d = k.slider(ui, k.w("size"), &mut v, 2.0, hi, squared);
                (self.rub, self.ring) = (v * v, (d == Did::Moving).then_some(v * v));
                ui.add_space(6.0);
                let all = [("", "b_"), ("air", "b_air"), ("pixel", "b_pixel")];
                if let Some(m) = k.segments(ui, &all.map(|(b, w)| (b, k.w(w))), self.rubs, w) {
                    self.rubs = all.iter().find(|a| a.0 == m).map_or("", |a| a.0);
                }
            }
            Tool::Fill => {
                self.colour(ui, k, Slot::Ink, true);
                k.slider(ui, k.w("alike"), &mut self.alike, 0.0, 1.0, pct);
                ui.add_space(6.0);
                if self.one().is_some_and(|l| l.kind == "draw")
                    && let Some(m) = k.segments(ui, &[("all", k.w("every_layer")), ("this", k.w("this_layer"))], if self.every { "all" } else { "this" }, w)
                {
                    self.every = m == "all";
                }
            }
            Tool::Shape => match self.shapes(ui, app, k, " ", true) {
                Some("pen") => self.start_pen(),
                Some(s) => {
                    let u = self.doc.w.min(self.doc.h) * 0.36;
                    self.add(new_shape(s, &plain(k, s), (self.doc.w / 2.0, self.doc.h / 2.0), u, self.ink));
                    (self.tool, self.tab) = (Tool::Move, "colour".into());
                    self.commit();
                }
                None => {}
            },
            Tool::Pen => self.pen_page(ui, k),
            Tool::Cut => {
                if k.pill(ui, k.w("cancel"), "close", false, w) {
                    self.tool = Tool::Move;
                    self.lasso.clear();
                }
            }
            Tool::Solid => {
                k.say(ui, k.w("blender_2"), 13.5, 400, SOFT);
                ui.add_space(12.0);
                let half = (w - 12.0) / 2.0;
                let (mut pick, mut shark) = (false, false);
                ui.horizontal(|ui| {
                    pick = k.pill(ui, k.w("bring_in"), "bring", true, half);
                    ui.add_space(12.0);
                    shark = k.pill(ui, "Shark", "cube", false, half);
                });
                if pick {
                    app.ask_for("layer:0", "model", false);
                }
                if shark {
                    let s = self.doc.w.min(self.doc.h);
                    let mut l = Layer::new(0, "model", "Shark", self.doc.w / 2.0, self.doc.h / 2.0, s, s);
                    l.model = Some(Model { src: "shark.glb".into(), ..Default::default() });
                    let _ = store::shark(app.files(), &self.id);
                    self.add(l);
                    self.tool = Tool::Move;
                    self.commit();
                }
            }
            Tool::Move => {}
        }
    }

    fn pen_page(&mut self, ui: &mut Ui, k: &Kit) {
        let node = self.node.and_then(|(n, i)| self.ways.get(n)?.nodes.get(i).copied());
        let shut = self.node.and_then(|(n, _)| self.ways.get(n)).or(self.ways.last()).is_some_and(|w| w.closed);
        let bent = node.is_some_and(|n| n.a != Vec2::ZERO || n.b != Vec2::ZERO);
        let all = [
            (if bent { "corner" } else { "bend" }, "point_round"),
            ("trash", "point_del"),
            if shut { ("line", "open_way") } else { ("oval", "close_way") },
            ("plus", "new_part"),
            ("check", "done"),
        ];
        match k.strip(ui, &all.map(|(i, w)| (i, k.w(w)))) {
            Some(0) => {
                if let Some((n, i)) = self.node.filter(|_| node.is_some()) {
                    pen::turn_round(&mut self.ways[n], i);
                    self.bend();
                    self.commit();
                }
            }
            Some(1) => self.drop_point(),
            Some(2) => {
                let n = self.node.map_or(self.ways.len().wrapping_sub(1), |n| n.0);
                if let Some(w) = self.ways.get_mut(n).filter(|w| w.nodes.len() > 2) {
                    w.closed ^= true;
                    self.adding = false;
                    self.bend();
                    self.commit();
                }
            }
            Some(3) => {
                if self.ways.last().is_none_or(|w| !w.nodes.is_empty()) {
                    self.ways.push(Way::default());
                }
                (self.node, self.adding) = (None, true);
            }
            Some(4) => {
                self.leave_pen();
                (self.tool, self.tab) = (Tool::Move, "shape".into());
                return;
            }
            _ => {}
        }
        if self.one().is_some() {
            self.line_width(ui, k);
            self.colour(ui, k, Slot::Line, true);
        } else {
            self.colour(ui, k, Slot::Ink, true);
        }
    }

    // -------------------------------------------------------------------------------------------- nothing or a folder is chosen

    fn back_page(&mut self, ui: &mut Ui, k: &Kit) {
        k.say(ui, k.w("move_hint"), 14.0, 400, SOFT);
        if self.animate {
            return;
        }
        ui.add_space(10.0);
        k.say(ui, k.w("background"), 15.0, 600, INK);
        ui.add_space(8.0);
        let bg = &self.doc.bg;
        let now = if bg.first().is_none_or(|c| c.3 == 0) {
            "clear"
        } else if bg.len() > 1 {
            "two_colours"
        } else {
            "one_colour"
        };
        let w = ui.available_width();
        if let Some(m) = k.segments(ui, &["one_colour", "two_colours", "clear"].map(|s| (s, k.w(s))), now, w) {
            let a = bg.first().copied().filter(|c| c.3 > 0).unwrap_or(Ink::WHITE);
            self.doc.bg = match m.as_str() {
                "clear" => vec![Ink::CLEAR],
                "two_colours" => vec![a, Ink::rgb(0x9bd3ee)],
                _ => vec![a],
            };
            self.commit();
        }
        if now == "clear" {
            return;
        }
        ui.add_space(6.0);
        let mut which = 0;
        if now == "two_colours" {
            which = self.second.min(1);
            ui.add_space(4.0);
            if let Some(m) = k.segments(ui, &[("0", k.w("colour_top")), ("1", k.w("colour_bottom"))], if which == 0 { "0" } else { "1" }, w) {
                self.second = (m == "1") as usize;
            }
        }
        self.colour(ui, k, Slot::Back(which), false);
    }

    fn band_page(&mut self, ui: &mut Ui, app: &mut App, k: &Kit, b: u32) {
        let name = self.doc.bands.get(&b).cloned().unwrap_or_default();
        k.say(ui, &name, 15.0, 600, INK);
        ui.add_space(2.0);
        k.say(ui, k.w("folder_note"), 13.0, 400, SOFT);
        ui.add_space(6.0);
        if self.animate {
            return self.motions_page(ui, k);
        }
        let all = [("copy", "double"), ("merge", "merge"), ("library", "layers"), ("trash", "delete")];
        match k.strip(ui, &all.map(|(i, w)| (i, k.w(w)))) {
            Some(0) => {
                self.double_band(b);
                self.commit();
            }
            Some(1) => {
                let ids: Vec<u32> = self.doc.layers.iter().filter(|l| l.band == b).map(|l| l.id).collect();
                self.merge(app, &ids, &name);
            }
            Some(2) => self.list = true,
            Some(3) => {
                self.doc.layers.retain(|l| l.band != b);
                self.band = None;
                self.commit();
            }
            _ => {}
        }
    }

    // -------------------------------------------------------------------------------------------- one layer

    fn tab_page(&mut self, ui: &mut Ui, app: &mut App, k: &Kit, l: &Layer) {
        match self.tab.as_str() {
            "place" => self.place_page(ui, app, k, l),
            "shape" => self.shape_page(ui, app, k, l),
            "text" => self.text_page(ui, app, k, l),
            "picture" => self.picture_page(ui, app, k, l),
            "colour" if l.model.is_some() => self.mats_page(ui, k, l),
            "colour" => self.colour_page(ui, k, l),
            "outline" => self.outline_page(ui, k, l),
            "effects" => self.effects_page(ui, k, l),
            "weather" => {
                let all = [("", "by_season"), ("clear", "fair"), ("snow", "snow"), ("rain", "rain"), ("blossom", "blossom")];
                if let Some(m) = k.choices(ui, &all.map(|(v, w)| (v, k.w(w))), &l.d) {
                    if let Some(l) = self.layer() {
                        l.d = m;
                    }
                    self.commit();
                }
                ui.add_space(8.0);
                k.say(ui, k.w("scene_note"), 13.0, 400, SOFT);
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
            "pose" => self.pose_page(ui, k, l),
            "parts" => self.parts_page(ui, k, l),
            "curve" => self.curve_page(ui, k),
            "motions" => self.motions_page(ui, k),
            "frames" => self.frames_page(ui, app, k, l),
            _ => {}
        }
    }

    fn place_page(&mut self, ui: &mut Ui, app: &mut App, k: &Kit, l: &Layer) {
        let here = self.t;
        if l.lock {
            let w = ui.available_width();
            if k.pill(ui, k.w("let_go"), "unlock", true, w) {
                self.layer().unwrap().lock = false;
                self.commit();
            }
            return;
        }
        if !self.animate {
            let all = [
                ("copy", "double"),
                ("mirror", "mirror"),
                ("upside", "upside"),
                ("centre", "centre"),
                if l.kind == "model" { ("replace", "replace") } else { ("cover", "cover_page") },
                ("pivot", "pivot"),
                ("lock", "keep_still"),
                ("trash", "delete"),
            ];
            let on = if self.pivot { 5 } else { usize::MAX };
            let hit = k.strip_on(ui, &all.map(|(i, w)| (i, k.w(w))), on, 8);
            let (w, h) = self.page();
            match hit {
                Some(0) => self.double(l.id),
                Some(1) => turned(self.layer().unwrap(), "sx"),
                Some(2) => turned(self.layer().unwrap(), "sy"),
                Some(3) => self.to_the_middle(here),
                Some(4) if l.kind == "model" => app.ask_for(&format!("layer:{}", l.id), "model", false),
                Some(4) => {
                    let (sx, sy) = (l.val("sx", here).abs().max(1e-3) * l.val("w", here), l.val("sy", here).abs().max(1e-3) * l.val("h", here));
                    let mut g = (w / sx).max(h / sy);
                    if (g - 1.0).abs() < 0.005 {
                        // it does already: the whole of it on the page
                        g = (w / sx).min(h / sy);
                    }
                    let l = self.layer().unwrap();
                    for p in ["sx", "sy"] {
                        l.set_base(p, l.base(p) * g);
                        l.keys.get_mut(p).into_iter().flatten().for_each(|k| k.1 *= g);
                    }
                    self.to_the_middle(here);
                }
                Some(5) => self.pivot ^= true,
                Some(6) => self.layer().unwrap().lock = true,
                Some(7) => self.drop_layer(l.id),
                _ => {}
            }
            if hit.is_some() {
                self.commit();
                return;
            }
        }
        let mut v = l.val("sx", here).abs().max(0.02).log2();
        let old = v;
        let d = k.slider(ui, k.w("size"), &mut v, -3.5, 3.5, |v| pct(v.exp2()));
        if d.new() && (v - old).abs() > 1e-4 {
            let g = (v - old).exp2();
            self.set("sx", l.val("sx", here) * g);
            self.set("sy", l.val("sy", here) * g);
        }
        if d == Did::Done {
            self.commit();
        }
        self.dial(ui, k, "turn", "r", -180.0, 180.0, "°");
        self.dial(ui, k, "fade", "o", 0.0, 1.0, "%");
        for (word, p) in [("wide", "sx"), ("high", "sy")] {
            let v = l.val(p, here);
            let (sign, mut a) = (if v < 0.0 { -1.0 } else { 1.0 }, v.abs().max(0.02).log2());
            let old = a;
            let d = k.slider(ui, k.w(word), &mut a, -3.5, 3.5, |v| pct(v.exp2()));
            if d.new() && (a - old).abs() > 1e-4 {
                self.set(p, sign * a.exp2());
            }
            if d == Did::Done {
                self.commit();
            }
        }
    }
    /// Moves the way of the layer so that now it stands in the middle of the page.
    fn to_the_middle(&mut self, t: i32) {
        let (w, h) = self.page();
        let Some(l) = self.layer() else { return };
        let c = corners(l, t);
        l.shift(w / 2.0 - (c[0].x + c[2].x) / 2.0, h / 2.0 - (c[0].y + c[2].y) / 2.0);
    }

    fn shape_page(&mut self, ui: &mut Ui, app: &mut App, k: &Kit, l: &Layer) {
        let w = ui.available_width();
        let path = l.shape == "path" || l.shape == "glyph";
        if l.shape != "glyph" && k.pill(ui, k.w("edit_points"), "pen", path, w) {
            return self.edit_points();
        }
        ui.add_space(4.0);
        let hi = self.doc.w.max(self.doc.h) * 1.2;
        if l.shape == "line" {
            self.dial(ui, k, "length", "w", 4.0, hi, "");
            self.dial(ui, k, "weight", "h", 1.0, (hi * 0.1).max(20.0), "");
        } else {
            self.dial(ui, k, "wide", "w", 4.0, hi, "");
            self.dial(ui, k, "high", "h", 4.0, hi, "");
        }
        match l.shape.as_str() {
            "rect" => self.dial(ui, k, "corner", "round", 0.0, l.w.min(l.h) / 2.0, ""),
            "ring" => {
                self.dial(ui, k, "weight", "lw", 1.0, l.w.min(l.h) / 2.0, "");
                self.dial(ui, k, "begins", "t0", 0.0, 1.0, "%");
                self.dial(ui, k, "ends", "t1", 0.0, 1.0, "%");
            }
            "star" | "poly" => {
                let (least, usual) = if l.shape == "star" { (2.0, 5) } else { (3.0, 6) };
                let n = if l.sides == 0 { usual } else { l.sides };
                self.line(ui, k, "sides", (n as f32, least, 24.0), whole, |l, v| l.sides = v.round() as u8);
                if l.shape == "star" {
                    let v = l.val("inner", self.t);
                    self.line(ui, k, "inner", (if v > 0.0 { v } else { 0.45 }, 0.05, 1.0), pct, |l, v| l.inner = v);
                }
                self.dial(ui, k, "corner", "round", 0.0, l.w.min(l.h) / 4.0, "");
            }
            _ => {}
        }
        if path {
            return;
        }
        ui.add_space(6.0);
        if let Some(s) = self.shapes(ui, app, k, &l.shape, false).filter(|s| *s != l.shape) {
            let was = l.shape.clone();
            if let Some(l) = self.layer() {
                let new = new_shape(s, "", (0.0, 0.0), l.w.min(l.h.max(l.w * 0.2)), l.fill);
                (l.shape, l.sides, l.inner) = (s.into(), new.sides, new.inner);
                if s == "line" || s == "ring" || was == "line" || was == "ring" {
                    (l.lw, l.line, l.t0, l.t1) = (new.lw, Ink::CLEAR, 0.0, 1.0);
                    let (a, b) = if s == "line" { (l.w, new.h) } else { (l.w, l.h.max(l.w * if was == "line" { 1.0 } else { 0.0 })) };
                    (l.w, l.h) = (a, b);
                    l.keys.retain(|p, _| !matches!(p.as_str(), "h" | "lw" | "t0" | "t1"));
                }
            }
            self.commit();
        }
    }

    fn colour_page(&mut self, ui: &mut Ui, k: &Kit, l: &Layer) {
        let w = ui.available_width();
        match l.kind.as_str() {
            "svg" | "lottie" => {
                let own = l.fill.3 == 0;
                if k.switch(ui, k.w("own_colours"), own) {
                    let c = Ink(self.ink.0, self.ink.1, self.ink.2, 255);
                    self.layer().unwrap().fill = if own { c } else { Ink::CLEAR };
                    self.commit();
                } else if !own {
                    self.colour(ui, k, Slot::Fill, true);
                }
                return;
            }
            "month" | "dots" | "moon" => {
                let mut all = vec![("0", k.w("first_colour")), ("1", k.w("second_colour"))];
                if l.kind == "dots" {
                    all.push(("2", k.w("r_today")));
                }
                let now = ["0", "1", "2"][self.second.min(all.len() - 1)];
                if let Some(m) = k.segments(ui, &all, now, w) {
                    self.second = m.parse().unwrap_or(0);
                }
                ui.add_space(4.0);
                self.colour(ui, k, [Slot::Fill, Slot::Line, Slot::Fill2][self.second.min(all.len() - 1)], true);
                return;
            }
            _ => {}
        }
        let two = l.fill2.3 > 0;
        if self.animate {
            self.colour(ui, k, Slot::Fill, true);
            return;
        }
        let now = match (two, l.round_fade) {
            (false, _) => "one_colour",
            (_, false) => "fade_line",
            _ => "fade_round",
        };
        if let Some(m) = k.segments(ui, &["one_colour", "fade_line", "fade_round"].map(|s| (s, k.w(s))), now, w) {
            let l = self.layer().unwrap();
            l.round_fade = m == "fade_round";
            if m == "one_colour" {
                l.fill2 = Ink::CLEAR;
            } else if !two {
                l.fill2 = Ink::rgb(if l.fill == Ink::rgb(0x9bd3ee) { 0x0068b0 } else { 0x9bd3ee });
            }
            self.second = 0;
            self.commit();
            return;
        }
        ui.add_space(6.0);
        if !two {
            self.colour(ui, k, Slot::Fill, true);
            return;
        }
        let which = self.second.min(1);
        if let Some(m) = k.segments(ui, &[("0", k.w("first_colour")), ("1", k.w("second_colour"))], ["0", "1"][which], w) {
            self.second = m.parse().unwrap_or(0);
        }
        self.colour(ui, k, [Slot::Fill, Slot::Fill2][which], true);
        if !l.round_fade {
            self.line(ui, k, "direction", (l.ga, -180.0, 180.0), |v| format!("{}°", v.round()), |l, v| l.ga = v.round());
        }
    }

    /// How wide the outline is; one that nobody could see gets a colour.
    fn line_width(&mut self, ui: &mut Ui, k: &Kit) {
        let here = self.t;
        let Some(l) = self.one() else { return };
        let hi = (l.w.min(l.h) * 0.3).max(if l.kind == "text" { l.size * 0.3 } else { 24.0 }).sqrt();
        let old = l.val("lw", here).max(0.0).sqrt();
        let mut v = old;
        let d = k.slider(ui, k.w("weight"), &mut v, 0.0, hi, squared);
        if d.new() && v != old {
            self.set("lw", (v * v * 2.0).round() / 2.0);
            if let Some(l) = self.layer().filter(|l| l.line.3 == 0) {
                l.line = if l.fill.light() > 0.75 { Ink::rgb(0x10151c) } else { Ink::WHITE };
            }
        }
        if d == Did::Done {
            self.commit();
        }
    }
    fn outline_page(&mut self, ui: &mut Ui, k: &Kit, l: &Layer) {
        if l.shape != "ring" {
            self.line_width(ui, k);
        }
        if l.shape != "ring" && l.val("lw", self.t) == 0.0 {
            return;
        }
        self.colour(ui, k, Slot::Line, true);
        if l.kind != "shape" || l.shape == "ring" {
            return;
        }
        self.dial(ui, k, "begins", "t0", 0.0, 1.0, "%");
        self.dial(ui, k, "ends", "t1", 0.0, 1.0, "%");
        if !self.animate {
            let show: fn(f32) -> String = |v| if v < 0.25 { "–".into() } else { format!("{v:.1}") };
            self.line(ui, k, "dashes", (l.dash.first().copied().unwrap_or(0.0), 0.0, 6.0), show, |l, v| {
                l.dash = if v < 0.25 { vec![] } else { vec![(v * 10.0).round() / 10.0; 2] }
            });
        }
    }

    fn text_page(&mut self, ui: &mut Ui, app: &mut App, k: &Kit, l: &Layer) {
        let w = ui.available_width();
        if k.pill(ui, k.w("edit_text"), "text", true, w) {
            self.typing = Some(Typing::Words(l.id));
            app.cmd(json!({"do": "type", "text": if l.live.is_empty() { l.text.clone() } else { live::words(&l.live, &live::facts()) }}));
        }
        ui.add_space(10.0);
        let words = if l.live.is_empty() { l.text.clone() } else { live::words(&l.live, &Facts::still()) };
        let sample: String = words.lines().next().unwrap_or("").chars().take(7).collect();
        if let Some(f) = app.fonts_row(ui, if sample.trim().is_empty() { "Aa" } else { &sample }, &l.font) {
            self.font(&f);
        }
        ui.add_space(4.0);
        let hi = (self.doc.w * 0.6).sqrt();
        self.line(ui, k, "size", (l.size.sqrt(), 8f32.sqrt(), hi), squared, |l, v| {
            l.size = (v * v).round();
            text_box(l);
        });
        self.line(
            ui,
            k,
            "weight",
            (l.weight as f32, 400.0, 700.0),
            |v| format!("{}", (v / 100.0).round() * 100.0),
            |l, v| {
                l.weight = ((v / 100.0).round() * 100.0) as u16;
                text_box(l);
            },
        );
        ui.add_space(6.0);
        let all = [("left", "to_left"), ("", "to_middle"), ("right", "to_right")];
        let now = all.iter().position(|a| a.0 == l.align).unwrap_or(1);
        if let Some(n) = k.strip_on(ui, &all.map(|(_, w)| (w, k.w(w))), now, 3) {
            self.layer().unwrap().align = all[n].0.into();
            self.commit();
        }
        self.line(ui, k, "spacing", (l.space, -10.0, 60.0), whole, |l, v| {
            l.space = v.round();
            text_box(l);
        });
        self.line(ui, k, "leading", (l.lead, 0.6, 2.0), pct, |l, v| {
            l.lead = (v * 50.0).round() / 50.0;
            text_box(l);
        });
        ui.add_space(8.0);
        k.say(ui, k.w("live"), 14.0, 600, INK);
        ui.add_space(6.0);
        let th = |p: &str| if k.thai { format!("th:{p}") } else { p.into() };
        let all = [
            "".into(),
            "HH:mm".into(),
            "HH".into(),
            "mm".into(),
            "HH:mm:ss".into(),
            th("EEEE"),
            th("EEE d MMM"),
            th("d MMMM"),
            "d".into(),
            "{battery}%".into(),
            "greeting".into(),
            "event1".into(),
        ];
        let f = Facts { thai: k.thai, ..Facts::still() };
        let shown: Vec<(String, String)> = all.into_iter().map(|p: String| (p.clone(), if p.is_empty() { "–".into() } else { live::words(&p, &f) })).collect();
        let v: Vec<(&str, &str)> = shown.iter().map(|(a, b)| (a.as_str(), b.as_str())).collect();
        if let Some(p) = k.choices(ui, &v, &l.live) {
            if let Some(l) = self.layer() {
                l.live = p;
                text_box(l);
            }
            self.commit();
        }
    }

    /// How large the picture itself is, whatever part of it shows.
    fn natural(&self, l: &Layer) -> Option<(f32, f32)> {
        let path = self.dir.join("assets").join(&l.src);
        match l.kind.as_str() {
            "svg" => svg::open(&path).ok().and_then(|t| svg::place(&t, &l.d)).map(|b| (b[2] - b[0], b[3] - b[1])),
            "lottie" => match crate::page::lottie_piece(&l.d) {
                (Some(_), b) => Some((b[2] - b[0], b[3] - b[1])),
                _ => lottie::open(&path).ok().map(|f| (f.w, f.h)),
            },
            _ => bring::size_of(&self.dir, l),
        }
        .filter(|s| s.0 > 0.0 && s.1 > 0.0)
    }
    /// The box of a picture gets another shape. The picture in it stays as large as it was.
    fn reshape(&mut self, ratio: f32) {
        let Some((pw, ph)) = self.one().and_then(|l| self.natural(l)) else { return };
        let (w, h) = self.page();
        let Some(l) = self.layer() else { return };
        for p in ["w", "h"] {
            l.keys.remove(p);
        }
        let g = (l.w / pw).max(l.h / ph);
        let (bw, bh) = (pw * g, ph * g);
        if ratio < 0.0 {
            // it becomes the whole page
            for (p, v) in [("x", w / 2.0), ("y", h / 2.0), ("sx", 1.0), ("sy", 1.0), ("r", 0.0)] {
                l.keys.remove(p);
                l.set_base(p, v);
            }
            (l.ax, l.ay, l.w, l.h) = (0.5, 0.5, w, h);
        } else if ratio == 0.0 {
            (l.w, l.h) = (bw, bh);
        } else {
            (l.w, l.h) = if bw / bh > ratio { (bh * ratio, bh) } else { (bw, bw / ratio) };
        }
        l.crop = (ratio != 0.0).then_some([0.5, 0.5, 1.0]);
        self.commit();
    }
    fn picture_page(&mut self, ui: &mut Ui, app: &mut App, k: &Kit, l: &Layer) {
        let lines = matches!(l.kind.as_str(), "svg" | "lottie");
        let many = l.kind == "clip" || l.kind == "lottie" || l.frames.len() > 1;
        let mut all = vec![("replace", "replace")];
        if lines {
            all.push(("apart", "apart"));
        } else if !many {
            all.push(("cut", "cut_out"));
        }
        let v: Vec<(&str, &str)> = all.iter().map(|(i, w)| (*i, k.w(w))).collect();
        let half = (ui.available_width() - 12.0 * (v.len() as f32 - 1.0)) / v.len() as f32;
        let mut hit = None;
        ui.horizontal(|ui| {
            for (n, (i, w)) in v.iter().enumerate() {
                if n > 0 {
                    ui.add_space(12.0);
                }
                if k.pill(ui, w, i, false, half) {
                    hit = Some(all[n].0);
                }
            }
        });
        match hit {
            Some("replace") => app.ask_for(&format!("layer:{}", l.id), if lines { "any" } else { "media" }, false),
            Some("apart") => return self.take_apart(app),
            Some(_) => {
                self.tool = Tool::Cut;
                return;
            }
            None => {}
        }
        if lines {
            ui.add_space(4.0);
            k.say(ui, k.w("apart_note"), 12.5, 400, SOFT);
        }
        ui.add_space(10.0);
        let r = l.w / l.h;
        let now = match l.crop {
            None => "as_it_is",
            Some(_) if (l.w, l.h) == self.page() => "cover_page",
            Some(_) => BOXES.iter().find(|b| b.1 > 0.0 && (b.1 / r - 1.0).abs() < 0.01).map_or("", |b| b.0),
        };
        if let Some(n) = k.chips(ui, "boxes", &BOXES.map(|b| (b.0, k.w(b.0))), now) {
            return self.reshape(BOXES.iter().find(|b| b.0 == n).map_or(0.0, |b| b.1));
        }
        ui.add_space(4.0);
        if let Some(c) = l.crop {
            self.line(ui, k, "closer", (c[2], 1.0, 6.0), pct, |l, v| l.crop = Some([c[0], c[1], v]));
            self.line(ui, k, "sideways", (c[0], 0.0, 1.0), pct, |l, v| l.crop = Some([v, c[1], c[2]]));
            self.line(ui, k, "up_down", (c[1], 0.0, 1.0), pct, |l, v| l.crop = Some([c[0], v, c[2]]));
        }
        if l.kind != "svg" {
            self.dial(ui, k, "corner", "round", 0.0, l.w.min(l.h) / 2.0, "");
        }
        if l.kind == "clip" || l.kind == "lottie" {
            self.line(ui, k, "speed", (l.speed, 0.0, 3.0), pct, |l, v| l.speed = (v * 20.0).round() / 20.0);
        }
    }

    fn effects_page(&mut self, ui: &mut Ui, k: &Kit, l: &Layer) {
        let drawn = matches!(l.kind.as_str(), "shape" | "text" | "draw" | "month" | "dots" | "moon") || matches!(l.kind.as_str(), "image" | "svg") && l.frames.len() < 2;
        let u = self.doc.w.min(self.doc.h);
        if drawn {
            if k.switch(ui, k.w("shadow"), l.shadow.is_some()) {
                self.layer().unwrap().shadow =
                    if l.shadow.is_some() { None } else { Some(Shadow { x: 0.0, y: (u * 0.012).round(), b: (u * 0.025).round(), c: Ink(0, 0, 0, 90) }) };
                self.commit();
                return;
            }
            if let Some(s) = l.shadow {
                let far = u * 0.12;
                self.line(ui, k, "sideways", (s.x, -far, far), whole, |l, v| l.shadow = Some(Shadow { x: v.round(), ..s }));
                self.line(ui, k, "up_down", (s.y, -far, far), whole, |l, v| l.shadow = Some(Shadow { y: v.round(), ..s }));
                self.line(ui, k, "soft", (s.b, 0.0, far), whole, |l, v| l.shadow = Some(Shadow { b: v.round(), ..s }));
                self.colour(ui, k, Slot::Shade, true);
            }
            self.dial(ui, k, "blur", "blur", 0.0, u * 0.12, "");
        }
        if k.switch(ui, k.w("only_inside"), l.mask) {
            self.layer().unwrap().mask ^= true;
            self.commit();
        }
        ui.add_space(8.0);
        k.say(ui, k.w("mix"), 15.0, 600, INK);
        ui.add_space(8.0);
        let all: Vec<(&str, &str)> = [("", "m_")].into_iter().chain(MIXES.into_iter().zip(MIX_WORDS)).map(|(m, w)| (m, k.w(w))).collect();
        if let Some(m) = k.choices(ui, &all, &l.blend) {
            self.layer().unwrap().blend = m;
            self.commit();
        }
    }

    // -------------------------------------------------------------------------------------------- 3D models

    fn mats_page(&mut self, ui: &mut Ui, k: &Kit, l: &Layer) {
        let Some(m) = self.model_of(l) else { return };
        let names: Vec<(&str, &str)> = m.mats.iter().filter(|m| !m.name.is_empty()).map(|m| (m.name.as_str(), m.name.as_str())).collect();
        let Some(first) = names.first() else { return };
        if !names.iter().any(|n| n.0 == self.mat) {
            self.mat = first.0.into();
        }
        if let Some(n) = k.chips(ui, "mats", &names, &self.mat) {
            self.mat = n;
        }
        ui.add_space(6.0);
        let a = m.mats.iter().find(|m| m.name == self.mat).unwrap();
        let own = l.model.as_ref().and_then(|m| m.mats.get(&self.mat)).cloned().unwrap_or_default();
        self.colour(ui, k, Slot::Mat, false);
        let name = self.mat.clone();
        let put = |l: &mut Layer, f: &dyn Fn(&mut Paint)| {
            if let Some(m) = &mut l.model {
                f(m.mats.entry(name.clone()).or_default());
            }
        };
        self.line(ui, k, "shine", (1.0 - own.r.unwrap_or(a.rough), 0.0, 1.0), pct, |l, v| put(l, &|p| p.r = Some(1.0 - v)));
        self.line(ui, k, "metal", (own.m.unwrap_or(a.metal), 0.0, 1.0), pct, |l, v| put(l, &|p| p.m = Some(v)));
    }

    fn pose_page(&mut self, ui: &mut Ui, k: &Kit, l: &Layer) {
        let (Some(m), Some(md)) = (self.model_of(l), &l.model) else { return };
        let keys: Vec<String> = (0..m.clips.len()).map(|i| i.to_string()).collect();
        let mut all: Vec<(&str, &str)> = vec![("-1", k.w("still"))];
        all.extend(m.clips.iter().zip(&keys).map(|(c, i)| (i.as_str(), c.name.as_str())));
        if let Some(p) = k.chips(ui, "poses", &all, &md.clip.to_string()) {
            if let Some(md) = self.layer().and_then(|l| l.model.as_mut()) {
                md.clip = p.parse().unwrap_or(-1);
            }
            self.commit();
        }
        ui.add_space(8.0);
        self.line(ui, k, "speed", (md.speed, 0.0, 3.0), pct, |l, v| {
            if let Some(m) = &mut l.model {
                m.speed = (v * 20.0).round() / 20.0;
            }
        });
        ui.add_space(8.0);
        let w = ui.available_width();
        let on = self.play.is_some();
        if k.pill(ui, k.w(if on { "pause" } else { "play" }), if on { "pause" } else { "play" }, false, w) {
            self.play = if on { None } else { Some(self.now - self.t as f64 / 1000.0) };
        }
    }

    fn parts_page(&mut self, ui: &mut Ui, k: &Kit, l: &Layer) {
        let Some(m) = self.model_of(l) else { return };
        let names: Vec<(&str, &str)> = m.nodes.iter().filter(|n| n.mesh).map(|n| (n.name.as_str(), n.name.as_str())).collect();
        let Some(first) = names.first() else { return };
        if !names.iter().any(|n| n.0 == self.part) {
            self.part = first.0.into();
        }
        if let Some(n) = k.chips(ui, "parts", &names, &self.part) {
            self.part = n;
        }
        ui.add_space(8.0);
        let n = self.part.clone();
        let on = l.model.as_ref().and_then(|m| m.parts.get(&n)).is_none_or(|p| p.on);
        if !self.animate {
            let half = (ui.available_width() - 12.0) / 2.0;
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
        for (word, f, lo, hi, u) in [
            ("move", "tx", -100.0, 100.0, ""),
            ("move", "ty", -100.0, 100.0, ""),
            ("move", "tz", -100.0, 100.0, ""),
            ("turn", "rx", -180.0, 180.0, "°"),
            ("turn", "ry", -180.0, 180.0, "°"),
            ("turn", "rz", -180.0, 180.0, "°"),
            ("size", "s", 0.05, 3.0, "%"),
        ] {
            let label = if f == "s" { plain(k, "size") } else { format!("{} {}", plain(k, word), f[1..].to_uppercase()) };
            self.dial(ui, k, &label, &format!("p:{n}:{f}"), lo, hi, u);
        }
    }
}

const BRUSH_WORDS: [&str; 8] = ["b_", "b_ink", "b_pencil", "b_marker", "b_air", "b_chalk", "b_neon", "b_pixel"];
const MIX_WORDS: [&str; 16] = [
    "m_multiply",
    "m_screen",
    "m_add",
    "m_overlay",
    "m_darken",
    "m_lighten",
    "m_dodge",
    "m_burn",
    "m_hard",
    "m_soft",
    "m_difference",
    "m_exclusion",
    "m_hue",
    "m_saturation",
    "m_color",
    "m_luminosity",
];

/// A shape the way it begins: `u` is how large it is.
pub(super) fn new_shape(s: &str, name: &str, at: (f32, f32), u: f32, c: Ink) -> Layer {
    let mut l = Layer::new(0, "shape", name, at.0, at.1, u, if s == "line" { (u * 0.07).round().max(4.0) } else { u });
    (l.shape, l.fill) = (s.into(), c);
    match s {
        "rect" => l.round = (u * 0.12).round(),
        "ring" => l.lw = (u * 0.16).round().max(2.0),
        "star" => (l.sides, l.inner) = (5, 0.45),
        "poly" => l.sides = 6,
        _ => {}
    }
    l
}
/// The layer as in a mirror: `p` is "sx" for left and right, "sy" for top and bottom.
fn turned(l: &mut Layer, p: &str) {
    for p in [p, "r"] {
        l.set_base(p, -l.base(p));
        l.keys.get_mut(p).into_iter().flatten().for_each(|k| k.1 = -k.1);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn every_mix_and_brush_has_a_name() {
        for (m, w) in MIXES.iter().zip(MIX_WORDS) {
            assert_eq!(format!("m_{m}"), w);
        }
        for (b, w) in raster::BRUSHES.iter().zip(BRUSH_WORDS) {
            assert_eq!(format!("b_{b}"), w);
        }
        let mut l = new_shape("star", "", (10.0, 20.0), 100.0, Ink::WHITE);
        l.r = 30.0;
        let old = corners(&l, 0);
        turned(&mut l, "sx");
        let new = corners(&l, 0);
        for i in 0..4 {
            assert!((new[i].x - (20.0 - old[i].x)).abs() < 1e-3 && (new[i].y - old[i].y).abs() < 1e-3, "{old:?} {new:?}");
        }
    }
}
