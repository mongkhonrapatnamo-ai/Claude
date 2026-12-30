//! The app itself: what is open, what the fingers do, and one picture after the other. What it looks like is in pages.rs, sheets.rs, framer.rs and edit.rs.

use crate::{
    ask,
    bring::{self, Got},
    doc::{Doc, Layer},
    edit::Editor,
    film,
    framer::Framer,
    gallery::{self, Gallery},
    gpu::{Gpu, Tex},
    kit::*,
    live,
    page::{Eye, Stage, Target},
    raster::Pic,
    setup::Setup,
    state::{self, State},
    store::{self, Item, Lib},
    words,
};
use egui::{Pos2, Rect, Response, Ui, Vec2, pos2, vec2};
use serde::Deserialize;
use serde_json::{Value, json};
use std::{
    collections::{BTreeMap, HashMap, HashSet, VecDeque},
    path::{Path, PathBuf},
    rc::Rc,
    sync::{Arc, Mutex, mpsc},
};

/// What slides over the pages from the bottom of the screen.
#[derive(Clone, PartialEq, Debug)]
pub enum Sheet {
    /// chooses a wallpaper for a screen
    Paper(state::Place),
    Item(String),
    Delete(Vec<String>),
    /// which ones take turns
    Turns,
    /// the time of the day one of them is for
    Time(String),
}
/// What happens once the editor is closed.
#[derive(Clone, PartialEq, Debug)]
pub enum After {
    Pin(String),
    Use(String),
}

/// What the phone tells about itself.
#[derive(Clone, Debug, Deserialize)]
#[serde(default)]
pub struct Phone {
    /// the wallpaper on the home screen is ours
    pub set: bool,
    /// how many pictures there are in the older wallpaper app
    pub walls: Option<i32>,
    /// the app that loads from links is there
    pub link: bool,
    /// the calendars on the phone may be read
    pub calendar: bool,
    /// the home screen can play small drawing programs, so that clocks with our own letters and hands go on by themselves
    pub plays: bool,
    pub version: String,
}

impl Default for Phone {
    fn default() -> Phone {
        Phone { set: false, walls: None, link: false, calendar: false, plays: true, version: String::new() }
    }
}

/// An app on this phone.
#[derive(Clone, Debug, Default)]
pub struct Other {
    pub pkg: String,
    pub label: String,
    /// changes when its picture was written
    pub icon: u64,
}

/// A design that plays in a window of its own on a page.
pub struct Show {
    pub id: String,
    stamp: u64,
    pub doc: Doc,
    stage: Stage,
    tex: Tex,
    tid: egui::TextureId,
    from: f64,
    seen: f64,
    want: bool,
    /// everything in it has been read
    drawn: bool,
}

/// What a helper has done.
pub enum Did {
    /// a file became something; who asked for it
    Got(String, Result<Got, String>),
    /// a design to show
    Open(String),
    Cmd(Value),
    /// key of a word
    Tell(&'static str),
    /// one more picture from the older wallpaper app
    Moved,
    /// a clip or GIF is made: what the phone has to do with it
    Film(Result<Value, String>),
    Nothing,
}
type Work = Box<dyn FnOnce() -> Did + Send>;

/// Several files on their way into the library.
#[derive(Default)]
struct Coming {
    tag: String,
    of: usize,
    done: usize,
    got: Vec<String>,
    bad: Vec<String>,
}

pub struct App {
    pub gpu: Arc<Gpu>,
    pub ctx: egui::Context,
    render: egui_wgpu::Renderer,
    pub kit: Rc<Kit>,
    pub(crate) files: PathBuf,
    /// of the window, in dots
    pub size: (u32, u32),
    pub density: f32,
    pub top: f32,
    pub bottom: f32,
    events: Vec<egui::Event>,
    finger: Option<i32>,
    /// every finger that is down
    pub(crate) fingers: BTreeMap<i32, Pos2>,
    pub(crate) held: i32,
    /// what the phone is asked to do
    pub out: VecDeque<String>,
    pub tab: usize,
    pub(crate) sheets: Vec<Sheet>,
    pub(crate) filter: String,
    lib: Lib,
    pub items: Vec<Item>,
    pub st: State,
    stamp: u64,
    pub phone: Phone,
    pub apps: Vec<Other>,
    pub(crate) thumbs: Thumbs,
    shows: BTreeMap<&'static str, Show>,
    pub editor: Option<Editor>,
    pub framer: Option<Framer>,
    pub setup: Option<Setup>,
    pub gallery: Option<Gallery>,
    toast: Option<(String, f64)>,
    work: mpsc::Sender<Work>,
    /// for helpers that take long and must not keep the others waiting
    ready_for: mpsc::Sender<Did>,
    pub(crate) film: Option<Arc<film::Way>>,
    done: mpsc::Receiver<Did>,
    pub(crate) busy: usize,
    coming: Option<Coming>,
    /// chosen in the library with a long press
    pub(crate) picks: Vec<String>,
    long: Option<egui::Id>,
    pub(crate) step: usize,
    pub(crate) what: String,
    pub(crate) search: String,
    pub now: f64,
    pub after: Option<After>,
    /// the design whose name is being typed
    pub(crate) naming: Option<String>,
    /// pictures that are still to come from the older wallpaper app, and how many there were
    pub(crate) moving: Option<(usize, usize)>,
}

// ------------------------------------------------------------------------------------------------ small pictures

/// What a small picture is made from.
pub(crate) enum From {
    /// a design in the library
    Design(String),
    File(PathBuf),
    /// a design that isn't written down: where its files are and how large the picture is, in dots
    Doc(Box<(Doc, PathBuf, (u32, u32))>),
}
struct Job {
    key: String,
    stamp: u64,
    from: From,
}
type Ready = (String, u64, Option<Pic>);
struct Thumb {
    stamp: u64,
    tex: Option<(Tex, egui::TextureId)>,
    used: u64,
}
/// Small pictures are read and drawn by two helpers in the background and kept while they are in sight.
pub(crate) struct Thumbs {
    jobs: mpsc::Sender<Job>,
    ready: mpsc::Receiver<Ready>,
    have: HashMap<String, Thumb>,
    waiting: HashSet<String>,
    turn: u64,
    /// how bright each one is, 0..1
    lights: HashMap<String, f32>,
}

impl Thumbs {
    fn new(gpu: Arc<Gpu>, files: &Path) -> Self {
        let (jobs, inbox) = mpsc::channel::<Job>();
        let (done, ready) = mpsc::channel();
        let inbox = Arc::new(Mutex::new(inbox));
        for _ in 0..2 {
            let (i, d, g, f) = (inbox.clone(), done.clone(), gpu.clone(), files.to_path_buf());
            std::thread::spawn(move || {
                loop {
                    let Ok(j) = i.lock().unwrap().recv() else { return };
                    let file = |p: PathBuf| std::fs::read(p).ok().and_then(|b| Pic::from_file(&b).ok());
                    let p = match j.from {
                        From::Design(id) => ask::thumb(&g, &f, &id).ok().and_then(file),
                        From::File(p) => file(p),
                        From::Doc(d) => {
                            let (doc, dir, (w, h)) = *d;
                            let f = live::Facts { sample: true, ..live::facts() };
                            crate::page::picture(&g, &dir, &doc, w.clamp(1, 2000), h.clamp(1, 2000), doc.dur as i64 / 5, &f)
                                .map_err(|e| log::warn!("{}: {e}", j.key))
                                .ok()
                        }
                    };
                    if d.send((j.key, j.stamp, p)).is_err() {
                        return;
                    }
                }
            });
        }
        Thumbs { jobs, ready, have: HashMap::new(), waiting: HashSet::new(), turn: 0, lights: HashMap::new() }
    }
    pub fn get(&mut self, key: &str, stamp: u64, from: impl FnOnce() -> From) -> Option<(egui::TextureId, Vec2)> {
        let t = self.turn;
        let e = self.have.get_mut(key);
        if e.as_ref().is_none_or(|e| e.stamp != stamp) && self.waiting.insert(key.into()) {
            let _ = self.jobs.send(Job { key: key.into(), stamp, from: from() });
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
                self.lights.insert(k.clone(), p.mean().light());
                let t = gpu.tex(&p);
                let i = r.register_native_texture(&gpu.device, &t.v, wgpu::FilterMode::Linear);
                (t, i)
            });
            if let Some(Thumb { tex: Some((_, i)), .. }) = self.have.insert(k, Thumb { stamp, tex, used: self.turn }) {
                r.free_texture(&i);
            }
        }
        if self.have.len() > 140 {
            let mut u: Vec<(u64, String)> = self.have.iter().map(|(k, v)| (v.used, k.clone())).collect();
            u.sort();
            for (_, k) in u.into_iter().take(self.have.len() - 140) {
                if let Some(Thumb { tex: Some((_, i)), .. }) = self.have.remove(&k) {
                    r.free_texture(&i);
                }
            }
        }
    }
}

// ------------------------------------------------------------------------------------------------ the app

impl App {
    pub fn new(gpu: Arc<Gpu>, format: wgpu::TextureFormat) -> App {
        let files = ask::home().files;
        let ctx = egui::Context::default();
        style(&ctx);
        let render = egui_wgpu::Renderer::new(&gpu.device, format, Default::default());
        let (work, inbox) = mpsc::channel::<Work>();
        let (tell, done) = mpsc::channel();
        let ready_for = tell.clone();
        std::thread::spawn(move || {
            for w in inbox {
                let d = std::panic::catch_unwind(std::panic::AssertUnwindSafe(w)).unwrap_or(Did::Tell("bad_file"));
                if tell.send(d).is_err() {
                    return;
                }
            }
        });
        App {
            thumbs: Thumbs::new(gpu.clone(), &files),
            gpu,
            ctx,
            render,
            kit: Rc::new(Kit::new()),
            files,
            size: (1080, 2340),
            density: 2.625,
            top: 0.0,
            bottom: 0.0,
            events: vec![],
            finger: None,
            fingers: BTreeMap::new(),
            held: 0,
            out: VecDeque::new(),
            tab: 0,
            sheets: vec![],
            filter: "all".into(),
            lib: Lib::default(),
            items: vec![],
            st: State::default(),
            stamp: 0,
            phone: Phone::default(),
            apps: vec![],
            shows: BTreeMap::new(),
            editor: None,
            framer: None,
            setup: None,
            gallery: None,
            toast: None,
            work,
            ready_for,
            film: None,
            done,
            busy: 0,
            coming: None,
            picks: vec![],
            long: None,
            step: 0,
            what: "paper".into(),
            search: String::new(),
            now: 0.0,
            after: None,
            naming: None,
            moving: None,
        }
    }
    pub fn files(&self) -> &Path {
        &self.files
    }
    pub fn dir(&self, id: &str) -> PathBuf {
        if id == gallery::NEW { gallery::table(&self.files) } else { store::dir(&self.files, id) }
    }
    pub fn cmd(&mut self, v: Value) {
        self.out.push_back(v.to_string());
    }
    pub fn item(&self, id: &str) -> Option<Item> {
        self.items.iter().find(|i| i.id == id).cloned()
    }
    /// Milliseconds on the clock of the wall.
    pub fn clock(&self) -> i64 {
        live::facts().now.millis()
    }

    /// Gives a longer piece of work to the helper. What it did comes back in [collect].
    pub fn job(&mut self, f: impl FnOnce() -> Did + Send + 'static) {
        self.busy += 1;
        let _ = self.work.send(Box::new(f));
    }
    /// Changes what is chosen; everybody who shows it hears about it.
    pub fn change(&mut self, f: impl FnOnce(&mut State)) {
        state::change(f);
        self.look();
    }
    /// Something was written into the library.
    pub fn refresh(&mut self) {
        state::touch();
        self.look();
    }
    /// The library or the choice may be different now.
    fn look(&mut self) {
        let s = state::stamp();
        if s == self.stamp {
            return;
        }
        let first = self.stamp == 0;
        self.stamp = s;
        self.st = state::get();
        if self.kit.thai != self.st.thai() {
            let mut k = Kit::new();
            k.thai = self.st.thai();
            self.kit = Rc::new(k);
        }
        self.items = self.lib.list(&self.files);
        if !first {
            self.cmd(json!({"do": "changed"}));
        }
    }

    /// Things that happened on the phone's side.
    pub fn event(&mut self, s: &str) {
        let Ok(v) = serde_json::from_str::<Value>(s) else { return };
        let t = |k: &str| v[k].as_str().unwrap_or_default().to_string();
        if v["facts"].is_object() {
            live::told(&v["facts"].to_string());
        }
        if v["phone"].is_object() {
            self.phone = serde_json::from_value(v["phone"].clone()).unwrap_or_default();
        }
        if v["library"].is_boolean() {
            state::touch();
        }
        if let Some(a) = v["apps"].as_array() {
            let s = |x: &Value| x.as_str().unwrap_or_default().to_string();
            self.apps = a.iter().map(|a| Other { pkg: s(&a[0]), label: s(&a[1]), icon: a[2].as_u64().unwrap_or(0) }).collect();
        }
        for p in v["icons"].as_array().into_iter().flatten() {
            if let Some(a) = self.apps.iter_mut().find(|a| Some(a.pkg.as_str()) == p.as_str()) {
                a.icon += 1;
            }
        }
        if v["setup"].is_object() {
            self.look();
            self.sheets.clear();
            let v = &v["setup"];
            let (n, kind) = (v["id"].as_i64().unwrap_or(0) as i32, v["kind"].as_str().unwrap_or("wide"));
            // an icon first has to know which app it opens
            (self.setup, self.gallery) = if kind == "icon" { (Some(Setup::new(n, self)), None) } else { (None, Some(Gallery::place(self, n, kind))) };
        }
        if v["open"].is_string() {
            state::touch();
            self.look();
            self.open(&t("open"));
        }
        // a widget with plans was tapped that may not look at them yet: the phone asks right away
        if v["allow"].is_string() {
            self.look();
            self.sheets.clear();
            (self.gallery, self.framer) = (None, None);
            self.leave();
            self.tab = 3;
            self.cmd(json!({"do": "allow", "what": t("allow")}));
        }
        if v["came"].is_string() {
            state::touch();
            self.look();
            self.came(&t("came"));
        }
        if v["toast"].is_string() {
            self.tell(&t("toast"));
        }
        if v["typed"].is_string() {
            let done = v["done"] == true;
            if let Some(i) = self.naming.clone() {
                if done {
                    self.naming = None;
                    self.rename(&i, &t("typed"));
                }
            } else if let Some(g) = self.gallery.as_mut().filter(|g| g.typing()) {
                g.typed(&t("typed"), done);
            } else if self.gallery.is_some() || self.setup.is_some() {
                self.search = t("typed");
            } else if let Some(e) = &mut self.editor {
                e.typed(&t("typed"), done);
            }
        }
        if v["picked"].is_object() {
            self.picked(&v["picked"]);
        }
        if v["walls"].is_string() {
            self.walls(&t("walls"));
        }
        if v["wall"].is_object() {
            self.wall(&v["wall"]);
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
        if self.sheets.pop().is_some() {
        } else if let Some(mut g) = self.gallery.take() {
            if g.back() {
                self.gallery = Some(g);
            } else {
                g.leave(self);
            }
        } else if self.framer.is_some() {
            self.framer = None;
        } else if let Some(s) = &mut self.setup {
            if !s.back() {
                self.setup = None;
                self.cmd(json!({"do": "setup", "ok": false}));
            }
        } else if let Some(e) = &mut self.editor {
            if !e.back() {
                self.leave();
            }
        } else if !self.picks.is_empty() {
            self.picks.clear();
        } else if self.tab != 0 {
            self.tab = 0;
        } else {
            self.cmd(json!({"do": "leave"}));
        }
    }

    // -------------------------------------------------------------------------------------------- opening and closing

    pub fn open(&mut self, id: &str) {
        self.sheets.clear();
        self.gallery = None;
        self.framer = None;
        if self.editor.as_ref().is_some_and(|e| e.id == id) {
            return;
        }
        self.leave();
        match Editor::open(&self.files, id) {
            Ok(e) => {
                self.editor = Some(e);
                let id = id.to_string();
                state::change(|s| s.last = id);
                (self.st, self.stamp) = (state::get(), state::stamp());
            }
            Err(e) => {
                log::warn!("open {id}: {e}");
                self.tell("bad_file");
            }
        }
    }
    /// Something new is in the library: a picture or clip is put into place first, everything else opens in the studio.
    pub fn came(&mut self, id: &str) {
        match self.item(id) {
            Some(i) if i.shot => {
                self.sheets.clear();
                self.framer = Framer::open(self, id, true);
            }
            Some(_) => self.open(id),
            None => self.tell("bad_file"),
        }
    }
    /// Nobody looks at the app: lets go of the pictures that are quickly made again.
    pub fn rest(&mut self) {
        for (_, s) in std::mem::take(&mut self.shows) {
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
            let changed = e.save(&self.files);
            if let Some(i) = e.tid {
                self.render.free_texture(&i);
            }
            if changed {
                state::touch();
                self.look();
                self.cmd(json!({"do": "saved", "id": e.id}));
            }
        }
        if let Some(a) = self.after.take() {
            self.then(a);
        }
    }
    /// Nothing is still being read or done in the background.
    pub fn ready(&self) -> bool {
        self.thumbs.waiting.is_empty() && self.busy == 0 && self.editor.as_ref().is_none_or(|e| !e.busy())
    }
    pub fn say(&mut self, t: String) {
        let long = 2.2 + t.chars().count() as f64 * 0.035;
        self.toast = Some((t, self.now + long));
    }
    /// Shows a short message by the key of its words.
    pub fn tell(&mut self, k: &str) {
        self.say(self.kit.w(k).to_string());
    }
    pub fn push(&mut self, s: Sheet) {
        self.sheets.push(s);
    }

    /// This wallpaper is wanted now.
    pub fn choose(&mut self, id: &str, place: state::Place) {
        let (id, now) = (id.to_string(), self.clock());
        self.change(|s| s.choose(&id, place, now));
        if self.phone.set {
            self.tell("set_done");
        } else {
            self.cmd(json!({"do": "paper"}));
        }
    }
    /// Asks for a place on the home screen. An icon first has to know which app it opens.
    pub fn pin(&mut self, id: &str) {
        let Some(i) = self.item(id) else { return };
        if i.kind == "icon" {
            self.sheets.clear();
            self.setup = Some(Setup::pin(self, &i.id));
        } else {
            self.cmd(json!({"do": "pin", "kind": store::nearest(i.w, i.h, &i.kind), "project": id}));
        }
    }
    fn rename(&mut self, id: &str, name: &str) {
        let name: String = name.trim().chars().take(60).collect();
        if name.is_empty() {
            return;
        }
        if let Ok(mut d) = store::load(&self.files, id)
            && d.name != name
        {
            d.name = name;
            if store::save(&self.files, id, &d).is_err() {
                return self.tell("no_room");
            }
            state::touch();
        }
    }
    /// The weather in a drawn scene; "" = as the season has it.
    pub(crate) fn weather(&mut self, id: &str, w: &str) {
        let Ok(mut d) = store::load(&self.files, id) else { return };
        for l in d.layers.iter_mut().filter(|l| l.kind == "scene") {
            l.d = w.into();
        }
        if store::save(&self.files, id, &d).is_err() {
            return self.tell("no_room");
        }
        state::touch();
        self.look();
        self.cmd(json!({"do": "saved", "id": id}));
    }
    pub fn delete(&mut self, ids: &[String]) {
        let now = self.clock();
        let rest: Vec<String> = self.items.iter().filter(|i| i.kind == "paper" && !ids.contains(&i.id)).map(|i| i.id.clone()).collect();
        for i in ids {
            store::delete(&self.files, i);
        }
        state::change(|s| {
            for i in ids {
                s.gone(i, rest.first().map(|s| s.as_str()), now);
            }
        });
        state::touch();
        self.look();
        self.cmd(json!({"do": "saved", "id": ""}));
    }
    /// Sends designs as files that can be opened again.
    pub fn send(&mut self, ids: Vec<String>) {
        let (files, out) = (self.files.clone(), ask::home().cache.join("out"));
        self.job(move || {
            let mut all = vec![];
            for i in ids {
                match store::pack(&files, &i, &out) {
                    Ok(p) => all.push(p.to_string_lossy().into_owned()),
                    Err(e) => log::warn!("pack {i}: {e}"),
                }
            }
            if all.is_empty() { Did::Tell("bad_file") } else { Did::Cmd(json!({"do": "share", "files": all, "mime": "application/zip"})) }
        });
    }
    pub fn copy(&mut self, id: &str) {
        let (files, id) = (self.files.clone(), id.to_string());
        self.job(move || match store::copy(&files, &id) {
            Ok(_) => {
                state::touch();
                Did::Tell("copied")
            }
            Err(e) => Did::Tell(if e == "too_many" { "too_many" } else { "no_room" }),
        });
    }
    /// A picture of the design in the phone's gallery.
    pub fn save_picture(&mut self, id: &str) {
        let (files, id, gpu) = (self.files.clone(), id.to_string(), self.gpu.clone());
        self.job(move || {
            let make = || -> Result<Value, String> {
                let d = store::load(&files, &id)?;
                let k = (3000.0 / d.w.max(d.h)).clamp(0.5, 2.0);
                let f = live::Facts { sample: true, ..live::facts() };
                let p = crate::page::picture(&gpu, &store::dir(&files, &id), &d, (d.w * k) as u32, (d.h * k) as u32, d.dur as i64 / 5, &f)?;
                let to = ask::home().cache.join("out");
                std::fs::create_dir_all(&to).map_err(|e| e.to_string())?;
                let to = to.join(format!("{}.png", store::plain(&d.name)));
                std::fs::write(&to, p.png()?).map_err(|e| e.to_string())?;
                Ok(json!({"do": "save", "path": to.to_string_lossy(), "mime": "image/png", "tell": "saved_pic"}))
            };
            make().map_or(Did::Tell("no_room"), Did::Cmd)
        });
    }
    /// The moving design as a file that every app can show.
    pub fn save_film(&mut self, id: &str, gif: bool) {
        if self.film.is_some() {
            return self.tell("making");
        }
        let way = Arc::new(film::Way::default());
        self.film = Some(way.clone());
        self.busy += 1;
        let (files, id, gpu, done) = (self.files.clone(), id.to_string(), self.gpu.clone(), self.ready_for.clone());
        std::thread::spawn(move || {
            let make = || -> Result<Value, String> {
                let d = store::load(&files, &id)?;
                let f = live::Facts { sample: true, ..live::facts() };
                let to = ask::home().cache.join("out");
                std::fs::create_dir_all(&to).map_err(|e| e.to_string())?;
                let to = to.join(format!("{}.{}", store::plain(&d.name), if gif { "gif" } else { "mp4" }));
                let made = if gif { film::gif } else { film::clip }(&gpu, &store::dir(&files, &id), &d, &f, &to, &way);
                if made.is_err() {
                    let _ = std::fs::remove_file(&to);
                }
                made?;
                let (mime, tell) = if gif { ("image/gif", "saved_pic") } else { ("video/mp4", "saved_clip") };
                Ok(json!({"do": "save", "path": to.to_string_lossy(), "mime": mime, "tell": tell}))
            };
            let r = std::panic::catch_unwind(std::panic::AssertUnwindSafe(make)).unwrap_or_else(|_| Err("it fell over".into()));
            let _ = done.send(Did::Film(r));
        });
    }
    /// A sheet with guide lines, to be drawn on in another app.
    pub fn sheet_file(&mut self, what: String) {
        let screen = ask::home().screen;
        let thai = self.kit.thai;
        self.job(move || {
            let make = || -> Result<Value, String> {
                let to = ask::home().cache.join("out");
                std::fs::create_dir_all(&to).map_err(|e| e.to_string())?;
                let to = to.join(format!("Saltpaper {what}.png"));
                std::fs::write(&to, bring::sheet(&what, screen, thai)?.png()?).map_err(|e| e.to_string())?;
                Ok(json!({"do": "save", "path": to.to_string_lossy(), "mime": "image/png", "tell": "saved_pic", "share": true}))
            };
            make().map_or(Did::Tell("no_room"), Did::Cmd)
        });
    }
    pub fn fresh(&mut self, what: &'static str, word: &str) {
        let name = words::plain(word);
        match store::fresh(&self.files, what, &name, ask::home().screen) {
            Ok(id) => {
                state::touch();
                self.look();
                self.open(&id);
            }
            Err(e) => self.tell(if e == "too_many" { "too_many" } else { "no_room" }),
        }
    }

    // -------------------------------------------------------------------------------------------- files from outside

    /// Asks for files. `tag` says what they are for: "new" or "layer:<number of the layer they replace>".
    pub fn ask_for(&mut self, tag: &str, what: &str, many: bool) {
        self.cmd(json!({"do": "pick", "for": tag, "what": what, "many": many}));
    }
    /// The phone has put a file where we can read it, or could not.
    fn picked(&mut self, v: &Value) {
        let tag = v["for"].as_str().unwrap_or_default().to_string();
        let of = v["of"].as_u64().unwrap_or(1).max(1) as usize;
        if self.coming.as_ref().is_none_or(|c| c.tag != tag || c.done >= c.of) {
            self.coming = Some(Coming { tag: tag.clone(), of, ..Default::default() });
        }
        let Some(path) = v["path"].as_str().map(PathBuf::from) else {
            let e = v["error"].as_str().unwrap_or("bad_file").to_string();
            self.finish(Did::Got(tag, Err(e)));
            return;
        };
        let name = v["name"].as_str().unwrap_or_default().to_string();
        let (files, screen, gpu) = (self.files.clone(), ask::home().screen, self.gpu.clone());
        let into = match &self.editor {
            _ if tag == "ready" => Some((self.dir(gallery::NEW), (1000.0, 1000.0))),
            Some(e) if tag.starts_with("layer") => Some((self.dir(&e.id), e.page())),
            _ => None,
        };
        self.job(move || {
            let r = match &into {
                Some((dir, page)) => bring::layer_in(dir, *page, &path, &bring::title(&name)),
                None => bring::design(&files, &path, &bring::title(&name), screen),
            };
            let _ = std::fs::remove_file(&path);
            if let Ok(Got::Design(id)) = &r
                && let Err(e) = ask::thumb(&gpu, &files, id)
            {
                log::warn!("small picture: {e}");
            }
            Did::Got(tag, r)
        });
    }
    /// How far the files are that are being brought in.
    pub fn progress(&self) -> Option<(usize, usize)> {
        self.moving.map(|(n, of)| (of - n, of)).or_else(|| self.coming.as_ref().filter(|c| c.done < c.of).map(|c| (c.done, c.of)))
    }

    /// Looks what the helpers have done.
    fn collect(&mut self) {
        while let Ok(d) = self.done.try_recv() {
            self.busy = self.busy.saturating_sub(1);
            self.finish(d);
        }
    }
    fn finish(&mut self, d: Did) {
        match d {
            Did::Film(r) => {
                self.film = None;
                match r {
                    Ok(v) => self.cmd(v),
                    Err(e) if e == film::STOPPED => {}
                    Err(e) => {
                        log::warn!("film: {e}");
                        self.tell("cannot_do");
                    }
                }
            }
            Did::Got(tag, r) => {
                let swap = tag.strip_prefix("layer:").and_then(|n| n.parse::<u32>().ok()).unwrap_or(0);
                match r {
                    Ok(Got::Layer(l)) if tag == "ready" => {
                        let ok = self.gallery.as_mut().is_none_or(|g| g.photo(&l));
                        self.count(None, (!ok).then(|| "other_kind".into()));
                    }
                    Ok(Got::Layer(l)) => {
                        let hint = self.editor.as_ref().and_then(|e| bring::hint(&self.dir(&e.id), &l));
                        let ok = self.editor.as_mut().is_none_or(|e| e.bring(*l, swap));
                        self.count(None, (!ok).then(|| "other_kind".into()));
                        if let Some(h) = hint.filter(|_| ok) {
                            self.tell(h);
                        }
                    }
                    Ok(Got::Many(v, bands)) => {
                        if let Some(e) = &mut self.editor {
                            e.bring_all(v, bands);
                        }
                        self.count(None, None);
                    }
                    Ok(Got::Design(id)) => {
                        let hint = store::load(&self.files, &id).ok().and_then(|d| d.layers.iter().find_map(|l| bring::hint(&self.dir(&id), l)));
                        self.count(Some(id), None);
                        if let Some(h) = hint {
                            self.tell(h);
                        }
                    }
                    Ok(Got::Font(n)) => {
                        if let Some(e) = &mut self.editor {
                            e.font(&n);
                        }
                        self.count(None, None);
                        self.tell("font_added");
                    }
                    Err(e) => self.count(None, Some(e)),
                }
            }
            Did::Open(id) => {
                state::touch();
                self.look();
                self.open(&id);
            }
            Did::Cmd(v) => self.cmd(v),
            Did::Tell(k) => self.tell(k),
            Did::Moved => self.moved(),
            Did::Nothing => {}
        }
    }
    /// One more file is done. After the last one the user hears what became of them.
    fn count(&mut self, id: Option<String>, bad: Option<String>) {
        let Some(c) = &mut self.coming else { return };
        c.done += 1;
        c.got.extend(id);
        c.bad.extend(bad);
        if c.done < c.of {
            return;
        }
        let c = self.coming.take().unwrap();
        if !c.got.is_empty() {
            state::touch();
            self.look();
        }
        match (c.got.as_slice(), c.bad.as_slice()) {
            ([], [e, ..]) => self.tell(&e.clone()),
            ([one], []) => self.came(&one.clone()),
            ([], []) => {}
            (all, bad) => {
                self.tab = 1;
                self.filter = "shot".into();
                let mut t = format!("{} · {}", self.kit.w("added"), all.len());
                if !bad.is_empty() {
                    t += &format!("\n{} · {}", self.kit.w("not_added"), bad.len());
                }
                self.say(t);
            }
        }
    }

    // -------------------------------------------------------------------------------------------- fingers

    /// `held`: for how long the finger has been down, in milliseconds of the phone's own clock.
    pub fn touch(&mut self, id: i32, phase: i32, held: i32, x: f32, y: f32) {
        use egui::{Event as E, PointerButton::Primary as B, TouchPhase as P};
        let pos = pos2(x, y) / self.density;
        match phase {
            0 | 1 => self.fingers.insert(id, pos),
            _ => self.fingers.remove(&id),
        };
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
                self.fingers.clear();
                self.events.push(E::PointerGone);
            }
        }
    }
    /// What the fingers did since the last picture. A finger coming down and going up again belongs in two pictures: when one took long, a quick tap would be lost otherwise.
    fn new_events(&mut self) -> Vec<egui::Event> {
        use egui::Event as E;
        let mut now = std::mem::take(&mut self.events);
        let second = now.iter().enumerate().filter(|(_, e)| matches!(e, E::PointerButton { .. })).map(|(n, _)| n).nth(1);
        let gone = now.iter().position(|e| matches!(e, E::PointerGone)).map(|n| n + 1);
        if let Some(n) = second.into_iter().chain(gone).min() {
            self.events = now.split_off(n);
        }
        now
    }
    /// True once when a finger rests on something. The tap that ends it then no longer counts, see [tapped].
    pub fn long(&mut self, ui: &Ui, a: &Response) -> bool {
        if !a.is_pointer_button_down_on() || self.long.is_some() {
            return false;
        }
        let (from, at, start) = ui.input(|i| (i.pointer.press_origin(), i.pointer.latest_pos(), i.pointer.press_start_time()));
        let (Some(from), Some(at), Some(start)) = (from, at, start) else { return false };
        let left = 0.45 - (self.now - start);
        if from.distance(at) > 9.0 {
            return false;
        }
        if left > 0.0 {
            ui.ctx().request_repaint_after(std::time::Duration::from_secs_f64(left));
            return false;
        }
        self.long = Some(a.id);
        true
    }
    pub fn tapped(&self, a: &Response) -> bool {
        a.clicked() && self.long.is_none()
    }

    // -------------------------------------------------------------------------------------------- one picture

    /// Draws one picture of the app. Gives the seconds until the next one is needed (infinite = nothing moves).
    pub fn frame(&mut self, target: &wgpu::TextureView, now: f64) -> f64 {
        self.now = now;
        self.collect();
        self.look();
        self.thumbs.collect(&self.gpu, &mut self.render);
        let ppp = self.density;
        let events = self.new_events();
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
        if !ctx.input(|i| i.pointer.any_down()) {
            self.long = None;
        }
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
        // a scene has a new picture ten times a second
        let mut soon = f64::INFINITY;
        for s in self.shows.values_mut() {
            if s.want {
                s.want = false;
                s.seen = now;
                match s.doc.pace() {
                    Some(0) => busy = true,
                    Some(p) => soon = soon.min(p as f64 / 1000.0),
                    None => {}
                }
                let ms = ((now - s.from) * 1000.0) as i64;
                let eye = Eye::cover(&s.doc, s.tex.w as f32, s.tex.h as f32);
                let f = live::Facts { sample: s.doc.kind != "paper", ..facts.clone() };
                s.stage.draw(&self.gpu, &mut enc, &Target::canvas(&s.tex), &s.doc, ms, s.doc.wrap(ms), eye, &f);
                let more = s.stage.waiting();
                busy |= more || !s.drawn;
                s.drawn |= !more;
            }
        }
        // whoever has not been looked at for a while gives its decoder and its pictures back
        let old: Vec<&'static str> = self.shows.iter().filter(|(_, s)| now - s.seen > 0.6).map(|(k, _)| *k).collect();
        for k in old {
            if let Some(s) = self.shows.remove(k) {
                self.render.free_texture(&s.tid);
            }
        }
        let unseen = self.shows.values().any(|s| s.seen < now);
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
        let mut wait = full.viewport_output.get(&egui::ViewportId::ROOT).map_or(f64::INFINITY, |v| v.repaint_delay.as_secs_f64()).min(soon);
        if busy || !self.events.is_empty() {
            return 0.0;
        }
        if !self.thumbs.waiting.is_empty() {
            wait = wait.min(0.016);
        }
        if self.busy > 0 {
            wait = wait.min(0.05);
        }
        if self.toast.is_some() || unseen {
            wait = wait.min(0.2);
        }
        wait
    }

    /// Lets a design play in `r`. `key` is the place on the page; `doc` stands in for what is written in the file.
    pub fn play(&mut self, ui: &Ui, r: Rect, key: &'static str, which: &str, round: f32, doc: Option<&Doc>) -> bool {
        let Some(stamp) = self.items.iter().find(|i| i.id == which).map(|i| i.changed).or((which == gallery::NEW).then_some(0)) else { return false };
        let (w, h) = (((r.width() * self.density) as u32).max(1), ((r.height() * self.density) as u32).max(1));
        if self.shows.get(key).is_none_or(|s| s.id != which || s.stamp != stamp || (s.tex.w, s.tex.h) != (w, h)) {
            let Some(d) = doc.cloned().or_else(|| store::load(&self.files, which).ok()) else { return false };
            let tex = self.gpu.canvas(w, h);
            let tid = self.render.register_native_texture(&self.gpu.device, &tex.v, wgpu::FilterMode::Linear);
            let mut stage = Stage::new(self.dir(which));
            stage.lazy = true;
            let from = self.shows.get(key).filter(|s| s.id == which).map_or(self.now, |s| s.from);
            if let Some(o) = self.shows.insert(key, Show { id: which.into(), stamp, doc: d, stage, tex, tid, from, seen: self.now, want: true, drawn: false }) {
                self.render.free_texture(&o.tid);
            }
        }
        let s = self.shows.get_mut(key).unwrap();
        s.want = true;
        if let Some(d) = doc {
            s.doc = d.clone();
        }
        // until everything is read the small picture stands there
        if !s.drawn {
            let i = self.item(which).unwrap_or_default();
            self.thumb(ui, r, &i, round, true);
            return true;
        }
        ui.painter().add(egui::epaint::RectShape::filled(r, radius(round), WHITE).with_texture(s.tid, Rect::from_min_max(Pos2::ZERO, pos2(1.0, 1.0))));
        true
    }

    /// The small picture of a design: over the whole field, or whole inside it.
    pub fn thumb(&mut self, ui: &Ui, r: Rect, i: &Item, round: f32, fill: bool) {
        let id = i.id.clone();
        if let Some((t, s)) = self.thumbs.get(&i.id, i.changed, || From::Design(id)) {
            picture(ui, r, t, s, round, fill);
        }
    }
    /// White is easier to read on it than black.
    pub fn dark(&self, id: &str) -> bool {
        self.thumbs.lights.get(id).is_some_and(|l| *l < 0.62)
    }
    /// The picture of an app on this phone.
    pub fn app_icon(&mut self, ui: &Ui, r: Rect, pkg: &str, stamp: u64) {
        if stamp == 0 {
            return;
        }
        let p = ask::home().cache.join("apps").join(format!("{pkg}.png"));
        if let Some((t, s)) = self.thumbs.get(&format!("app:{pkg}"), stamp, || From::File(p)) {
            picture(ui, r, t, s, 0.0, false);
        }
    }

    pub(crate) fn toast(&mut self, ui: &Ui, all: Rect) {
        let Some((t, until)) = self.toast.clone() else { return };
        if self.now > until {
            self.toast = None;
            return;
        }
        let f = font(14.0, 500);
        let t = self.kit.fit(ui, &t, &f, all.width() - 96.0);
        let p = ui.painter();
        let mut job = egui::text::LayoutJob::simple(t.to_string(), f, WHITE, f32::INFINITY);
        job.halign = egui::Align::Center;
        let g = p.layout_job(job);
        let r = Rect::from_center_size(pos2(all.center().x, all.max.y - self.bottom - 84.0 - g.size().y / 2.0), g.size() + vec2(36.0, 22.0));
        p.rect_filled(r, radius(22.0), INK);
        p.galley(pos2(r.center().x, r.center().y - g.size().y / 2.0), g, WHITE);
    }

    // -------------------------------------------------------------------------------------------- the older wallpaper app

    /// Its library as a list. Every file is asked for one by one; the originals stay where they are.
    fn walls(&mut self, list: &str) {
        let old = crate::walls::read(list);
        let have: HashMap<String, String> = self.st.notes.get("walls").and_then(|s| serde_json::from_str(s).ok()).unwrap_or_default();
        let want: Vec<&crate::walls::Shot> = old.shots.iter().filter(|s| have.get(&s.id).is_none_or(|n| !store::has(&self.files, n))).collect();
        state::change(|s| s.notes.insert("walls_list".into(), list.into()));
        self.moving = Some((want.len(), want.len()));
        if want.is_empty() {
            self.moved_all();
            return;
        }
        let ids: Vec<&str> = want.iter().map(|s| s.id.as_str()).collect();
        self.cmd(json!({"do": "wall", "ids": ids}));
    }
    fn wall(&mut self, v: &Value) {
        let id = v["id"].as_str().unwrap_or_default().to_string();
        let Some(path) = v["path"].as_str().map(PathBuf::from) else {
            log::warn!("{id} did not come: {}", v["error"]);
            self.moved();
            return;
        };
        let (files, screen, gpu) = (self.files.clone(), ask::home().screen, self.gpu.clone());
        self.job(move || {
            let r = crate::walls::take(&files, &id, &path, screen);
            let _ = std::fs::remove_file(&path);
            match r {
                Ok(n) => {
                    let _ = ask::thumb(&gpu, &files, &n);
                }
                Err(e) => log::warn!("{id}: {e}"),
            }
            Did::Moved
        });
    }
    fn moved(&mut self) {
        if let Some((n, _)) = &mut self.moving {
            *n = n.saturating_sub(1);
            if *n == 0 {
                self.moved_all();
            }
        }
    }
    fn moved_all(&mut self) {
        self.moving = None;
        let now = self.clock();
        let n = crate::walls::finish(&self.files, now);
        state::touch();
        self.look();
        self.tab = 1;
        self.filter = "shot".into();
        self.say(format!("{} · {n}", self.kit.w("walls_done")));
    }
}

/// A picture that covers the field, or lies whole inside it.
fn picture(ui: &Ui, r: Rect, t: egui::TextureId, s: Vec2, round: f32, fill: bool) {
    let (k, uv) = if fill {
        let k = (r.width() / s.x).max(r.height() / s.y);
        (r, Rect::from_center_size(pos2(0.5, 0.5), r.size() / k / s))
    } else {
        let k = (r.width() / s.x).min(r.height() / s.y);
        (Rect::from_center_size(r.center(), s * k), Rect::from_min_max(Pos2::ZERO, pos2(1.0, 1.0)))
    };
    ui.painter().add(egui::epaint::RectShape::filled(k, radius(if fill { round } else { 0.0 }), WHITE).with_texture(t, uv));
}

/// Which designs may go where.
pub fn fits(i: &Item, slot: &str) -> bool {
    match slot {
        "paper" => i.kind == "paper",
        "icon" => i.kind == "icon",
        _ => i.kind == "widget",
    }
}
/// A layer's file is one the design keeps itself.
pub fn own(l: &Layer) -> bool {
    !l.src.is_empty()
}
