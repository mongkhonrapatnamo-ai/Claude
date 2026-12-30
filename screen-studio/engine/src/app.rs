//! The Rust prototype's pages: screen, library, studio, connect. The studio's editor is in edit.rs.

use crate::{
    doc::Doc,
    edit::Editor,
    gpu::{Gpu, Tex},
    kit::*,
    live::{self, Facts},
    page::{self, Eye, Stage, Target},
    raster::Pic,
};
use egui::{Align2, Color32, Pos2, Rect, Sense, Stroke, StrokeKind, Ui, Vec2, pos2, vec2};
use serde_json::{Value, json};
use std::{
    collections::{HashMap, HashSet, VecDeque},
    path::{Path, PathBuf},
    sync::{Arc, Mutex, mpsc},
    time::UNIX_EPOCH,
};

#[derive(Clone)]
pub struct Item {
    pub id: String,
    pub name: String,
    pub kind: String,
    pub w: f32,
    pub h: f32,
    pub moves: bool,
    pub solid: bool,
    pub changed: u64,
}

#[derive(Default, Clone)]
pub struct Chosen {
    pub home: String,
    pub lock: String,
    pub last: String,
}

#[derive(Clone, PartialEq)]
enum Sheet {
    None,
    Pick(&'static str),
    Item(String),
    Delete(String),
}

/// A project that plays in a small window of its own.
struct Show {
    id: String,
    stamp: u64,
    doc: Doc,
    stage: Stage,
    tex: Tex,
    tid: egui::TextureId,
    from: f64,
    want: bool,
}

pub struct App {
    pub gpu: Arc<Gpu>,
    pub ctx: egui::Context,
    render: egui_wgpu::Renderer,
    pub kit: Kit,
    files: PathBuf,
    pub size: (u32, u32),
    pub density: f32,
    pub top: f32,
    pub bottom: f32,
    events: Vec<egui::Event>,
    finger: Option<i32>,
    pub(crate) held: i32,
    pub out: VecDeque<String>,
    tab: usize,
    sheet: Sheet,
    filter: String,
    pub items: Vec<Item>,
    pub chosen: Chosen,
    thumbs: Thumbs,
    shows: [Option<Show>; 2],
    pub editor: Option<Editor>,
    toast: Option<(String, f64)>,
    step: usize,
    what: String,
    pub scroll: Option<(Vec<PathBuf>, f32)>,
    now: f64,
    /// sent once the editor is closed
    pub after: Option<Value>,
}

/// Which designs may go where.
fn fits(i: &Item, slot: &str) -> bool {
    match slot {
        "home" | "lock" => i.kind == "paper",
        "icon" => i.kind == "icon",
        _ => i.kind == "widget",
    }
}

pub fn changed(p: &Path) -> u64 {
    std::fs::metadata(p).and_then(|m| m.modified()).ok().and_then(|t| t.duration_since(UNIX_EPOCH).ok()).map_or(0, |d| d.as_millis() as u64)
}

// ------------------------------------------------------------------------------------------------ small pictures

struct Job {
    key: String,
    stamp: u64,
    path: PathBuf,
    project: bool,
}
type Ready = (String, u64, Option<Pic>);
struct Thumb {
    stamp: u64,
    tex: Option<(Tex, egui::TextureId)>,
    used: u64,
}
/// Small pictures are read and drawn by two helpers in the background and kept while they are in sight.
struct Thumbs {
    jobs: mpsc::Sender<Job>,
    ready: mpsc::Receiver<Ready>,
    have: HashMap<String, Thumb>,
    waiting: HashSet<String>,
    turn: u64,
}

fn small(gpu: &Gpu, dir: &Path, stamp: u64) -> Option<Pic> {
    let f = dir.join("thumb.png");
    if changed(&f) >= stamp
        && let Ok(b) = std::fs::read(&f)
        && let Ok(p) = Pic::from_file(&b)
    {
        return Some(p);
    }
    let d = Doc::parse(&std::fs::read_to_string(dir.join("project.json")).ok()?).ok()?;
    let k = (360.0 / d.w).min(780.0 / d.h);
    let p = page::picture(gpu, dir, &d, ((d.w * k) as u32).max(1), ((d.h * k) as u32).max(1), d.dur as i64 / 5, &Facts::still()).ok()?;
    if let Ok(b) = p.png() {
        let t = dir.join("thumb.tmp");
        if std::fs::write(&t, b).is_ok() {
            let _ = std::fs::rename(&t, &f);
        }
    }
    Some(p)
}

impl Thumbs {
    fn new(gpu: Arc<Gpu>) -> Self {
        let (jobs, inbox) = mpsc::channel::<Job>();
        let (done, ready) = mpsc::channel();
        let inbox = Arc::new(Mutex::new(inbox));
        for _ in 0..2 {
            let (i, d, g) = (inbox.clone(), done.clone(), gpu.clone());
            std::thread::spawn(move || {
                loop {
                    let Ok(j) = i.lock().unwrap().recv() else { return };
                    let p = if j.project { small(&g, &j.path, j.stamp) } else { std::fs::read(&j.path).ok().and_then(|b| Pic::from_file(&b).ok()) };
                    if d.send((j.key, j.stamp, p)).is_err() {
                        return;
                    }
                }
            });
        }
        Thumbs { jobs, ready, have: HashMap::new(), waiting: HashSet::new(), turn: 0 }
    }
    fn get(&mut self, key: &str, stamp: u64, path: impl FnOnce() -> PathBuf, project: bool) -> Option<(egui::TextureId, Vec2)> {
        let t = self.turn;
        let e = self.have.get_mut(key);
        if e.as_ref().is_none_or(|e| e.stamp != stamp) && self.waiting.insert(key.into()) {
            let _ = self.jobs.send(Job { key: key.into(), stamp, path: path(), project });
        }
        e.and_then(|e| {
            e.used = t;
            e.tex.as_ref().map(|(x, i)| (*i, vec2(x.w as f32, x.h as f32)))
        })
    }
    fn collect(&mut self, gpu: &Gpu, r: &mut egui_wgpu::Renderer) {
        self.turn += 1;
        let mut n = 0;
        while n < 6
            && let Ok((k, stamp, p)) = self.ready.try_recv()
        {
            n += 1;
            self.waiting.remove(&k);
            let tex = p.map(|p| {
                let t = gpu.tex(&p);
                let i = r.register_native_texture(&gpu.device, &t.v, wgpu::FilterMode::Linear);
                (t, i)
            });
            if let Some(Thumb { tex: Some((_, i)), .. }) = self.have.insert(k, Thumb { stamp, tex, used: self.turn }) {
                r.free_texture(&i);
            }
        }
        if self.have.len() > 90 {
            let mut u: Vec<(u64, String)> = self.have.iter().map(|(k, v)| (v.used, k.clone())).collect();
            u.sort();
            for (_, k) in u.into_iter().take(self.have.len() - 90) {
                if let Some(Thumb { tex: Some((_, i)), .. }) = self.have.remove(&k) {
                    r.free_texture(&i);
                }
            }
        }
    }
}

// ------------------------------------------------------------------------------------------------ the app

impl App {
    pub fn new(gpu: Arc<Gpu>, format: wgpu::TextureFormat, files: PathBuf, words: &str, icons: &str) -> App {
        let ctx = egui::Context::default();
        style(&ctx);
        let render = egui_wgpu::Renderer::new(&gpu.device, format, Default::default());
        let mut a = App {
            thumbs: Thumbs::new(gpu.clone()),
            gpu,
            ctx,
            render,
            kit: Kit::new(words, icons),
            files,
            size: (1080, 2340),
            density: 2.625,
            top: 0.0,
            bottom: 0.0,
            events: vec![],
            finger: None,
            held: 0,
            out: VecDeque::new(),
            tab: 0,
            sheet: Sheet::None,
            filter: "all".into(),
            items: vec![],
            chosen: Chosen::default(),
            shows: [None, None],
            editor: None,
            toast: None,
            step: 0,
            what: "paper".into(),
            scroll: None,
            now: 0.0,
            after: None,
        };
        a.reload();
        a
    }
    pub fn dir(&self, id: &str) -> PathBuf {
        self.files.join("library").join(id)
    }
    pub fn cmd(&mut self, v: Value) {
        self.out.push_back(v.to_string());
    }

    pub fn reload(&mut self) {
        let mut v: Vec<Item> = std::fs::read_dir(self.files.join("library"))
            .into_iter()
            .flatten()
            .flatten()
            .filter_map(|e| {
                let f = e.path().join("project.json");
                let d = Doc::parse(&std::fs::read_to_string(&f).ok()?).ok()?;
                Some(Item {
                    id: e.file_name().into_string().ok()?,
                    moves: d.moves(),
                    solid: d.layers.iter().any(|l| l.model.is_some()),
                    name: d.name,
                    kind: d.kind,
                    w: d.w,
                    h: d.h,
                    changed: changed(&f),
                })
            })
            .collect();
        v.sort_by_key(|i| std::cmp::Reverse(i.changed));
        self.items = v;
    }

    /// Things that happened on the Android side.
    pub fn event(&mut self, s: &str) {
        let Ok(v) = serde_json::from_str::<Value>(s) else { return };
        let t = |k: &str| v[k].as_str().unwrap_or_default().to_string();
        if v["lang"].is_string() {
            self.kit.thai = v["lang"] == "th";
            self.chosen = Chosen { home: t("home"), lock: t("lock"), last: t("last") };
        }
        if v["facts"].is_object() {
            live::told(&v["facts"].to_string());
        }
        if v["open"].is_string() {
            self.reload();
            let id = t("open");
            if self.editor.as_ref().is_some_and(|e| e.id == id) {
                if let Some(e) = &mut self.editor {
                    e.again(&self.files);
                }
            } else {
                self.open(&id);
            }
        }
        if v["library"].is_boolean() {
            self.reload();
        }
        if v["toast"].is_string() {
            self.toast = Some((t("toast"), self.now + 3.0));
        }
        if v["typed"].is_string()
            && let Some(e) = &mut self.editor
        {
            e.typed(&t("typed"), v["done"] == true);
        }
        if v["back"].is_boolean() {
            self.back();
        }
        if v["pause"].is_boolean() {
            if let Some(e) = &mut self.editor {
                e.save(&self.files);
            }
            self.rest();
        }
    }

    /// Makes a drawn picture usable in the interface; lets go of the one it replaces.
    pub fn native(&mut self, old: Option<egui::TextureId>, v: &wgpu::TextureView) -> egui::TextureId {
        if let Some(o) = old {
            self.render.free_texture(&o);
        }
        self.render.register_native_texture(&self.gpu.device, v, wgpu::FilterMode::Linear)
    }

    fn back(&mut self) {
        if self.sheet != Sheet::None {
            self.sheet = Sheet::None;
        } else if let Some(e) = &mut self.editor {
            if !e.back() {
                self.leave();
            }
        } else if self.tab != 0 {
            self.tab = 0;
        } else {
            self.cmd(json!({"do": "leave"}));
        }
    }

    pub fn open(&mut self, id: &str) {
        self.sheet = Sheet::None;
        match Editor::open(&self.files, id) {
            Ok(e) => {
                self.editor = Some(e);
                self.chosen.last = id.into();
                self.cmd(json!({"do": "state", "last": id}));
            }
            Err(_) => self.toast = Some((self.kit.w("bad_file").into(), self.now + 3.0)),
        }
    }
    /// Nobody looks at the app: lets go of the pictures that are quickly made again.
    pub fn rest(&mut self) {
        for s in self.shows.iter_mut().filter_map(|s| s.take()) {
            self.render.free_texture(&s.tid);
        }
        for (_, t) in self.thumbs.have.drain() {
            if let Some((_, i)) = t.tex {
                self.render.free_texture(&i);
            }
        }
    }
    pub fn leave(&mut self) {
        if let Some(mut e) = self.editor.take() {
            e.save(&self.files);
            if let Some(i) = e.tid {
                self.render.free_texture(&i);
            }
            self.cmd(json!({"do": "saved", "id": e.id}));
            self.reload();
        }
        if let Some(v) = self.after.take() {
            self.cmd(v);
        }
    }
    pub fn files(&self) -> &Path {
        &self.files
    }
    /// Nothing is still being read in the background.
    pub fn ready(&self) -> bool {
        self.thumbs.waiting.is_empty()
    }
    pub fn say(&mut self, t: String) {
        self.toast = Some((t, self.now + 1.6));
    }
    pub fn use_paper(&mut self, id: &str) {
        self.chosen.home = id.into();
        self.tab = 0;
        self.cmd(json!({"do": "state", "home": id}));
    }

    /// `held`: for how long the finger has been down, in milliseconds of the phone's own clock.
    pub fn touch(&mut self, id: i32, phase: i32, held: i32, x: f32, y: f32) {
        use egui::{Event as E, PointerButton::Primary as B, TouchPhase as P};
        let pos = pos2(x, y) / self.density;
        self.events.push(E::Touch {
            device_id: egui::TouchDeviceId(0),
            id: egui::TouchId(id as u64),
            phase: [P::Start, P::Move, P::End, P::Cancel][phase.clamp(0, 3) as usize],
            pos,
            force: None,
        });
        if self.finger.is_some_and(|f| f != id) || (self.finger.is_none() && phase != 0) {
            return;
        }
        match phase {
            0 => {
                self.finger = Some(id);
                self.events.push(E::PointerMoved(pos));
                self.events.push(E::PointerButton { pos, button: B, pressed: true, modifiers: Default::default() });
            }
            1 => self.events.push(E::PointerMoved(pos)),
            2 => {
                self.finger = None;
                self.held = held;
                self.events.push(E::PointerButton { pos, button: B, pressed: false, modifiers: Default::default() });
                self.events.push(E::PointerGone);
            }
            _ => {
                self.finger = None;
                self.events.push(E::PointerGone);
            }
        }
    }
    /// What the fingers did since the last picture. A finger coming down and going up again belongs in two pictures: when one took long, a quick tap would be lost otherwise.
    fn fingers(&mut self) -> Vec<egui::Event> {
        use egui::Event as E;
        let mut now = std::mem::take(&mut self.events);
        let second = now.iter().enumerate().filter(|(_, e)| matches!(e, E::PointerButton { .. })).map(|(n, _)| n).nth(1);
        let gone = now.iter().position(|e| matches!(e, E::PointerGone)).map(|n| n + 1);
        if let Some(n) = second.into_iter().chain(gone).min() {
            self.events = now.split_off(n);
        }
        now
    }

    /// Draws one picture of the app. Gives the seconds until the next one is needed (infinite = nothing moves).
    pub fn frame(&mut self, target: &wgpu::TextureView, now: f64) -> f64 {
        self.now = now;
        self.thumbs.collect(&self.gpu, &mut self.render);
        let ppp = self.density;
        let events = self.fingers();
        let lost = events.iter().any(|e| matches!(e, egui::Event::PointerGone)) && !events.iter().any(|e| matches!(e, egui::Event::PointerButton { pressed: false, .. })); // the phone took the finger away from us
        let mut raw = egui::RawInput {
            screen_rect: Some(Rect::from_min_size(Pos2::ZERO, vec2(self.size.0 as f32, self.size.1 as f32) / ppp)),
            time: Some(now),
            events,
            focused: true,
            max_texture_side: Some(self.gpu.device.limits().max_texture_dimension_2d as usize),
            ..Default::default()
        };
        raw.viewports.entry(egui::ViewportId::ROOT).or_default().native_pixels_per_point = Some(ppp);
        let ctx = self.ctx.clone();
        let mut full = ctx.run_ui(raw, |ui| self.pages(ui));
        if lost {
            ctx.stop_dragging();
            if let Some(e) = &mut self.editor {
                e.lost();
            }
        }
        for (id, all) in &full.textures_delta.set {
            for d in all {
                self.render.update_texture(&self.gpu.device, &self.gpu.queue, *id, d);
            }
        }
        let mut enc = self.gpu.device.create_command_encoder(&Default::default());
        let facts = live::facts();
        let mut busy = false;
        for s in self.shows.iter_mut().flatten() {
            if s.want {
                s.want = false;
                busy |= s.doc.moves();
                let ms = ((now - s.from) * 1000.0) as i64;
                let eye = Eye::cover(&s.doc, s.tex.w as f32, s.tex.h as f32);
                s.stage.draw(&self.gpu, &mut enc, &Target::canvas(&s.tex), &s.doc, ms, s.doc.wrap(ms), eye, &facts);
                busy |= s.stage.waiting();
            }
        }
        if let Some(e) = &mut self.editor {
            busy |= e.paint(&self.gpu, &mut enc, &facts);
        }
        let jobs = ctx.tessellate(full.shapes, full.pixels_per_point);
        let sd = egui_wgpu::ScreenDescriptor { size_in_pixels: [self.size.0, self.size.1], pixels_per_point: full.pixels_per_point };
        let more = self.render.update_buffers(&self.gpu.device, &self.gpu.queue, &mut enc, &jobs, &sd);
        {
            let ps = enc.begin_render_pass(&wgpu::RenderPassDescriptor {
                label: Some("app"),
                color_attachments: &[Some(wgpu::RenderPassColorAttachment {
                    view: target,
                    depth_slice: None,
                    resolve_target: None,
                    ops: wgpu::Operations { load: wgpu::LoadOp::Clear(wgpu::Color::WHITE), store: wgpu::StoreOp::Store },
                })],
                ..Default::default()
            });
            self.render.render(&mut ps.forget_lifetime(), &jobs, &sd);
        }
        self.gpu.submit(more.into_iter().chain([enc.finish()]));
        for id in &full.textures_delta.free {
            self.render.free_texture(id);
        }
        full.textures_delta.clear();
        let wait = full.viewport_output.get(&egui::ViewportId::ROOT).map_or(f64::INFINITY, |v| v.repaint_delay.as_secs_f64());
        if busy || self.scroll.is_some() || !self.events.is_empty() {
            0.0
        } else if !self.thumbs.waiting.is_empty() {
            wait.min(0.016)
        } else if self.toast.is_some() {
            wait.min(0.2)
        } else {
            wait
        }
    }

    fn pages(&mut self, ui: &mut Ui) {
        let all = ui.max_rect();
        ui.painter().rect_filled(all, 0.0, WHITE);
        if let Some((pics, at)) = self.scroll.take() {
            let at = at + 0.0;
            self.bench(ui, all, &pics, at);
            self.scroll = Some((pics, at));
            return;
        }
        if let Some(mut e) = self.editor.take() {
            let go = e.ui(ui, self, all);
            self.editor = Some(e);
            if go {
                self.leave();
            }
            self.over(ui, all);
            return;
        }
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
            if a.clicked() {
                self.tab = i;
                if i == 1 {
                    self.reload();
                }
            }
        }
        self.over(ui, all);
    }

    fn scrolled(&mut self, ui: &mut Ui, f: impl FnOnce(&mut Self, &mut Ui)) {
        egui::ScrollArea::vertical().scroll_bar_visibility(egui::scroll_area::ScrollBarVisibility::AlwaysHidden).auto_shrink(false).show(ui, |ui| {
            f(self, ui);
            ui.add_space(28.0);
        });
    }

    fn item(&self, id: &str) -> Option<Item> {
        self.items.iter().find(|i| i.id == id).cloned()
    }

    fn thumb(&mut self, ui: &Ui, r: Rect, i: &Item, round: f32, fill: bool) {
        let dir = self.dir(&i.id);
        let p = ui.painter();
        let Some((t, s)) = self.thumbs.get(&i.id, i.changed, || dir, true) else { return };
        let (k, uv) = if fill {
            let k = (r.width() / s.x).max(r.height() / s.y);
            let v = r.size() / k / s;
            (r, Rect::from_center_size(pos2(0.5, 0.5), v))
        } else {
            let k = (r.width() / s.x).min(r.height() / s.y);
            (Rect::from_center_size(r.center(), s * k), Rect::from_min_max(Pos2::ZERO, pos2(1.0, 1.0)))
        };
        p.add(egui::epaint::RectShape::filled(k, radius(if fill { round } else { 0.0 }), WHITE).with_texture(t, uv));
    }

    // -------------------------------------------------------------------------------------------- screen

    fn screen(&mut self, ui: &mut Ui) {
        self.scrolled(ui, |a, ui| {
            // the clock on both pictures goes on even when nothing moves
            ui.ctx().request_repaint_after(std::time::Duration::from_secs(60 - std::time::SystemTime::now().duration_since(UNIX_EPOCH).map_or(0, |d| d.as_secs()) % 60));
            a.kit.title(ui, "your_screen");
            let w = (ui.available_width() - 16.0) / 2.0;
            let h = w * a.size.1 as f32 / a.size.0 as f32;
            let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), h), Sense::hover());
            for (i, k) in ["home", "lock"].into_iter().enumerate() {
                let q = Rect::from_min_size(r.min + vec2((w + 16.0) * i as f32, 0.0), vec2(w, h));
                let hit = ui.interact(q, id(("show", i)), Sense::click());
                let which = if i == 0 { a.chosen.home.clone() } else { a.chosen.lock.clone() };
                ui.painter().rect_filled(q, radius(26.0), BACK);
                if ui.is_rect_visible(q) {
                    a.live(ui, q, i, &which);
                }
                let p = ui.painter();
                p.rect_stroke(q, radius(26.0), Stroke::new(1.0, LINE), StrokeKind::Inside);
                if i == 1 {
                    let n = live::facts().now;
                    let c = Color32::from_rgba_unmultiplied(16, 21, 28, 200);
                    p.text(pos2(q.center().x, q.min.y + h * 0.155), Align2::CENTER_CENTER, format!("{:02}:{:02}", n.h, n.mi), font(w * 0.24, 500), c);
                } else {
                    let s = w * 0.155;
                    for j in 0..4 {
                        let c = pos2(q.min.x + w * (0.16 + 0.227 * j as f32), q.max.y - w * 0.2);
                        p.rect_filled(Rect::from_center_size(c, Vec2::splat(s)), radius(s * 0.3), Color32::from_white_alpha(150));
                    }
                }
                if hit.clicked() {
                    a.sheet = Sheet::Pick(k);
                }
            }
            ui.add_space(8.0);
            let (l, _) = ui.allocate_exact_size(vec2(ui.available_width(), 22.0), Sense::hover());
            for (i, k) in ["home", "lock"].into_iter().enumerate() {
                let c = pos2(l.min.x + w / 2.0 + (w + 16.0) * i as f32, l.center().y);
                ui.painter().text(c, Align2::CENTER_CENTER, a.kit.w(k), font(13.5, 500), SOFT);
            }
            ui.add_space(12.0);
            let full = ui.available_width();
            if a.kit.pill(ui, a.kit.w("set_paper"), "check", true, full) {
                let c = a.chosen.clone();
                a.cmd(json!({"do": "paper", "home": c.home, "lock": c.lock}));
            }
            ui.add_space(10.0);
            a.kit.say(ui, a.kit.w("paper_note"), 13.5, 400, SOFT);
            a.kit.section(ui, "widgets");
            for (k, icon) in [("clock", "clock"), ("icon", "app"), ("move", "moving")] {
                let (r, _) = ui.allocate_exact_size(vec2(full, 92.0), Sense::hover());
                let pic = Rect::from_min_size(r.min, vec2(128.0, 92.0));
                let hit = ui.interact(pic, id(("w", k)), Sense::click());
                ui.painter().rect_filled(pic, radius(18.0), BACK);
                let first = match k {
                    "clock" => "clock",
                    "icon" => "coral",
                    _ => "sway",
                };
                let it = a.item(&a.widget(k)).or_else(|| a.item(first));
                if let Some(i) = &it {
                    a.thumb(ui, pic.shrink(9.0), i, 0.0, false);
                }
                if hit.clicked() {
                    a.sheet = Sheet::Pick(match k {
                        "clock" => "clock",
                        "icon" => "icon",
                        _ => "move",
                    });
                }
                let word = a
                    .kit
                    .w(match k {
                        "clock" => "w_clock",
                        "icon" => "w_icon",
                        _ => "w_move",
                    })
                    .to_string();
                a.kit.icon(ui.painter(), icon, pos2(pic.max.x + 26.0, r.min.y + 24.0), 20.0, SEA);
                ui.painter().text(pos2(pic.max.x + 42.0, r.min.y + 24.0), Align2::LEFT_CENTER, &word, font(15.5, 600), INK);
                let b = Rect::from_min_size(pos2(pic.max.x + 14.0, r.max.y - 46.0), vec2(r.max.x - pic.max.x - 14.0, 48.0));
                let put = a.kit.w("put").to_string();
                if ui.scope_builder(egui::UiBuilder::new().max_rect(b), |ui| a.kit.pill(ui, &put, "plus", false, b.width())).inner
                    && let Some(i) = it
                {
                    a.cmd(json!({"do": "pin", "kind": k, "project": i.id}));
                }
                ui.add_space(14.0);
            }
            ui.add_space(12.0);
            let half = (full - 12.0) / 2.0;
            ui.horizontal(|ui| {
                if a.kit.pill(ui, a.kit.w("draw_new"), "brush", true, half) {
                    a.tab = 2;
                }
                ui.add_space(12.0);
                if a.kit.pill(ui, a.kit.w("bring_in"), "bring", false, half) {
                    a.cmd(json!({"do": "pick", "into": ""}));
                }
            });
        });
    }

    fn widget(&self, k: &str) -> String {
        self.ctx.data(|d| d.get_temp::<String>(id(("design", k.to_string())))).unwrap_or_default()
    }

    fn live(&mut self, ui: &Ui, r: Rect, i: usize, which: &str) {
        let Some(it) = self.item(which) else { return };
        let (w, h) = ((r.width() * self.density) as u32, (r.height() * self.density) as u32);
        if self.shows[i].as_ref().is_none_or(|s| s.id != which || s.stamp != it.changed || s.tex.w != w || s.tex.h != h) {
            let Some(doc) = std::fs::read_to_string(self.dir(which).join("project.json")).ok().and_then(|t| Doc::parse(&t).ok()) else { return };
            let tex = self.gpu.canvas(w, h);
            let tid = self.render.register_native_texture(&self.gpu.device, &tex.v, wgpu::FilterMode::Linear);
            let stage = Stage::new(self.dir(which));
            if let Some(o) = self.shows[i].replace(Show { id: which.into(), stamp: it.changed, doc, stage, tex, tid, from: self.now, want: true }) {
                self.render.free_texture(&o.tid);
            }
        }
        let s = self.shows[i].as_mut().unwrap();
        s.want = true;
        ui.painter().add(egui::epaint::RectShape::filled(r, radius(26.0), WHITE).with_texture(s.tid, Rect::from_min_max(Pos2::ZERO, pos2(1.0, 1.0))));
    }

    // -------------------------------------------------------------------------------------------- library

    fn grid(&mut self, ui: &mut Ui, list: &[Item], columns: usize) -> Option<String> {
        let w = (ui.available_width() - 12.0 * (columns - 1) as f32) / columns as f32;
        let h = w * 1.5;
        let mut hit = None;
        for row in list.chunks(columns) {
            let (r, _) = ui.allocate_exact_size(vec2(ui.available_width(), h + 36.0), Sense::hover());
            if !ui.is_rect_visible(r) {
                continue;
            }
            for (j, i) in row.iter().enumerate() {
                let q = Rect::from_min_size(r.min + vec2((w + 12.0) * j as f32, 0.0), vec2(w, h));
                let a = ui.interact(q, id(("cell", &i.id)), Sense::click());
                let paper = i.kind == "paper";
                ui.painter().rect_filled(q, radius(18.0), if paper { BACK } else { FOAM });
                self.thumb(ui, if paper { q } else { q.shrink(10.0) }, i, 18.0, paper);
                let p = ui.painter();
                p.rect_stroke(q, radius(18.0), Stroke::new(1.0, LINE), StrokeKind::Inside);
                if i.moves {
                    let c = q.right_top() + vec2(-18.0, 18.0);
                    p.circle_filled(c, 11.0, Color32::from_white_alpha(225));
                    self.kit.icon(p, "play", c, 13.0, INK);
                }
                if i.id == self.chosen.home || i.id == self.chosen.lock {
                    let c = q.left_top() + vec2(18.0, 18.0);
                    p.circle_filled(c, 11.0, SEA);
                    self.kit.icon(p, "check", c, 14.0, WHITE);
                }
                let g = p.layout_no_wrap(i.name.clone(), font(13.0, 500), INK);
                let c = p.with_clip_rect(Rect::from_min_size(q.left_bottom(), vec2(w, 30.0)));
                c.galley(pos2(q.min.x + ((w - g.size().x) / 2.0).max(0.0), q.max.y + 7.0), g, INK);
                if a.clicked() {
                    hit = Some(i.id.clone());
                }
            }
        }
        hit
    }

    fn library(&mut self, ui: &mut Ui) {
        self.kit.title(ui, "library");
        let at = pos2(ui.max_rect().max.x - 16.0, ui.min_rect().min.y + 34.0);
        if self.kit.tap(ui, at, "bring", 24.0, INK, self.kit.w("bring_in")) {
            self.cmd(json!({"do": "pick", "into": ""}));
        }
        let names: Vec<(&str, String)> =
            [("all", "all"), ("paper", "papers"), ("widget", "widgets"), ("solid", "three")].map(|(k, w)| (k, self.kit.w(w).to_string())).to_vec();
        let refs: Vec<(&str, &str)> = names.iter().map(|(k, w)| (*k, w.as_str())).collect();
        if let Some(k) = self.kit.chips(ui, "filter", &refs, &self.filter) {
            self.filter = k;
        }
        ui.add_space(14.0);
        let list: Vec<Item> = self
            .items
            .iter()
            .filter(|i| match self.filter.as_str() {
                "all" => true,
                "solid" => i.solid,
                "widget" => i.kind != "paper",
                k => i.kind == k,
            })
            .cloned()
            .collect();
        self.scrolled(ui, |a, ui| {
            if list.is_empty() {
                ui.add_space(40.0);
                a.kit.say(ui, a.kit.w("empty"), 15.0, 500, SOFT);
            }
            if let Some(i) = a.grid(ui, &list, 3) {
                a.sheet = Sheet::Item(i);
            }
        });
    }

    /// 500 pictures that scroll by themselves, for measuring.
    fn bench(&mut self, ui: &mut Ui, all: Rect, pics: &[PathBuf], at: f32) {
        let w = (all.width() - SIDE * 2.0 - 24.0) / 3.0;
        let h = w * 1.5;
        let row = h + 36.0;
        let first = (at / row) as usize;
        for j in first..(first + (all.height() / row) as usize + 2) {
            for c in 0..3 {
                let n = (j * 3 + c) % pics.len();
                let q = Rect::from_min_size(pos2(SIDE + (w + 12.0) * c as f32, j as f32 * row - at), vec2(w, h));
                let path = pics[n].clone();
                ui.painter().rect_filled(q, radius(18.0), BACK);
                if let Some((t, s)) = self.thumbs.get(&format!("b{n}"), 1, || path, false) {
                    let k = (w / s.x).max(h / s.y);
                    ui.painter().add(egui::epaint::RectShape::filled(q, radius(18.0), WHITE).with_texture(t, Rect::from_center_size(pos2(0.5, 0.5), q.size() / k / s)));
                }
                ui.painter().rect_stroke(q, radius(18.0), Stroke::new(1.0, LINE), StrokeKind::Inside);
                ui.painter().text(pos2(q.center().x, q.max.y + 16.0), Align2::CENTER_CENTER, format!("Picture {}", n + 1), font(13.0, 500), INK);
            }
        }
    }

    // -------------------------------------------------------------------------------------------- studio

    fn studio(&mut self, ui: &mut Ui) {
        self.scrolled(ui, |a, ui| {
            a.kit.title(ui, "studio");
            let full = ui.available_width();
            if let Some(i) = a.item(&a.chosen.last) {
                let (r, hit) = ui.allocate_exact_size(vec2(full, 132.0), Sense::click());
                ui.painter().rect_filled(r, radius(20.0), FOAM);
                let q = Rect::from_min_size(r.min + vec2(14.0, 14.0), vec2(74.0, 104.0));
                let paper = i.kind == "paper";
                ui.painter().rect_filled(q, radius(12.0), WHITE);
                a.thumb(ui, if paper { q } else { q.shrink(6.0) }, &i, 12.0, paper);
                ui.painter().text(pos2(q.max.x + 16.0, r.center().y - 14.0), Align2::LEFT_CENTER, a.kit.w("go_on"), font(13.5, 500), SOFT);
                ui.painter().text(pos2(q.max.x + 16.0, r.center().y + 10.0), Align2::LEFT_CENTER, &i.name, font(19.0, 600), INK);
                a.kit.icon(ui.painter(), "next", pos2(r.max.x - 28.0, r.center().y), 24.0, SOFT);
                if hit.clicked() {
                    a.open(&i.id);
                }
            }
            a.kit.section(ui, "start_new");
            let (sw, sh) = a.size;
            for (k, word, icon, size) in [
                ("paper", "n_paper", "screen", format!("{sw} × {sh}")),
                ("wide", "n_wide", "rect", "4 × 2".into()),
                ("small", "n_small", "moving", "2 × 2".into()),
                ("icon", "n_icon", "app", "1 × 1".into()),
                ("three", "n_three", "cube", format!("{sw} × {sh}")),
            ] {
                let (r, hit) = ui.allocate_exact_size(vec2(full, 68.0), Sense::click());
                let p = ui.painter();
                if hit.is_pointer_button_down_on() {
                    p.rect_filled(r, radius(16.0), BACK);
                }
                let c = pos2(r.min.x + 26.0, r.center().y);
                p.rect_filled(Rect::from_center_size(c, Vec2::splat(46.0)), radius(14.0), FOAM);
                a.kit.icon(p, icon, c, 24.0, SEA);
                p.text(pos2(r.min.x + 64.0, r.center().y - 10.0), Align2::LEFT_CENTER, a.kit.w(word), font(16.0, 600), INK);
                p.text(pos2(r.min.x + 64.0, r.center().y + 12.0), Align2::LEFT_CENTER, size, font(13.0, 400), SOFT);
                a.kit.icon(p, "plus", pos2(r.max.x - 20.0, r.center().y), 22.0, SOFT);
                if hit.clicked() {
                    a.cmd(json!({"do": "new", "what": k}));
                }
            }
        });
    }

    // -------------------------------------------------------------------------------------------- connect

    fn connect(&mut self, ui: &mut Ui) {
        self.scrolled(ui, |a, ui| {
            a.kit.title(ui, "connect");
            let what = a.what.clone();
            let mut go = false;
            let mut pick = None;
            a.kit.card(ui, 18.0, |ui| {
                let k = &a.kit;
                k.say(ui, k.w("sheet_title"), 18.0, 600, INK);
                ui.add_space(6.0);
                k.say(ui, k.w("sheet_note"), 14.0, 400, SOFT);
                ui.add_space(12.0);
                let n: Vec<(&str, &str)> = [("paper", "n_paper"), ("wide", "n_wide"), ("small", "n_small"), ("icon", "n_icon")].map(|(i, w)| (i, k.w(w))).to_vec();
                pick = k.chips(ui, "sheet", &n, &what);
                ui.add_space(14.0);
                let w = ui.available_width();
                go = k.pill(ui, k.w("sheet"), "share", true, w);
            });
            if let Some(p) = pick {
                a.what = p;
            }
            if go {
                a.cmd(json!({"do": "sheet", "what": what}));
            }
            ui.add_space(14.0);
            let full = ui.available_width();
            if a.kit.pill(ui, a.kit.w("bring_in"), "bring", false, full) {
                a.cmd(json!({"do": "pick", "into": ""}));
            }
            ui.add_space(14.0);
            for (n, k) in [(1, "ibis"), (2, "blender"), (3, "block")] {
                let open = a.step == n;
                let mut hit = false;
                a.kit.card(ui, 18.0, |ui| {
                    let k2 = &a.kit;
                    let (r, h) = ui.allocate_exact_size(vec2(ui.available_width(), 26.0), Sense::click());
                    hit = h.clicked();
                    ui.painter().text(r.left_center(), Align2::LEFT_CENTER, k2.w(k), font(16.5, 600), INK);
                    k2.icon(ui.painter(), if open { "up" } else { "down" }, pos2(r.max.x - 12.0, r.center().y), 22.0, SOFT);
                    if open {
                        for i in 1..=3 {
                            let key = format!("{k}_{i}");
                            if k2.w(&key) == key {
                                continue;
                            }
                            ui.add_space(10.0);
                            let top = ui.cursor().min;
                            ui.painter().circle_filled(top + vec2(11.0, 11.0), 11.0, FOAM);
                            ui.painter().text(top + vec2(11.0, 11.0), Align2::CENTER_CENTER, i, font(12.5, 600), SEA);
                            let w = ui.available_width() - 34.0;
                            let t = k2.fit(ui, k2.w(&key), &font(14.0, 400), w);
                            let g = ui.painter().layout_no_wrap(t.to_string(), font(14.0, 400), SOFT);
                            ui.allocate_exact_size(vec2(1.0, g.size().y.max(22.0)), Sense::hover());
                            ui.painter().galley(top + vec2(34.0, 1.0), g, SOFT);
                        }
                    }
                });
                if hit {
                    a.step = if open { 0 } else { n };
                }
                ui.add_space(12.0);
            }
            a.kit.section(ui, "language");
            if let Some(l) = a.kit.segments(ui, &[("en", "English"), ("th", "ไทย")], if a.kit.thai { "th" } else { "en" }, full) {
                a.kit.thai = l == "th";
                a.cmd(json!({"do": "state", "lang": l}));
            }
            a.kit.section(ui, "about");
            for k in ["about_r", "about_all"] {
                a.kit.say(ui, a.kit.w(k), 14.0, 400, SOFT);
                ui.add_space(8.0);
            }
            let g = a.gpu.name();
            a.kit.say(ui, &format!("Saltpaper R 0.1  {g}"), 13.0, 400, SOFT);
            ui.add_space(12.0);
            if a.kit.pill(ui, a.kit.w("notices"), "info", false, full) {
                a.cmd(json!({"do": "notices"}));
            }
        });
    }

    // -------------------------------------------------------------------------------------------- things on top

    fn over(&mut self, ui: &mut Ui, all: Rect) {
        let open = self.sheet != Sheet::None;
        let f = self.ctx.animate_bool(id("sheet"), open);
        if open {
            let hit = ui.interact(all, id("dim"), Sense::click_and_drag());
            ui.painter().rect_filled(all, 0.0, Color32::from_black_alpha((90.0 * f) as u8));
            let h = match &self.sheet {
                Sheet::Pick(k) => {
                    let n = self.items.iter().filter(|i| fits(i, k)).count().max(1).div_ceil(3) as f32;
                    let w = (all.width() - SIDE * 2.0 - 24.0) / 3.0;
                    (26.0 + 46.0 + n * (w * 1.5 + 36.0) + 28.0).min(all.height() * 0.74)
                }
                Sheet::Item(_) => 424.0,
                _ => 212.0,
            } + self.bottom;
            let r = Rect::from_min_max(pos2(all.min.x, all.max.y - h * f), pos2(all.max.x, all.max.y - h * f + h));
            ui.painter().rect_filled(Rect::from_min_max(r.min, r.max + vec2(0.0, 30.0)), radius(28.0), WHITE);
            ui.painter().rect_filled(Rect::from_center_size(pos2(r.center().x, r.min.y + 11.0), vec2(38.0, 4.0)), radius(2.0), LINE);
            ui.interact(r, id("panel"), Sense::click_and_drag());
            let inner = Rect::from_min_max(r.min + vec2(SIDE, 26.0), r.max - vec2(SIDE, self.bottom));
            let sheet = self.sheet.clone();
            ui.scope_builder(egui::UiBuilder::new().max_rect(inner).id_salt("sheet"), |ui| {
                ui.set_clip_rect(inner.expand2(vec2(SIDE, 0.0)));
                match &sheet {
                    Sheet::Pick(k) => self.pick(ui, k),
                    Sheet::Item(i) => self.actions(ui, i),
                    Sheet::Delete(i) => self.sure(ui, i),
                    Sheet::None => {}
                }
            });
            if hit.clicked() {
                self.sheet = Sheet::None;
            }
        }
        if let Some((t, until)) = self.toast.clone() {
            if self.now > until {
                self.toast = None;
            } else {
                let p = ui.painter();
                let g = p.layout_no_wrap(t.replace('\u{200b}', ""), font(14.0, 500), WHITE);
                let r = Rect::from_center_size(pos2(all.center().x, all.max.y - self.bottom - 104.0), g.size() + vec2(36.0, 22.0));
                p.rect_filled(r, radius(22.0), INK);
                p.galley(r.center() - g.size() / 2.0, g, WHITE);
            }
        }
    }

    fn pick(&mut self, ui: &mut Ui, slot: &'static str) {
        self.kit.say(ui, self.kit.w("choose"), 20.0, 600, INK);
        ui.add_space(14.0);
        let list: Vec<Item> = self.items.iter().filter(|i| fits(i, slot)).cloned().collect();
        self.scrolled(ui, |a, ui| {
            if let Some(i) = a.grid(ui, &list, 3) {
                match slot {
                    "home" => {
                        a.chosen.home = i.clone();
                        a.cmd(json!({"do": "state", "home": i}));
                    }
                    "lock" => {
                        a.chosen.lock = i.clone();
                        a.cmd(json!({"do": "state", "lock": i}));
                    }
                    _ => {
                        a.ctx.data_mut(|d| d.insert_temp(id(("design", slot.to_string())), i));
                    }
                }
                a.sheet = Sheet::None;
            }
        });
    }

    fn actions(&mut self, ui: &mut Ui, which: &str) {
        let Some(i) = self.item(which) else {
            self.sheet = Sheet::None;
            return;
        };
        self.kit.say(ui, &i.name, 20.0, 600, INK);
        ui.add_space(8.0);
        let paper = i.kind == "paper";
        let full = ui.available_width();
        for (k, icon) in [("edit", "brush"), ("use", "check"), ("copy", "copy"), ("send", "send"), ("save_pic", "picture"), ("delete", "trash")] {
            let (r, a) = ui.allocate_exact_size(vec2(full, 58.0), Sense::click());
            let p = ui.painter();
            if a.is_pointer_button_down_on() {
                p.rect_filled(r, radius(14.0), BACK);
            }
            let c = if k == "delete" { Color32::from_rgb(0xc2, 0x3b, 0x1e) } else { INK };
            self.kit.icon(p, icon, pos2(r.min.x + 16.0, r.center().y), 23.0, c);
            p.text(pos2(r.min.x + 46.0, r.center().y), Align2::LEFT_CENTER, self.kit.w(k), font(16.0, 500), c);
            if !a.clicked() {
                continue;
            }
            let id = i.id.clone();
            self.sheet = Sheet::None;
            match k {
                "edit" => self.open(&id),
                "delete" => self.sheet = Sheet::Delete(id),
                "copy" => {
                    self.copy(&id);
                }
                "use" if paper => {
                    self.chosen.home = id.clone();
                    self.tab = 0;
                    self.cmd(json!({"do": "state", "home": id}));
                }
                "use" => {
                    let kind = if i.kind == "icon" {
                        "icon"
                    } else if i.moves {
                        "move"
                    } else {
                        "clock"
                    };
                    self.cmd(json!({"do": "pin", "kind": kind, "project": id}));
                }
                _ => self.cmd(json!({"do": k, "id": id})),
            }
        }
    }

    fn copy(&mut self, from: &str) {
        let n = format!("{:x}", std::time::SystemTime::now().duration_since(UNIX_EPOCH).map_or(0, |d| d.as_millis()));
        let (a, b) = (self.dir(from), self.dir(&n));
        let done = (|| -> std::io::Result<()> {
            std::fs::create_dir_all(b.join("assets"))?;
            for f in std::fs::read_dir(a.join("assets"))? {
                let f = f?;
                std::fs::copy(f.path(), b.join("assets").join(f.file_name()))?;
            }
            if let Ok(mut d) = Doc::parse(&std::fs::read_to_string(a.join("project.json"))?) {
                d.name += " 2";
                std::fs::write(b.join("project.json"), d.text())?;
            }
            Ok(())
        })();
        if done.is_err() {
            let _ = std::fs::remove_dir_all(&b);
        }
        self.reload();
    }

    fn sure(&mut self, ui: &mut Ui, which: &str) {
        self.kit.say(ui, self.kit.w("del_ask"), 20.0, 600, INK);
        ui.add_space(6.0);
        let name = self.item(which).map(|i| i.name).unwrap_or_default();
        self.kit.say(ui, &name, 15.0, 400, SOFT);
        ui.add_space(18.0);
        let half = (ui.available_width() - 12.0) / 2.0;
        ui.horizontal(|ui| {
            if self.kit.pill(ui, self.kit.w("cancel"), "", false, half) {
                self.sheet = Sheet::None;
            }
            ui.add_space(12.0);
            if self.kit.pill(ui, self.kit.w("delete"), "trash", true, half) {
                let _ = std::fs::remove_dir_all(self.dir(which));
                self.sheet = Sheet::None;
                self.reload();
                self.cmd(json!({"do": "deleted", "id": which}));
            }
        });
    }
}
