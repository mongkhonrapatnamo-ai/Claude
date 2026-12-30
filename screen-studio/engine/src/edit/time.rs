//! Everything that happens over time: the timeline, how a movement speeds up and slows down, ready motions, and drawing frame by frame.

use super::*;
use crate::doc::LOOKS;

const PLACES: [&str; 6] = ["x", "y", "sx", "sy", "r", "o"];
/// Ready motions; what comes after the bar only makes sense for something with an outline.
const MOTIONS: [&str; 11] = ["none", "float", "breathe", "sway", "spin", "beat", "shake", "blink", "in", "fade", "draw"];
const MOTION_WORDS: [&str; 11] = ["mo_none", "mo_float", "mo_breathe", "mo_sway", "mo_spin", "mo_beat", "mo_shake", "mo_blink", "mo_in", "mo_fade", "mo_draw"];

impl Editor {
    pub(super) fn timeline(&mut self, ui: &mut Ui, app: &mut App, r: Rect) {
        let k = app.kit.clone();
        let y = r.min.y + 18.0;
        let on = self.play.is_some();
        let c = pos2(r.min.x + 20.0, y);
        let a = ui.interact(Rect::from_center_size(c, Vec2::splat(44.0)), id("play"), Sense::click());
        ui.painter().circle_filled(c, 18.0, INK);
        k.icon(ui.painter(), if on { "pause" } else { "play" }, c, 18.0, WHITE);
        named(&a, k.w(if on { "pause" } else { "play" }));
        if a.clicked() {
            if on {
                self.play = None;
            } else {
                let from = if self.doc.looping == "once" && self.t >= self.doc.dur { 0 } else { self.t };
                self.play = Some(self.now - from as f64 / 1000.0);
            }
        }
        let now = format!("{:.1} / {:.1} s", self.t as f32 / 1000.0, self.doc.dur as f32 / 1000.0);
        ui.painter().text(pos2(r.min.x + 48.0, y), Align2::LEFT_CENTER, now, font(14.0, 500), INK);
        if k.tap(ui, pos2(r.min.x + 144.0, y), "minus", 18.0, SOFT, "Shorter") {
            self.doc.dur = (self.doc.dur - 500).max(500);
            self.t = self.t.min(self.doc.dur);
            self.commit();
        }
        if k.tap(ui, pos2(r.min.x + 176.0, y), "plus", 18.0, SOFT, "Longer") {
            self.doc.dur = (self.doc.dur + 500).min(60_000);
            self.commit();
        }
        let mode = match self.doc.looping.as_str() {
            "swing" => ("swing", "redo"),
            "once" => ("once", "next"),
            _ => ("loop", "loop"),
        };
        if k.tap(ui, pos2(r.min.x + 212.0, y), mode.1, 20.0, SEA, k.w(mode.0)) {
            self.doc.looping = match mode.0 {
                "loop" => "swing",
                "swing" => "once",
                _ => "loop",
            }
            .into();
            self.commit();
            app.tell(&self.doc.looping);
        }
        self.key_buttons(ui, app, &k, pos2(r.max.x, y));

        // ruler and one row for each layer
        let (x0, x1) = (r.min.x + 92.0, r.max.x - 8.0);
        let dur = self.doc.dur.max(1) as f32;
        let px = |t: i32| x0 + (x1 - x0) * t as f32 / dur;
        let p = ui.painter().clone();
        let ry = r.min.y + 48.0;
        let step = match self.doc.dur {
            20_001.. => 5000,
            8001.. => 2000,
            _ => 1000,
        };
        for t in (0..=self.doc.dur).step_by(step) {
            p.text(pos2(px(t), ry), Align2::CENTER_CENTER, t / 1000, font(10.5, 500), SOFT);
        }
        let body = Rect::from_min_max(pos2(r.min.x, ry + 9.0), r.max);
        let rows: Vec<(u32, String, Vec<i32>, bool, u32)> = self.doc.layers.iter().rev().map(|l| (l.id, l.name.clone(), l.moments(), l.on, l.band)).collect();
        let mut pick = None;
        let mut spots: Vec<(u32, i32, Pos2)> = vec![];
        ui.scope_builder(egui::UiBuilder::new().max_rect(body), |ui| {
            ui.set_clip_rect(body);
            down(ui, "rows", |ui| {
                for (i, n, m, on, band) in &rows {
                    let (q, _) = ui.allocate_exact_size(vec2(body.width(), 30.0), Sense::hover());
                    let a = ui.interact(Rect::from_min_max(q.min, pos2(x0 - 10.0, q.max.y)), id(("row", i)), Sense::click());
                    let sel = self.sel == Some(*i) || (*band > 0 && self.band == Some(*band));
                    let p = ui.painter();
                    if sel {
                        p.rect_filled(q, radius(10.0), FOAM);
                    }
                    let left = q.min.x + if *band > 0 { 12.0 } else { 6.0 };
                    let g = short(p, n, font(12.5, 500), if *on { INK } else { SOFT }, x0 - 14.0 - left);
                    p.galley(pos2(left, q.center().y - g.size().y / 2.0), g, INK);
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
            self.choose_row(i);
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
                    self.choose_row(i);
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
    /// A layer is chosen on the timeline: the page below stays the same if it can.
    fn choose_row(&mut self, i: u32) {
        let tab = self.tab.clone();
        if self.sel != Some(i) {
            self.pick(Some(i));
            self.tab = tab;
        }
    }

    /// The keyframe at the playhead.
    fn key_here(&self) -> Option<i32> {
        self.one()?.moments().into_iter().find(|m| (m - self.t).abs() < 40)
    }
    fn key_buttons(&mut self, ui: &mut Ui, app: &mut App, k: &Kit, at: Pos2) {
        if self.sel.is_none() || self.one().is_none_or(|l| l.lock) {
            return;
        }
        let here = self.t;
        if let Some(m) = self.key_here() {
            let e = self.one().map_or(Ease::Smooth, |l| l.ease_at(m));
            let icon = match e {
                Ease::Even => "line",
                Ease::Hold => "jump",
                Ease::Smooth => "smooth",
                _ => "curve",
            };
            if k.tap(ui, pos2(at.x - 98.0, at.y), "copy", 19.0, INK, k.w("key_copy")) {
                let l = self.one().unwrap();
                self.copied = Some(l.keys.iter().filter_map(|(p, v)| v.iter().find(|q| q.0 == m).map(|q| (p.clone(), q.1, q.2))).collect());
                app.tell("copied");
            }
            if k.tap(ui, pos2(at.x - 58.0, at.y), icon, 20.0, SEA, k.w("curve")) {
                self.tab = "curve".into();
                self.tool = Tool::Move;
            }
            if k.tap(ui, pos2(at.x - 18.0, at.y), "keydel", 22.0, CORAL, k.w("key_del")) {
                if let Some(l) = self.layer() {
                    l.drop_moment(m);
                }
                self.commit();
            }
            return;
        }
        if self.copied.is_some() && k.tap(ui, pos2(at.x - 58.0, at.y), "bring", 20.0, INK, k.w("key_paste")) {
            let all = self.copied.clone().unwrap_or_default();
            if let Some(l) = self.layer() {
                let solid = l.model.is_some();
                for (p, v, e) in all.into_iter().filter(|a| solid || PLACES.contains(&a.0.as_str()) || LOOKS.contains(&a.0.as_str())) {
                    l.set(&p, here, v, true);
                    l.keys.get_mut(&p).into_iter().flatten().filter(|q| q.0 == here).for_each(|q| q.2 = e);
                }
            }
            self.commit();
        }
        if k.tap(ui, pos2(at.x - 18.0, at.y), "keyadd", 22.0, CORAL, k.w("key_add")) {
            let solid = matches!(self.tab.as_str(), "camera" | "light" | "parts");
            if let Some(l) = self.layer() {
                let mut p: Vec<String> = l.keys.keys().cloned().collect();
                if p.is_empty() {
                    p = if l.kind == "model" && solid { vec!["yaw", "pitch", "dist"] } else { PLACES.to_vec() }.into_iter().map(String::from).collect();
                }
                for q in p {
                    let v = l.val(&q, here);
                    l.key(&q, here, v);
                }
            }
            self.commit();
        }
    }

    // -------------------------------------------------------------------------------------------- how it speeds up and slows down

    pub(super) fn curve_page(&mut self, ui: &mut Ui, k: &Kit) {
        // the way that the playhead is on: from this keyframe to the next one
        let steps = self.one().map_or(vec![], |l| {
            let mut v: Vec<i32> = l.keys.values().flatten().map(|q| q.0).collect();
            v.sort_unstable();
            v.dedup();
            v.pop();
            v
        });
        let Some(m) = steps.iter().rev().find(|m| **m <= self.t + 40).or(steps.first()).copied() else {
            k.say(ui, k.w("curve_hint"), 13.5, 400, SOFT);
            return;
        };
        // every step at once, unless one of them was chosen
        let every = self.steps && steps.len() > 1;
        let e = self.one().map_or(Ease::Smooth, |l| l.ease_at(if every { steps[0] } else { m }));
        let own = match e {
            Ease::Curve(_) if ![Ease::START, Ease::END, Ease::OVER].contains(&e) => e,
            _ => Ease::Curve([0.6, 0.0, 0.2, 1.0]),
        };
        let all = [
            ("smooth", Ease::Smooth),
            ("even", Ease::Even),
            ("e_start", Ease::START),
            ("e_end", Ease::END),
            ("e_over", Ease::OVER),
            ("bounce", Ease::Bounce),
            ("spring", Ease::Spring),
            ("jump", Ease::Hold),
            ("e_own", own),
        ];
        let now = all.iter().find(|a| a.1 == e).map_or("e_own", |a| a.0);
        let mut to = None;
        // the way of a curve in a box; a jump goes straight up at its end
        let way = |e: Ease, n: usize, see: &dyn Fn(f32, f32) -> Pos2| -> Vec<Pos2> {
            let mut v: Vec<Pos2> = (0..=n).map(|i| i as f32 / n as f32).map(|x| see(x, if e == Ease::Hold { 0.0 } else { e.at(x) })).collect();
            if e == Ease::Hold {
                v.push(see(1.0, 1.0));
            }
            v
        };
        let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 100.0), Sense::hover());
        let step = r.width() / 5.0;
        for (i, (word, ease)) in all.into_iter().enumerate() {
            let c = Rect::from_min_size(r.min + vec2(step * (i % 5) as f32, 50.0 * (i / 5) as f32), vec2(step, 48.0)).shrink2(vec2(1.0, 0.0));
            let a = ui.interact(c, id(("ease", word)), Sense::click());
            let on = now == word;
            let p = ui.painter();
            if on || a.is_pointer_button_down_on() {
                p.rect_filled(c, radius(12.0), if on { FOAM } else { BACK });
            }
            let b = Rect::from_center_size(pos2(c.center().x, c.min.y + 17.0), vec2(28.0, 18.0));
            let line = way(ease, 24, &|x, y| pos2(b.min.x + b.width() * x, b.max.y - b.height() * y));
            p.add(Shape::line(line, Stroke::new(2.0, if on { SEA } else { INK })));
            small_word(p, k.w(word), pos2(c.center().x, c.min.y + 39.0), step - 4.0, if on { SEA } else { SOFT });
            named(&a, k.w(word));
            if a.clicked() {
                to = Some(ease);
            }
        }
        ui.add_space(6.0);
        // the curve itself: to the right goes the time, upwards the way
        let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 108.0), Sense::hover());
        let b = Rect::from_min_size(r.min, vec2(150.0, 108.0));
        let p = ui.painter().clone();
        p.rect_filled(b, radius(14.0), BACK);
        let (lo, hi) = (-0.35, 1.35);
        let see = |x: f32, y: f32| pos2(b.min.x + 14.0 + (b.width() - 28.0) * x, b.max.y - (y - lo) / (hi - lo) * b.height());
        for y in [0.0, 1.0] {
            p.line_segment([see(0.0, y), see(1.0, y)], Stroke::new(1.0, LINE));
        }
        p.add(Shape::line(way(e, 60, &see), Stroke::new(2.4, SEA)));
        let mut side = ui.new_child(egui::UiBuilder::new().max_rect(Rect::from_min_max(pos2(b.max.x + 14.0, r.min.y), r.max)).id_salt("steps"));
        if steps.len() > 1 {
            let w = side.available_width();
            if let Some(m) = k.segments(&mut side, &[("all", k.w("every_step")), ("one", k.w("this_step"))], if every { "all" } else { "one" }, w) {
                self.steps = m == "all";
                self.play = None;
            }
            side.add_space(10.0);
        }
        k.say(&mut side, k.w("own_hint"), 12.5, 400, SOFT);
        let mut over = to.is_some();
        // pulling at the curve makes it the user's own one
        let a = ui.interact(b, id("curve"), Sense::drag());
        named(&a, k.w("curve"));
        let handles = if let Ease::Curve(c) = e { Some(c) } else { None };
        if let Some(c) = handles {
            for (h, from) in [see(c[0], c[1]), see(c[2], c[3])].into_iter().zip([see(0.0, 0.0), see(1.0, 1.0)]) {
                p.line_segment([from, h], Stroke::new(1.2, CORAL));
                p.circle_filled(h, 8.0, WHITE);
                p.circle_filled(h, 6.0, CORAL);
            }
        }
        if let Some(f) = a.interact_pointer_pos() {
            let which = id("curve handle");
            let Ease::Curve(mut c) = (if handles.is_some() { e } else { own }) else { return };
            if a.drag_started() {
                let o = came_down(ui, f);
                let n = (see(c[2], c[3]).distance(o) < see(c[0], c[1]).distance(o)) as usize;
                ui.data_mut(|d| d.insert_temp(which, n));
            }
            let n = ui.data(|d| d.get_temp::<usize>(which)).unwrap_or(0);
            let at = |v: f32| (v * 100.0).round() / 100.0;
            c[n * 2] = at(((f.x - b.min.x - 14.0) / (b.width() - 28.0)).clamp(0.0, 1.0));
            c[n * 2 + 1] = at((lo + (b.max.y - f.y) / b.height() * (hi - lo)).clamp(lo, hi));
            to = Some(Ease::Curve(c));
        }
        if let (Some(e), Some(l)) = (to, self.layer()) {
            if every { steps.iter().for_each(|m| l.set_ease(*m, e)) } else { l.set_ease(m, e) }
        }
        over |= a.drag_stopped();
        if over {
            self.commit();
        }
    }

    // -------------------------------------------------------------------------------------------- ready motions

    pub(super) fn motions_page(&mut self, ui: &mut Ui, k: &Kit) {
        let draws = self.one().is_some_and(outlined);
        let all: Vec<(&str, &str)> = MOTIONS.into_iter().zip(MOTION_WORDS).filter(|m| draws || m.0 != "draw").map(|(m, w)| (m, k.w(w))).collect();
        let now = self.motion;
        if let Some(m) = k.choices(ui, &all, now.map_or("", |m| m.0)) {
            let m = MOTIONS.iter().find(|n| **n == m).unwrap();
            let (much, often) = now.map_or((1.0, 0), |n| (n.1, n.2));
            // small movements come again every two seconds or so
            let usual = (self.doc.dur as f32 / if *m == "beat" { 1100.0 } else { 2400.0 }).round().max(1.0) as i32;
            self.motion = Some((m, much, if often > 0 && now.is_some_and(|n| n.0 == *m) { often } else { usual }));
            self.move_so();
            self.commit();
            self.play = (*m != "none").then_some(self.now);
        }
        let Some((m, mut much, often)) = now.filter(|m| m.0 != "none") else { return };
        ui.add_space(4.0);
        let mut did = Did::Nothing;
        if !matches!(m, "spin" | "in" | "fade" | "draw") {
            did = k.slider(ui, k.w("how_much"), &mut much, 0.1, 3.0, |v| format!("{}%", (v * 100.0).round()));
        }
        let mut n = often as f32;
        if !matches!(m, "in" | "fade" | "draw") {
            did = did.or(k.slider(ui, k.w("how_often"), &mut n, 1.0, 12.0, |v| format!("{}", v.round())));
        }
        if did.new() {
            self.motion = Some((m, much, n.round() as i32));
            self.move_so();
        }
        if did == Did::Done {
            self.commit();
        }
    }
    /// Writes the chosen motion as keyframes: what was there of place, size and turn makes room, and where the layers rest stays.
    fn move_so(&mut self) {
        let Some((m, much, often)) = self.motion else { return };
        let dur = self.doc.dur;
        let ids: Vec<u32> = match self.band {
            Some(b) => self.doc.layers.iter().filter(|l| l.band == b).map(|l| l.id).collect(),
            None => self.sel.into_iter().collect(),
        };
        let mut r = Rect::NOTHING;
        for l in self.doc.layers.iter_mut().filter(|l| ids.contains(&l.id)) {
            for p in PLACES.into_iter().chain(["t0", "t1"]) {
                l.keys.remove(p);
            }
            corners(l, 0).into_iter().for_each(|p| r.extend_with(p));
        }
        let one = ids.len() == 1;
        let page = self.doc.w;
        for l in self.doc.layers.iter_mut().filter(|l| ids.contains(&l.id)) {
            // a folder moves around its own middle, a layer around its pivot
            let mid = if one { pos2(l.x, l.y) } else { r.center() };
            for (p, v) in motion(m, much, often, dur, l, mid, r, page) {
                l.keys.insert(p.into(), v);
            }
        }
    }

    // -------------------------------------------------------------------------------------------- frame by frame

    /// The pictures of a hand-drawn film follow each other evenly. When nothing else moves, the design is as long as the film.
    fn even(&mut self, step: i32) {
        let Some(l) = self.layer() else { return };
        for (n, c) in l.cels.iter_mut().enumerate() {
            c.t = n as i32 * step;
        }
        let (i, all) = (l.id, l.cels.len() as i32 * step);
        let alone = !self.doc.layers.iter().any(|l| l.keys.values().any(|k| k.len() > 1) || (l.id != i && l.cels.len() > 1));
        if self.doc.dur < all || alone {
            self.doc.dur = all.clamp(200, 60_000);
        }
    }
    /// A new picture behind the one that shows; `copy`: it begins as the same.
    fn new_cel(&mut self, copy: bool) {
        let here = self.t;
        let Some(l) = self.layer().filter(|l| l.kind == "draw") else { return };
        let step = l.beat();
        if l.cels.is_empty() {
            let strokes = std::mem::take(&mut l.strokes);
            l.cels.push(Cel { t: 0, strokes });
        }
        let n = l.cel(here);
        let strokes = if copy { l.cels[n].strokes.clone() } else { vec![] };
        l.cels.insert(n + 1, Cel { t: 0, strokes });
        self.even(step);
        (self.t, self.play, self.base) = ((n as i32 + 1) * step, None, None);
        self.commit();
    }
    fn drop_cel(&mut self) {
        let here = self.t;
        let Some(l) = self.layer().filter(|l| l.cels.len() > 1) else { return };
        let (n, step) = (l.cel(here), l.beat());
        l.cels.remove(n);
        if l.cels.len() == 1 {
            l.strokes = l.cels.remove(0).strokes;
        }
        self.even(step);
        (self.t, self.play, self.base) = ((n.saturating_sub(1)) as i32 * step, None, None);
        self.commit();
    }

    pub(super) fn frames_page(&mut self, ui: &mut Ui, app: &mut App, k: &Kit, l: &Layer) {
        let all = [("brush", "cel_draw"), ("plus", "cel_new"), ("copy", "cel_copy"), ("trash", "cel_del")];
        match k.strip(ui, &all.map(|(i, w)| (i, k.w(w)))) {
            Some(0) => (self.tool, self.play) = (Tool::Brush, None),
            Some(1) => self.new_cel(false),
            Some(2) => self.new_cel(true),
            Some(3) => self.drop_cel(),
            _ => {}
        }
        if l.cels.len() < 2 {
            ui.add_space(4.0);
            k.say(ui, k.w("frames_note"), 13.0, 400, SOFT);
            return;
        }
        // one small picture for each of them
        let now = l.cel(self.t);
        let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), 66.0), Sense::hover());
        let mut row = ui.new_child(egui::UiBuilder::new().max_rect(r.expand2(vec2(SIDE, 0.0))).id_salt("cels"));
        let mut to = None;
        along(&mut row, &format!("cels{}", l.id), |ui| {
            ui.add_space(SIDE);
            for (n, c) in l.cels.iter().enumerate() {
                let (q, a) = ui.allocate_exact_size(vec2(56.0, 62.0), Sense::click());
                ui.add_space(6.0);
                if !ui.is_rect_visible(q) {
                    continue;
                }
                let on = n == now;
                ui.painter().rect_filled(q, radius(12.0), if on { FOAM } else { BACK });
                if on {
                    ui.painter().rect_stroke(q, radius(12.0), Stroke::new(2.0, SEA), StrokeKind::Inside);
                }
                let s = vec2(l.w, l.h) * (44.0 / l.w.max(l.h));
                let s = Rect::from_center_size(pos2(q.center().x, q.min.y + 26.0), s);
                let mark = page_mark(&c.strokes, l.w, l.h);
                let make = || {
                    let mut d = Doc::new("", "widget", l.w, l.h);
                    d.bg = vec![Ink::CLEAR];
                    let mut one = Layer::new(1, "draw", "", l.w / 2.0, l.h / 2.0, l.w, l.h);
                    one.strokes = c.strokes.clone();
                    d.layers.push(one);
                    let k = app.density;
                    crate::app::From::Doc(Box::new((d, self.dir.clone(), (((s.width() * k) as u32).max(1), ((s.height() * k) as u32).max(1)))))
                };
                if let Some((t, _)) = app.thumbs.get(&format!("cel:{}:{}:{n}", self.id, l.id), mark, make) {
                    ui.painter().image(t, s, Rect::from_min_max(Pos2::ZERO, pos2(1.0, 1.0)), WHITE);
                }
                ui.painter().text(pos2(q.center().x, q.max.y - 7.0), Align2::CENTER_CENTER, n + 1, font(10.0, 600), if on { SEA } else { SOFT });
                named(&a, &format!("frame {}", n + 1));
                if a.clicked() {
                    to = Some(c.t);
                }
            }
            ui.add_space(SIDE);
        });
        if let Some(t) = to {
            (self.t, self.play) = (t, None);
        }
        let old = l.beat();
        let mut v = 1000.0 / old as f32;
        let d = k.slider(ui, k.w("speed"), &mut v, 1.0, 24.0, |v| format!("{}/s", v.round()));
        if d.new() {
            let step = (1000.0 / v.round().max(1.0)).round() as i32;
            if step != old {
                self.even(step);
                self.t = now as i32 * step;
            }
        }
        if d == Did::Done {
            self.commit();
        }
        if k.switch(ui, k.w("onion"), self.onion) {
            self.onion ^= true;
        }
    }
    /// While a picture of a hand-drawn film is drawn: the tools, the next picture, and back.
    pub(super) fn cel_tools(&mut self, ui: &mut Ui, k: &Kit) {
        let all = [("brush", "brush"), ("rub", "rub"), ("bucket", "fill_tool"), ("back2", "cel_prev"), ("next2", "cel_next"), ("copy", "cel_copy"), ("check", "done")];
        let on = match self.tool {
            Tool::Brush => 0,
            Tool::Rub => 1,
            _ => 2,
        };
        let film = self.one().is_some_and(|l| l.cels.len() > 1);
        match k.strip_on(ui, &all.map(|(i, w)| (i, k.w(w))), on, 7) {
            Some(0) => self.tool = Tool::Brush,
            Some(1) => self.tool = Tool::Rub,
            Some(2) => self.tool = Tool::Fill,
            Some(3) if film => {
                let l = self.one().unwrap();
                self.t = l.cels[l.cel(self.t).saturating_sub(1)].t;
            }
            Some(4) => {
                // the next one, or a new one after the last
                let next = self.one().and_then(|l| l.cels.get(l.cel(self.t) + 1)).map(|c| c.t);
                match next {
                    Some(t) => self.t = t,
                    None => self.new_cel(false),
                }
            }
            Some(5) => self.new_cel(true),
            Some(6) => {
                self.leave_pen();
                (self.tool, self.tab) = (Tool::Move, "frames".into());
            }
            _ => {}
        }
    }
    /// What is shown on the page while a film is drawn: the picture before lies pale below this one.
    pub(super) fn ghosts(&self) -> Option<Doc> {
        if !self.animate || !self.onion || self.play.is_some() || !(self.tab == "frames" || matches!(self.tool, Tool::Brush | Tool::Rub | Tool::Fill)) {
            return None;
        }
        let l = self.one().filter(|l| l.cels.len() > 1 && l.on)?;
        let now = l.cel(self.t);
        let mut d = self.doc.clone();
        let at = d.layers.iter().position(|q| q.id == l.id)?;
        for (n, i, o) in [(now + 1, 1, 0.12), (now.wrapping_sub(1), 0, 0.3)] {
            let Some(c) = l.cels.get(n) else { continue };
            let mut g = Layer { id: u32::MAX - i, o: l.o * o, strokes: c.strokes.clone(), cels: vec![], mask: false, ..l.clone() };
            g.keys.remove("o");
            d.layers.insert(at, g);
        }
        Some(d)
    }
}

/// Something about these strokes that changes when they do.
fn page_mark(s: &[Line], w: f32, h: f32) -> u64 {
    use std::hash::{DefaultHasher, Hash, Hasher};
    let mut m = DefaultHasher::new();
    (w.to_bits(), h.to_bits(), s.len()).hash(&mut m);
    for s in s {
        (s.c.0, s.c.1, s.c.2, s.c.3, s.e, &s.b, s.w.to_bits(), s.p.len()).hash(&mut m);
        s.p.iter().for_each(|p| p.to_bits().hash(&mut m));
    }
    m.finish()
}
fn outlined(l: &Layer) -> bool {
    l.kind == "draw" || l.kind == "shape" && (l.shape == "ring" || l.lw > 0.0 && l.line.3 > 0)
}

/// The keyframes of a ready motion for a layer at rest. `mid` is the point that everything turns and grows around, `r` the box of all layers that move together.
#[allow(clippy::too_many_arguments)]
fn motion(m: &str, much: f32, often: i32, dur: i32, l: &Layer, mid: Pos2, r: Rect, page: f32) -> Vec<(&'static str, Vec<Key>)> {
    let n = often.max(1);
    let one = dur as f32 / n as f32;
    let when = |i: i32, f: f32| ((i as f32 + f) * one).round() as i32;
    // the same steps in every round: when (0..1), how much, and how it goes on from there
    let round = |v: &[(f32, f32)], e: Ease, to: &dyn Fn(f32) -> f32| -> Vec<Key> {
        let mut k: Vec<Key> = (0..n).flat_map(|i| v.iter().map(move |(f, x)| (i, *f, *x))).map(|(i, f, x)| Key(when(i, f), to(x), e)).collect();
        k.push(Key(dur, to(v[0].1), e));
        k
    };
    let d = vec2(l.x, l.y) - mid.to_vec2();
    // grown by `s` and turned by `a` degrees around the middle
    let at = |s: f32, a: f32| {
        let (sn, cs) = a.to_radians().sin_cos();
        mid + vec2(d.x * cs - d.y * sn, d.x * sn + d.y * cs) * s
    };
    let apart = d.length() > 0.5;
    let grow = |v: &[(f32, f32)], by: f32| {
        let mut out = vec![("sx", round(v, Ease::Smooth, &|x| l.sx * (1.0 + x * by))), ("sy", round(v, Ease::Smooth, &|x| l.sy * (1.0 + x * by)))];
        if apart {
            out.push(("x", round(v, Ease::Smooth, &|x| at(1.0 + x * by, 0.0).x)));
            out.push(("y", round(v, Ease::Smooth, &|x| at(1.0 + x * by, 0.0).y)));
        }
        out
    };
    match m {
        "float" => vec![("y", round(&[(0.0, 0.0), (0.5, 1.0)], Ease::Smooth, &|x| l.y - x * r.height() * 0.1 * much))],
        "breathe" => grow(&[(0.0, 0.0), (0.5, 1.0)], 0.12 * much),
        "beat" => grow(&[(0.0, 0.0), (0.14, 1.0), (0.28, 0.0), (0.42, 0.65), (0.6, 0.0)], 0.16 * much),
        "sway" => {
            let a = 12.0 * much;
            if !apart {
                return vec![("r", round(&[(0.0, 0.0), (0.25, 1.0), (0.75, -1.0)], Ease::Smooth, &|x| l.r + x * a))];
            }
            // what moves together has to go round the middle in small steps
            let v: Vec<(f32, f32)> = (0..16).map(|i| i as f32 / 16.0).map(|f| (f, (f * std::f32::consts::TAU).sin())).collect();
            vec![("r", round(&v, Ease::Even, &|x| l.r + x * a)), ("x", round(&v, Ease::Even, &|x| at(1.0, x * a).x)), ("y", round(&v, Ease::Even, &|x| at(1.0, x * a).y))]
        }
        "spin" => {
            let mut out = vec![("r", vec![Key(0, l.r, Ease::Even), Key(dur, l.r + 360.0 * n as f32, Ease::Even)])];
            if apart {
                // round a circle in small steps
                let steps = 24 * n;
                for (p, y) in [("x", false), ("y", true)] {
                    let v = |i: i32| {
                        let q = at(1.0, 360.0 * i as f32 / 24.0);
                        if y { q.y } else { q.x }
                    };
                    out.push((p, (0..=steps).map(|i| Key((dur as f32 * i as f32 / steps as f32).round() as i32, v(i), Ease::Even)).collect()));
                }
            }
            out
        }
        "shake" => {
            let v = [(0.0, 0.0), (0.05, 1.0), (0.12, -1.0), (0.19, 0.8), (0.26, -0.6), (0.33, 0.3), (0.4, 0.0)];
            vec![("x", round(&v, Ease::Smooth, &|x| l.x + x * r.width().min(page) * 0.05 * much))]
        }
        "blink" => vec![("o", round(&[(0.0, 0.0), (0.5, 1.0)], Ease::Smooth, &|x| l.o * (1.0 - x * 0.8 * much).max(0.0)))],
        "in" => {
            let from = l.x - (r.max.x + 8.0).max(0.0);
            vec![("x", vec![Key(0, from, Ease::END), Key((dur as f32 * 0.25) as i32, l.x, Ease::Smooth)])]
        }
        "fade" => vec![("o", vec![Key(0, 0.0, Ease::Smooth), Key((dur as f32 * 0.3) as i32, l.o, Ease::Smooth)])],
        "draw" => vec![("t1", vec![Key(0, 0.0, Ease::Smooth), Key((dur as f32 * 0.7) as i32, l.t1, Ease::Smooth)])],
        _ => vec![],
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn motions_end_where_they_begin() {
        let mut l = Layer::new(1, "shape", "", 300.0, 400.0, 100.0, 80.0);
        (l.r, l.o) = (15.0, 0.9);
        let r = Rect::from_min_max(pos2(250.0, 360.0), pos2(350.0, 440.0));
        for (m, w) in MOTIONS.into_iter().zip(MOTION_WORDS) {
            assert_eq!(format!("mo_{m}"), w);
            for often in [1, 3] {
                for mid in [pos2(300.0, 400.0), pos2(500.0, 500.0)] {
                    let k = motion(m, 1.0, often, 4000, &l, mid, r, 1080.0);
                    assert_eq!(k.is_empty(), m == "none");
                    let mut q = l.clone();
                    for (p, v) in k {
                        assert!(v.is_sorted_by(|a, b| a.0 < b.0), "{m} {p} {v:?}");
                        assert_eq!((v[0].0, v.len() > 1), (0, true));
                        q.keys.insert(p.into(), v);
                    }
                    let (a, b) = (q.place(4000), l.place(0));
                    let turn = (a.r - b.r).rem_euclid(360.0);
                    assert!((a.x - b.x).abs() < 0.01 && (a.y - b.y).abs() < 0.01 && (a.sx - b.sx).abs() < 1e-4 && (a.o - b.o).abs() < 1e-4, "{m} {a:?}");
                    assert!(turn < 0.01 || turn > 359.99, "{m} {turn}");
                    // everything keeps its distance from the middle, however it turns
                    if matches!(m, "spin" | "sway") {
                        for t in (0..4000).step_by(170) {
                            let p = q.place(t);
                            let (d, e) = (pos2(p.x, p.y).distance(mid), pos2(l.x, l.y).distance(mid));
                            assert!((d - e).abs() < e * 0.02 + 0.01, "{m} at {t}: {d} {e}");
                        }
                    }
                }
            }
        }
        // the frame of a page is written and read again with all of it
        let mut d = Doc::new("", "paper", 1080.0, 2340.0);
        for (p, v) in motion("sway", 1.0, 2, 4000, &l, pos2(500.0, 500.0), r, 1080.0) {
            l.keys.insert(p.into(), v);
        }
        d.layers.push(l);
        assert_eq!(Doc::parse(&d.text()).unwrap().layers[0].place(1234), d.layers[0].place(1234));
    }
}
