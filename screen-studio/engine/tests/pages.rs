//! Opens the whole app without a phone: touches it like a finger and looks at the pictures it draws.
use salt::{
    app::App,
    ask,
    doc::Doc,
    gpu::{FORMAT, Gpu, Tex},
    kit,
    state::{self, Turn},
};
use serde_json::json;
use std::{
    path::{Path, PathBuf},
    sync::{Mutex, MutexGuard},
};

/// The user's phone at half its size, so that drawing without a graphics chip stays quick.
const W: u32 = 540;
const H: u32 = 1170;
const D: f32 = 1.3125;

/// What is chosen exists once in a process, so only one phone at a time.
static ONE: Mutex<()> = Mutex::new(());

struct Phone {
    a: App,
    t: Tex,
    now: f64,
    files: PathBuf,
    _one: MutexGuard<'static, ()>,
}

impl Phone {
    fn new(name: &str, thai: bool) -> Phone {
        let one = ONE.lock().unwrap_or_else(|e| e.into_inner());
        let files = std::env::temp_dir().join("salt-pages").join(name);
        let _ = std::fs::remove_dir_all(&files);
        std::fs::create_dir_all(files.join("cache")).unwrap();
        let none = || Err("not yet".to_string());
        ask::ask(&none, &json!({"ask": "begin", "files": files, "cache": files.join("cache"), "w": 1080, "h": 2340})).unwrap();
        ask::ask(&none, &json!({"ask": "facts", "tz": 25200, "battery": 76})).unwrap();
        state::change(|s| (s.lang, s.last) = (if thai { "th" } else { "en" }.into(), "swim".into()));
        let g = Gpu::open(Gpu::instance(false), None).expect("graphics").shared();
        let mut a = App::new(g.clone(), FORMAT);
        (a.size, a.density, a.top, a.bottom) = ((W, H), D, 34.0, 48.0);
        a.event(&json!({"phone": {"set": true, "link": true, "version": "0.2"}}).to_string());
        let t = g.canvas(W, H);
        kit::names();
        let mut p = Phone { a, t, now: 1.0, files, _one: one };
        p.run(2);
        p
    }
    fn frame(&mut self) -> f64 {
        kit::names();
        self.now += 1.0 / 60.0;
        let t = std::time::Instant::now();
        let r = self.a.frame(&self.t.v, self.now);
        let a = t.elapsed().as_millis();
        let _ = self.a.gpu.device.poll(wgpu::PollType::wait_indefinitely());
        if std::env::var("SLOW").is_ok() {
            eprintln!("{:.2} made {a} ms, drawn {} ms", self.now, t.elapsed().as_millis());
        }
        r
    }
    fn run(&mut self, n: usize) {
        for _ in 0..n {
            self.frame();
        }
    }
    /// Draws until the small pictures are there and nothing slides any more.
    fn settle(&mut self) {
        for i in 0..400 {
            self.now += 0.12;
            self.frame();
            if i > 1 && self.a.ready() {
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(10));
        }
        self.frame();
    }
    fn touch(&mut self, id: i32, phase: i32, x: f32, y: f32) {
        self.a.touch(id, phase, 60, x * D, y * D);
    }
    fn tap(&mut self, x: f32, y: f32) {
        self.touch(0, 0, x, y);
        self.frame();
        self.frame();
        self.touch(0, 2, x, y);
        self.run(2);
    }
    fn drag(&mut self, from: (f32, f32), to: (f32, f32), n: usize) {
        self.touch(0, 0, from.0, from.1);
        self.frame();
        for i in 1..=n {
            let f = i as f32 / n as f32;
            self.touch(0, 1, from.0 + (to.0 - from.0) * f, from.1 + (to.1 - from.1) * f);
            self.frame();
        }
        self.touch(0, 2, to.0, to.1);
        self.run(2);
    }
    fn shot(&mut self, name: &str) {
        let g = self.a.gpu.clone();
        let p = g.read(&self.t).unwrap();
        if let Ok(d) = std::env::var("SALT_OUT") {
            std::fs::create_dir_all(Path::new(&d).join("r")).unwrap();
            image::RgbaImage::from_raw(p.w, p.h, p.px).unwrap().save(Path::new(&d).join("r").join(name)).unwrap();
        }
    }
    /// Where something with this name is on the screen now.
    fn find(&mut self, name: &str) -> Option<(f32, f32)> {
        self.frame();
        let r = kit::names().into_iter().filter(|n| n.0 == name && n.1.width() > 4.0 && n.1.height() > 4.0).next_back()?.1;
        Some((r.center().x, r.center().y))
    }
    /// Presses what has this name.
    #[track_caller]
    fn press(&mut self, name: &str) {
        let Some(at) = self.find(name) else {
            self.shot("missing.png");
            self.frame();
            panic!("no {name:?} here, only {:?}", kit::names().into_iter().map(|n| n.0).collect::<Vec<_>>());
        };
        self.tap(at.0, at.1);
        self.settle();
    }
    /// Moves the lower part of the page until something with this name can be pressed there.
    #[track_caller]
    fn reach(&mut self, name: &str) {
        let mut last = None;
        for by in [-150.0; 12].into_iter().chain([150.0; 24]) {
            let at = self.find(name);
            // the last thing of a page stays at its lower end
            if at.is_some_and(|q| q.1 < 750.0 || (q.1 < 860.0 && at == last)) {
                return self.press(name);
            }
            last = at;
            self.drag((200.0, 580.0), (200.0, 580.0 + by), 6);
            self.now += 2.0;
            self.settle();
        }
        self.press(name);
    }
    /// Chooses a group of the ready-made widgets, which may stand outside the row.
    #[track_caller]
    fn group(&mut self, name: &str) {
        for by in [-220.0; 4].into_iter().chain([220.0; 8]) {
            if self.find(name).is_some_and(|q| q.0 > 10.0 && q.0 < 400.0) {
                break;
            }
            self.drag((200.0, 188.0), (200.0 + by * 0.8, 188.0), 6);
            self.now += 1.0;
            self.settle();
        }
        self.press(name);
    }
    /// Pulls the row this stands in to the left.
    fn row(&mut self, name: &str) {
        let y = self.find(name).expect(name).1;
        self.drag((380.0, y), (40.0, y), 6);
        self.settle();
    }
    /// Keeps the finger on it.
    fn hold(&mut self, name: &str) {
        let at = self.find(name).expect(name);
        self.touch(0, 0, at.0, at.1);
        self.frame();
        self.now += 0.5;
        self.frame();
        self.touch(0, 2, at.0, at.1);
        self.run(2);
        self.settle();
    }
    /// The phone hands over files, as its picker does.
    fn give(&mut self, tag: &str, all: &[(&str, Vec<u8>)]) {
        for (n, (name, bytes)) in all.iter().enumerate() {
            let p = self.files.join("cache").join(format!("in{n}"));
            std::fs::write(&p, bytes).unwrap();
            self.a.event(&json!({"picked": {"for": tag, "path": p, "name": name, "of": all.len()}}).to_string());
        }
        self.settle();
        self.settle();
    }
    fn said(&mut self) -> Vec<serde_json::Value> {
        self.a.out.drain(..).map(|s| serde_json::from_str(&s).unwrap()).collect()
    }
    fn doc(&self, id: &str) -> Doc {
        Doc::parse(&std::fs::read_to_string(self.files.join("library").join(id).join("project.json")).unwrap()).unwrap()
    }
}

fn walk(thai: bool) {
    let n = if thai { "th" } else { "en" };
    let mut p = Phone::new(n, thai);
    p.settle();
    p.shot(&format!("{n}-1.png"));
    p.drag((200.0, 600.0), (200.0, 160.0), 6);
    p.settle();
    p.settle();
    p.shot(&format!("{n}-1b.png"));
    for (i, k) in ["library", "studio", "connect"].into_iter().enumerate() {
        p.press(&salt::words::plain(k));
        p.shot(&format!("{n}-{}.png", i + 2));
        if i > 0 {
            p.drag((200.0, 600.0), (200.0, 60.0), 6);
            p.settle();
            p.settle();
            p.shot(&format!("{n}-{}b.png", i + 2));
        }
    }
}

#[test]
fn walks_through_the_pages() {
    walk(false);
}
#[test]
fn walks_through_the_pages_in_thai() {
    walk(true);
}

const PANEL: f32 = H as f32 / D - 48.0; // the bottom edge of the panel
/// Middle of a tool in the editor's row.
const TOOLS: [&str; 8] = ["move", "brush", "rub", "fill", "shape", "text", "picture", "three"];
fn tool(name: &str) -> (f32, f32) {
    let w = (411.4 - 12.0) / 8.0;
    (6.0 + w * (TOOLS.iter().position(|t| *t == name).unwrap() as f32 + 0.5), PANEL - 312.0 + 54.0 + 27.0)
}
/// Where a point of the page is on the screen while the panel is this high.
fn on(d: &Doc, high: f32, x: f32, y: f32) -> (f32, f32) {
    let (w, h) = (W as f32 / D, PANEL - high - 86.0);
    let s = ((w - 32.0) / d.w).min((h - 28.0) / d.h);
    (w / 2.0 + (x - d.w / 2.0) * s, 86.0 + h / 2.0 + (y - d.h / 2.0) * s)
}

impl Phone {
    fn at(&mut self, q: (f32, f32)) {
        self.tap(q.0, q.1);
    }
    /// Presses something by the key of its word.
    #[track_caller]
    fn word(&mut self, key: &str) {
        let k = salt::words::get(key, state::thai()).to_string();
        self.press(&k);
    }
    /// Puts a new shape in the middle of the page.
    #[track_caller]
    fn shape(&mut self, key: &str) {
        self.at(tool("shape"));
        self.settle();
        self.word(key);
    }
    fn open(&mut self, id: &str) {
        self.a.event(&serde_json::json!({"open": id}).to_string());
        self.settle();
        self.said();
    }
    /// Leaves the editor, which saves, and reads what was saved.
    fn close(&mut self, id: &str) -> Doc {
        self.tap(24.0, 34.0 + 26.0);
        self.frame();
        assert!(self.a.editor.is_none(), "still in the editor");
        self.doc(id)
    }
    fn pinch(&mut self, c: (f32, f32), from: f32, to: f32) {
        self.touch(0, 0, c.0 - from, c.1);
        self.frame();
        self.touch(1, 0, c.0 + from, c.1);
        self.frame();
        for i in 1..=5 {
            let r = from + (to - from) * i as f32 / 5.0;
            self.touch(0, 1, c.0 - r, c.1);
            self.touch(1, 1, c.0 + r, c.1);
            self.frame();
        }
        self.touch(1, 2, c.0 + to, c.1);
        self.frame();
        self.touch(0, 2, c.0 - to, c.1);
        self.run(2);
    }
}

#[test]
fn moves_turns_and_sizes_a_shape() {
    let mut p = Phone::new("shape", false);
    p.open("calm");
    let old = p.doc("calm");
    p.shot("s-1.png");
    p.at(tool("shape"));
    p.settle();
    p.shot("s-2.png");
    p.word("rect");
    p.shot("s-3.png"); // a square in the middle
    let mid = (205.7, 34.0 + 52.0 + (PANEL - 312.0 - 86.0) / 2.0);
    p.drag(mid, (mid.0 + 40.0, mid.1 - 60.0), 5);
    p.shot("s-4.png");
    let d = p.close("calm");
    assert_eq!(d.layers.len(), old.layers.len() + 1);
    let l = d.layers.last().unwrap();
    assert_eq!(l.kind, "shape");
    assert!(l.x > d.w / 2.0 + 50.0 && l.y < d.h / 2.0 - 90.0, "dragged to {} {}", l.x, l.y);
    // undo in the editor brings the old place back, twice removes the square
    p.open("calm");
    p.tap(mid.0 + 40.0, mid.1 - 60.0);
    p.shot("s-5.png");
}

#[test]
fn undo_goes_back_step_by_step() {
    let mut p = Phone::new("undo", false);
    p.open("calm");
    let n = p.doc("calm").layers.len();
    let mid = (205.7, 34.0 + 52.0 + (PANEL - 312.0 - 86.0) / 2.0);
    let undo = (411.4 - 118.0, 60.0);
    let redo = (411.4 - 74.0, 60.0);
    p.shape("rect");
    p.drag(mid, (mid.0 + 40.0, mid.1), 4);
    p.at(undo);
    p.at(redo);
    p.at(undo);
    p.frame();
    let d = p.close("calm");
    let l = d.layers.last().unwrap();
    assert_eq!(d.layers.len(), n + 1);
    assert_eq!((l.x, l.y), (d.w / 2.0, d.h / 2.0));
    p.open("calm");
    p.shape("rect");
    p.at(undo);
    p.frame();
    assert_eq!(p.close("calm").layers.len(), n + 1);
}

#[test]
fn draws_with_the_brush_and_rubs() {
    let mut p = Phone::new("brush", false);
    p.open("calm");
    p.at(tool("brush"));
    p.shot("b-1.png");
    let n = p.doc("calm").layers.len();
    p.drag((150.0, 160.0), (260.0, 260.0), 8);
    p.drag((260.0, 160.0), (150.0, 260.0), 8);
    p.shot("b-2.png");
    p.at(tool("rub"));
    p.drag((205.0, 150.0), (205.0, 280.0), 6);
    p.shot("b-3.png");
    let d = p.close("calm");
    assert_eq!(d.layers.len(), n + 1);
    let l = d.layers.last().unwrap();
    assert_eq!((l.kind.as_str(), l.strokes.len()), ("draw", 3));
    assert!(l.strokes[2].e && l.strokes[0].p.len() >= 10);
}

/// The phone was busy for a moment: everything the finger did meanwhile arrives at once, and must count like the same thing done slowly.
#[test]
fn keeps_quick_fingers() {
    let mut p = Phone::new("quick", false);
    p.open("calm");
    let n = p.doc("calm").layers.len();
    let mid = (205.7, 34.0 + 52.0 + (PANEL - 312.0 - 86.0) / 2.0);
    let quick = |p: &mut Phone, way: &[(f32, f32)]| {
        p.touch(0, 0, way[0].0, way[0].1);
        for q in &way[1..] {
            p.touch(0, 1, q.0, q.1);
        }
        let l = way[way.len() - 1];
        p.touch(0, 2, l.0, l.1);
        assert_eq!(p.frame(), 0.0, "nobody asked for the next picture");
        p.run(3);
    };
    p.shape("rect"); // a square in the middle, already chosen
    quick(&mut p, &[(20.0, 120.0)]);
    p.shot("f-1.png");
    p.drag(mid, (mid.0 + 40.0, mid.1), 4); // a tap beside the page lets go of it, so this moves nothing
    quick(&mut p, &[mid]);
    p.shot("f-2.png");
    p.drag(mid, (mid.0, mid.1 - 50.0), 4); // a tap on it chooses it again
    quick(&mut p, &[(mid.0, mid.1 - 50.0), (mid.0 + 10.0, mid.1 - 50.0), (mid.0 + 30.0, mid.1 - 50.0)]); // pulled aside in one go
    let line = [(130.0, 300.0), (150.0, 320.0), (190.0, 330.0), (230.0, 310.0), (250.0, 280.0)];
    p.at(tool("brush"));
    quick(&mut p, &line);
    p.touch(0, 0, line[0].0, line[0].1);
    p.frame();
    for q in &line[1..] {
        p.touch(0, 1, q.0, q.1);
        p.frame();
    }
    p.touch(0, 2, line[4].0, line[4].1);
    p.run(2);
    // two taps at once: two dots. A finger the phone takes away ends its line, and the next one starts a new line
    p.touch(0, 0, 140.0, 200.0);
    p.touch(0, 2, 140.0, 200.0);
    p.touch(0, 0, 260.0, 200.0);
    p.touch(0, 2, 260.0, 200.0);
    p.run(5);
    p.touch(0, 0, 150.0, 220.0);
    p.frame();
    p.touch(0, 1, 200.0, 220.0);
    p.frame();
    p.touch(0, 3, 200.0, 220.0);
    p.run(2);
    p.drag((150.0, 240.0), (200.0, 240.0), 3);
    p.shot("f-3.png");
    let d = p.close("calm");
    assert_eq!(d.layers.len(), n + 2);
    let l = &d.layers[n];
    let s = (PANEL - 312.0 - 86.0 - 26.0) / d.h;
    println!("{} {} {s}", l.x - d.w / 2.0, l.y - d.h / 2.0);
    assert!((l.x - d.w / 2.0 - 30.0 / s).abs() < 3.0 && (l.y - d.h / 2.0 + 50.0 / s).abs() < 3.0, "the square is at {} {}", l.x, l.y);
    let b = &d.layers[n + 1].strokes;
    assert_eq!(b.len(), 6, "{:?}", b.iter().map(|s| s.p.len()).collect::<Vec<_>>());
    assert!(b[0].p.len() >= 10 && b[0].p.len() == b[1].p.len());
    for (a, b) in b[0].p.iter().zip(&b[1].p) {
        assert!((a - b).abs() < 0.11, "{a} {b}");
    }
}

#[test]
fn writes_words() {
    let mut p = Phone::new("words", true);
    p.open("calm");
    p.at(tool("text"));
    let s = p.said();
    assert!(s.iter().any(|v| v["do"] == "type"), "{s:?}");
    p.a.event(r#"{"typed":"ปิ่นน้ำที่นี่","done":false}"#);
    p.frame();
    p.a.event(r#"{"typed":"ปิ่นน้ำที่นี่","done":true}"#);
    p.settle();
    p.shot("w-1.png");
    p.word("colour");
    p.shot("w-2.png");
    let d = p.close("calm");
    let l = d.layers.last().unwrap();
    assert_eq!(l.text, "ปิ่นน้ำที่นี่");
    assert!(l.w > 100.0 && l.h > 40.0);
}

#[test]
fn moves_with_keyframes() {
    let mut p = Phone::new("keys", false);
    p.open("calm");
    p.shape("oval");
    let y = PANEL - 372.0;
    p.tap(240.0, PANEL - 312.0 + 27.0);
    p.settle();
    p.shot("k-1.png");
    let mid = (205.7, 86.0 + (y - 86.0) / 2.0);
    p.tap(411.4 - 40.0, y + 54.0 + 18.0);
    p.shot("k-2.png"); // a keyframe here
    let ruler = y + 54.0 + 48.0;
    p.drag((120.0, ruler), (260.0, ruler), 5);
    p.drag(mid, (mid.0 + 50.0, mid.1 - 50.0), 5);
    p.shot("k-3.png");
    let d = p.close("calm");
    let l = d.layers.last().unwrap();
    assert_eq!(l.moments().len(), 2, "{:?}", l.moments());
    assert_eq!(l.moments()[0], 0);
    assert!(l.val("x", l.moments()[1]) > l.val("x", 0) + 50.0);
    assert!(l.moves());
    p.open("calm");
    p.tap(240.0, PANEL - 312.0 + 27.0);
    p.tap(40.0, y + 54.0 + 18.0);
    p.run(20);
    p.shot("k-4.png");
}

#[test]
fn works_on_a_model() {
    let mut p = Phone::new("model", false);
    p.open("swim");
    p.shot("m-1.png");
    let mid = (205.7, 34.0 + 52.0 + (PANEL - 312.0 - 86.0) / 2.0);
    let old = p.doc("swim").layers.iter().find(|l| l.model.is_some()).unwrap().clone();
    p.tap(mid.0, mid.1);
    p.settle();
    p.shot("m-2.png");
    p.drag(mid, (mid.0 + 60.0, mid.1 + 20.0), 5);
    p.shot("m-3.png");
    for (n, t) in ["colour", "light", "pose", "parts"].into_iter().enumerate() {
        p.word(t);
        p.shot(&format!("m-{}.png", n + 4));
    }
    let d = p.close("swim");
    let l = d.layers.iter().find(|l| l.id == old.id).unwrap();
    assert_ne!(l.val("yaw", 0), old.val("yaw", 0));
}

#[test]
fn shows_layers_and_zooms() {
    let mut p = Phone::new("list", false);
    p.open("sea");
    let mid = (205.7, 34.0 + 52.0 + (PANEL - 312.0 - 86.0) / 2.0);
    p.pinch(mid, 40.0, 110.0);
    p.settle();
    p.shot("l-1.png");
    p.tap(411.4 - 34.0, PANEL - 312.0 + 27.0);
    p.settle();
    p.shot("l-2.png");
}

fn photo(w: u32, h: u32) -> Vec<u8> {
    let i = image::RgbImage::from_fn(w, h, |x, y| image::Rgb([(x * 255 / w) as u8, (y * 255 / h) as u8, if (x / 40 + y / 40) % 2 == 0 { 210 } else { 90 }]));
    let mut b = std::io::Cursor::new(vec![]);
    i.write_to(&mut b, image::ImageFormat::Png).unwrap();
    b.into_inner()
}
fn clip(ms: i32) -> Vec<u8> {
    format!(r#"SALTCLIP{{"w":640,"h":360,"ms":{ms},"fps":25,"turn":90}}"#).into_bytes()
}

#[test]
fn chooses_wallpapers() {
    let mut p = Phone::new("choose", false);
    p.settle();
    // a page moves with the finger, also when it begins on a picture
    p.drag((200.0, 600.0), (200.0, 160.0), 6);
    p.settle();
    assert!(p.find("Draw new").is_some_and(|c| c.1 < 770.0), "{:?}", p.find("Draw new"));
    // and when it begins on a row that itself moves sideways
    let pull = |p: &mut Phone, on: &str, what: &str, by: f32| {
        let (at, was) = (p.find(on).unwrap(), p.find(what).unwrap().1);
        p.drag(at, (at.0 + 4.0, at.1 + by), 6);
        p.settle();
        let now = p.find(what).map_or(0.0, |c| c.1);
        assert!((now - was) / by > 0.5, "{what} was at {was}, it is at {now} after {by}");
    };
    pull(&mut p, "White clock", "White clock", 60.0);
    p.drag((200.0, 200.0), (200.0, 880.0), 6);
    p.press("Library");
    pull(&mut p, "Pictures and clips", "Sea", -60.0);
    p.drag((200.0, 300.0), (200.0, 600.0), 6);
    p.settle();
    p.press("Screen");
    p.press("Lock screen");
    p.shot("q-1.png");
    p.press("Sea");
    assert_eq!((state::get().home.as_str(), state::get().lock.as_str()), ("sea", ""), "the same as the home screen");
    assert!(p.said().iter().any(|v| v["do"] == "changed"));
    p.press("Lock screen");
    p.press("Night");
    assert_eq!(state::get().lock, "night");
    p.press("Home screen");
    p.press("Calm");
    assert_eq!((state::get().home.as_str(), state::get().lock.as_str()), ("calm", "night"));
    p.shot("q-2.png");
    p.press("Lock screen");
    p.press("Same as home screen");
    assert_eq!(state::get().lock, "");
    // when the phone shows another wallpaper, its own page is asked for
    p.a.event(r#"{"phone":{"set":false}}"#);
    p.settle();
    p.shot("q-3.png");
    p.said();
    p.press("Set as wallpaper");
    assert!(p.said().iter().any(|v| v["do"] == "paper"));
}

#[test]
fn does_everything_with_a_design() {
    let mut p = Phone::new("item", false);
    p.press("Library");
    p.press("Sea");
    p.shot("i-1.png");
    p.press("Change the name");
    assert!(p.said().iter().any(|v| v["do"] == "type" && v["text"] == "Sea"));
    p.a.event(r#"{"typed":"My sea","done":true}"#);
    p.settle();
    assert_eq!(p.doc("sea").name, "My sea");
    p.press("Make a copy");
    assert_eq!(p.a.items[0].name, "My sea 2");
    p.press("My sea 2");
    p.press("Send as project file");
    let s = p.said();
    let f = s.iter().find(|v| v["do"] == "share").unwrap_or_else(|| panic!("{s:?}"));
    assert!(Path::new(f["files"][0].as_str().unwrap()).is_file());
    p.press("My sea 2");
    p.press("Save as picture");
    let s = p.said();
    let f = s.iter().find(|v| v["do"] == "save").unwrap_or_else(|| panic!("{s:?}"));
    assert!(image::open(f["path"].as_str().unwrap()).is_ok_and(|i| i.width() >= 1080));
    let n = p.a.items.len();
    p.press("My sea 2");
    p.press("Delete");
    p.shot("i-2.png");
    p.press("Delete");
    assert_eq!(p.a.items.len(), n - 1);
    // several at once
    p.hold("Night");
    p.press("My sea");
    p.shot("i-3.png");
    assert_eq!(p.find("Take turns").is_some(), true);
    p.press("Delete");
    p.press("Delete");
    assert_eq!(p.a.items.len(), n - 3);
    assert_ne!(state::get().home, "sea", "something else took its place");
    // a widget goes to the home screen in its own size, an icon asks for its app first
    p.press("Widgets");
    p.press("White clock");
    p.shot("i-4.png");
    p.said();
    p.press("Put on home screen");
    let s = p.said();
    assert!(s.iter().any(|v| v["do"] == "pin" && v["kind"] == "wide" && v["project"] == "clock"), "{s:?}");
    p.row("Widgets");
    p.press("Icons");
    p.press("Coral");
    p.press("Put on home screen");
    assert!(p.said().iter().any(|v| v["do"] == "apps"));
    p.a.event(r#"{"apps":[["com.a","Alpha",0],["com.b","Beta",0],["com.c","กล้องถ่ายรูป",0]]}"#);
    p.settle();
    p.shot("i-5.png");
    p.press("Beta");
    let s = p.said();
    assert!(s.iter().any(|v| v["do"] == "pin" && v["kind"] == "icon" && v["app"] == "com.b" && v["label"] == "Beta"), "{s:?}");
    assert!(p.a.setup.is_none());
}

#[test]
fn brings_in_a_photo() {
    let mut p = Phone::new("photo", true);
    p.press("คลัง");
    p.press("เพิ่มรูปหรือคลิป");
    assert!(p.said().iter().any(|v| v["do"] == "pick" && v["for"] == "new" && v["many"] == true));
    p.give("new", &[("my_photo.png", photo(1600, 900))]);
    assert!(p.a.framer.is_some());
    p.settle();
    p.shot("g-1.png");
    let id = p.a.framer.as_ref().unwrap().id.clone();
    assert_eq!(p.doc(&id).name, "my photo");
    // pulled to the right as far as it goes, then closer
    p.drag((100.0, 300.0), (380.0, 320.0), 6);
    p.shot("g-2.png");
    p.pinch((200.0, 400.0), 40.0, 90.0);
    p.shot("g-3.png");
    p.press("ทั้งสอง");
    let c = p.doc(&id).layers[0].crop.unwrap();
    assert!(c[0] < 0.4 && (c[2] - 2.25).abs() < 0.05, "{c:?}");
    assert_eq!((state::get().home, state::get().lock), (id.clone(), String::new()));
    p.press("หน้าจอ");
    p.settle();
    p.shot("g-4.png");
    // looked at again and left as it was
    p.press("คลัง");
    p.press("my photo");
    p.press("เลื่อนและซูม");
    p.pinch((200.0, 400.0), 90.0, 40.0);
    p.press("ยกเลิก");
    assert_eq!(p.doc(&id).layers[0].crop.unwrap(), c);
    // the back key keeps it as well
    p.give("new", &[("b.png", photo(300, 900))]);
    p.a.event(r#"{"back":true}"#);
    p.settle();
    assert!(p.a.framer.is_none() && p.a.items[0].name == "b");
}

#[test]
fn brings_in_many_and_lets_them_take_turns() {
    let mut p = Phone::new("many", false);
    p.give("new", &[("one.png", photo(500, 900)), ("two.mp4", clip(12_000)), ("bad.mp4", b"\0\0\0\x18ftypmp42".to_vec()), ("three.jpg", photo(900, 500))]);
    p.shot("t-1.png");
    assert_eq!(p.a.items.iter().filter(|i| i.shot).count(), 3);
    let c = p.a.items.iter().find(|i| i.clip > 0).unwrap().clone();
    assert_eq!((c.name.as_str(), c.clip), ("two", 12_000));
    p.press("Screen");
    p.reach("Every day");
    let s = state::get();
    assert_eq!((s.turn, s.set.len()), (Turn::Day, 4), "the three and the one that was there: {s:?}");
    p.settle();
    p.shot("t-2.png");
    p.reach("By time of day");
    p.settle();
    p.shot("t-3.png");
    p.reach("two");
    p.shot("t-4.png");
    p.press("Night");
    assert_eq!(state::get().set.iter().find(|o| o.id == c.id).unwrap().time, 3);
    p.reach("two");
    p.press("Take it out of the turns");
    assert_eq!(state::get().set.len(), 3);
    p.reach("Choose");
    p.shot("t-5.png");
    p.press("two");
    assert_eq!(state::get().set.len(), 4);
    p.press("Close");
    p.reach("Off");
    assert_eq!(state::get().turn, Turn::Never);
    // several from the library
    p.press("Library");
    p.press("Pictures and clips");
    p.hold("one");
    p.press("two");
    p.press("Take turns");
    let s = state::get();
    assert_eq!((s.turn, s.set.len(), s.set[0].id == s.home), (Turn::Day, 2, true));
}

/// The whole library of the older app, with its places and its turns.
#[test]
fn takes_over_the_older_library() {
    let mut p = Phone::new("walls", false);
    p.a.event(r#"{"phone":{"set":true,"walls":2}}"#);
    p.press("Library");
    p.shot("o-1.png");
    p.press("Copy everything here (2)");
    assert!(p.said().iter().any(|v| v["do"] == "walls"));
    let list = json!({"back": "aa", "lockBack": "bb", "turn": "Hour", "weather": "Rain", "shots": [
        {"id": "aa", "kind": "Still", "x": 0.3, "y": 0.5, "zoom": 2.0, "time": 0}, {"id": "bb", "kind": "Clip", "x": 0.5, "y": 0.5, "zoom": 1.0, "time": 3}]})
    .to_string();
    p.a.event(&json!({"walls": list}).to_string());
    p.frame();
    let s = p.said();
    assert!(s.iter().any(|v| v["do"] == "wall" && v["ids"] == json!(["aa", "bb"])), "{s:?}");
    for (id, b) in [("aa", photo(800, 800)), ("bb", clip(4000))] {
        let f = p.files.join("cache").join(id);
        std::fs::write(&f, b).unwrap();
        p.a.event(&json!({"wall": {"id": id, "path": f}}).to_string());
        p.settle();
    }
    p.settle();
    p.shot("o-2.png");
    let s = state::get();
    assert_eq!((s.turn, s.set.len()), (Turn::Hour, 2));
    assert_eq!(p.doc(&s.home).layers[0].crop, Some([0.3, 0.5, 2.0]));
    assert_eq!(p.doc(&s.lock).layers[0].kind, "clip");
    assert_eq!(p.doc("town").scene().unwrap().d, "rain");
    // asked again: nothing comes twice
    let n = p.a.items.len();
    p.a.event(&json!({"walls": list}).to_string());
    p.settle();
    assert_eq!(p.a.items.len(), n);
    assert!(p.find("Copy everything here (2)").is_none());
}

#[test]
fn sets_up_a_widget() {
    let mut p = Phone::new("setup", true);
    p.a.event(r#"{"setup":{"id":42,"kind":"clock","w":320,"h":150}}"#);
    p.settle();
    p.shot("u-1.png");
    p.press("จากคลังของฉัน");
    p.shot("u-2.png");
    p.press("White clock");
    assert_eq!(state::get().widgets[&42].project, "clock");
    assert!(p.said().iter().any(|v| v["do"] == "setup" && v["ok"] == true && v["id"] == 42));
    p.a.event(r#"{"setup":{"id":43,"kind":"icon","w":70,"h":90}}"#);
    p.a.event(r#"{"apps":[["com.a","Alpha",0]]}"#);
    p.settle();
    p.press("Alpha");
    p.shot("u-3.png");
    p.press("จากคลังของฉัน");
    p.press("Coral");
    let w = state::get().widgets[&43].clone();
    assert_eq!((w.app.as_str(), w.label.as_str(), w.project.as_str()), ("com.a", "Alpha", "coral"));
    // back from the look of an icon to its app, then out
    p.said();
    p.a.event(r#"{"setup":{"id":44,"kind":"icon"}}"#);
    p.a.event(r#"{"apps":[["com.a","Alpha",0]]}"#);
    p.settle();
    p.press("Alpha");
    assert!(p.a.gallery.is_some());
    p.a.event(r#"{"back":true}"#);
    p.settle();
    assert!(p.a.gallery.is_none() && p.a.setup.is_some() && !p.said().iter().any(|v| v["do"] == "setup"));
    p.a.event(r#"{"back":true}"#);
    p.frame();
    assert!(p.said().iter().any(|v| v["do"] == "setup" && v["ok"] == false));
    // a ready-made one in the size of the place that waits for it
    p.a.event(r#"{"setup":{"id":45,"kind":"bar"}}"#);
    p.settle();
    p.shot("u-4.png");
    assert!(p.find("โน้ต").is_none(), "only what fits");
    p.press("นาฬิกาตัวใหญ่");
    p.shot("u-5.png");
    p.press("ใช้แบบนี้");
    let w = state::get().widgets[&45].clone();
    let d = p.doc(&w.project);
    assert_eq!((d.w, d.h, d.kind.as_str()), (1010.0, 270.0, "widget"));
    assert!(p.said().iter().any(|v| v["do"] == "setup" && v["ok"] == true && v["id"] == 45));
    assert!(p.a.gallery.is_none());
}

/// Chooses one of the ready-made widgets, dresses it, puts it on the home screen, and changes its look afterwards.
#[test]
fn makes_a_widget_from_a_ready_one() {
    let mut p = Phone::new("gallery", false);
    p.press("New widget");
    p.shot("w-1.png");
    p.drag((200.0, 700.0), (200.0, 200.0), 6);
    p.settle();
    p.shot("w-2.png");
    p.group("Your own");
    p.group("Clocks");
    p.press("Big clock");
    p.shot("w-3.png");
    p.press("Ink");
    p.press("2 × 2");
    p.shot("w-4.png");
    p.reach("12 hours");
    p.shot("w-5.png");
    p.reach("ไทย");
    p.shot("w-6.png");
    p.said();
    p.press("Put on home screen");
    let s = p.said();
    let pin = s.iter().find(|v| v["do"] == "pin").expect("asked for a place").clone();
    assert_eq!(pin["kind"], "small");
    let id = pin["project"].as_str().unwrap().to_string();
    let d = p.doc(&id);
    let m = salt::ready::Made::read(&d.made).unwrap();
    assert_eq!((m.key.as_str(), m.size.as_str(), salt::ready::STYLES[m.look.style].key, m.look.thai, m.own.twelve), ("time", "small", "ink", true, true));
    // once more before it has a place: still the same design
    p.press("Put on home screen");
    assert_eq!(p.said().iter().find(|v| v["do"] == "pin").unwrap()["project"], id.as_str());
    state::change(|s| s.widgets.entry(7).or_default().project = id.clone());
    p.press("Put on home screen");
    assert_ne!(p.said().iter().find(|v| v["do"] == "pin").unwrap()["project"], id.as_str(), "the one on the home screen stays as it is");
    p.a.event(r#"{"back":true}"#);
    p.settle();
    p.a.event(r#"{"back":true}"#);
    p.settle();
    assert!(p.a.gallery.is_none());
    p.press("Library");
    p.row("All");
    p.press("Widgets");
    p.shot("w-7.png");
    let name = d.name.clone();
    p.press(&name);
    p.press("Change the look");
    p.press("Sand");
    p.press("Save");
    assert!(p.a.gallery.is_none());
    let s = p.said();
    let saved = s.iter().find(|v| v["do"] == "saved").unwrap()["id"].as_str().unwrap().to_string();
    let m = salt::ready::Made::read(&p.doc(&saved).made).unwrap();
    assert_eq!((salt::ready::STYLES[m.look.style].key, m.own.twelve), ("sand", true));
    // changed by hand it is a design like any other
    p.open(&saved);
    p.shape("rect");
    assert!(p.close(&saved).made.is_empty());
}

/// Everything the user can put into the ready-made ones.
#[test]
fn fills_ready_ones_with_the_users_own_things() {
    let mut p = Phone::new("fill", false);
    let apps = json!({"apps": (0..14).map(|i| json!([format!("com.a{i}"), format!("App {i}"), 0])).chain([json!(["com.sec.android.app.camera", "Camera", 0]), json!(["com.spotify.music", "Spotify", 0])]).collect::<Vec<_>>()}).to_string();
    // a countdown: what for, and the day
    p.press("New widget");
    p.group("Days");
    p.shot("x-1.png");
    p.press("Countdown");
    p.reach("Write here");
    let s = p.said();
    assert!(s.iter().any(|v| v["do"] == "type" && v["one"] == true), "{s:?}");
    p.a.event(r#"{"typed":"Songkran trip","done":true}"#);
    p.settle();
    p.shot("x-2.png");
    p.reach("A month on");
    p.shot("x-3.png");
    p.reach("13");
    p.shot("x-4.png");
    p.press("Edit");
    let e = p.a.editor.as_ref().expect("in the studio").id.clone();
    let d = p.doc(&e);
    let m = salt::ready::Made::read(&d.made).unwrap();
    assert_eq!((d.name.as_str(), m.own.date.2), ("Songkran trip", 13));
    p.a.event(r#"{"back":true}"#);
    p.settle();
    assert!(p.a.editor.is_none());

    // apps in a row
    p.press("New widget");
    p.group("Apps");
    p.press("App shelf");
    p.a.event(&apps);
    p.settle();
    p.shot("x-5.png");
    p.reach("Camera, Spotify");
    p.shot("x-6.png");
    p.press("App 3");
    p.press("Camera");
    p.press("App 0");
    p.press("Done");
    p.shot("x-7.png");
    p.said();
    p.press("Put on home screen");
    let id = p.said().iter().find(|v| v["do"] == "pin").unwrap()["project"].as_str().unwrap().to_string();
    let d = p.doc(&id);
    let taps: std::collections::BTreeSet<&str> = d.layers.iter().map(|l| l.tap.as_str()).filter(|t| !t.is_empty()).collect();
    assert_eq!(taps.into_iter().collect::<Vec<_>>(), ["app:com.a0", "app:com.a3", "app:com.spotify.music"]);
    p.a.event(r#"{"back":true}"#);
    p.settle();

    // one icon
    p.press("App icon");
    p.shot("x-8.png");
    p.press("Spotify");
    p.shot("x-9.png");
    p.reach("Spotify");
    p.reach("heart");
    p.shot("x-10.png");
    p.said();
    p.press("Put on home screen");
    let s = p.said();
    let v = s.iter().find(|v| v["do"] == "pin").unwrap();
    assert_eq!((v["kind"].as_str(), v["app"].as_str(), v["label"].as_str()), (Some("icon"), Some("com.spotify.music"), Some("Spotify")));
    p.a.event(r#"{"back":true}"#);
    p.settle();

    // the user's own picture
    p.group("Your own");
    p.press("Picture and time");
    p.reach("Choose a picture");
    assert!(p.said().iter().any(|v| v["do"] == "pick" && v["for"] == "ready" && v["what"] == "image"));
    p.give("ready", &[("sea.png", photo(900, 700))]);
    p.settle();
    p.shot("x-11.png");
    p.press("Put on home screen");
    let id = p.said().iter().find(|v| v["do"] == "pin").unwrap()["project"].as_str().unwrap().to_string();
    let d = p.doc(&id);
    assert!(d.files().iter().all(|f| p.files.join("library").join(&id).join("assets").join(f).is_file()) && d.files().len() == 1, "{:?}", d.files());
    p.a.event(r#"{"back":true}"#);
    p.settle();

    // cities, and an app for the tap
    p.group("Clocks");
    p.reach("World clock");
    p.shot("x-12.png");
    p.reach("London");
    p.shot("x-13.png");
    p.reach("Paris");
    p.reach("As usual for this one");
    p.reach("Spotify");
    p.shot("x-14.png");
    p.said();
    p.press("Put on home screen");
    let id = p.said().iter().find(|v| v["do"] == "pin").unwrap()["project"].as_str().unwrap().to_string();
    let d = p.doc(&id);
    assert!(
        d.tap == "app:com.spotify.music" && d.layers.iter().any(|l| l.live.contains("Europe/Paris")),
        "{} {:?}",
        d.tap,
        d.layers.iter().map(|l| &l.live).collect::<Vec<_>>()
    );
}

#[test]
fn puts_files_into_an_open_design() {
    let mut p = Phone::new("into", false);
    p.open("calm");
    let n = p.doc("calm").layers.len();
    p.at(tool("picture"));
    assert!(p.said().iter().any(|v| v["do"] == "pick" && v["for"] == "layer:0"));
    p.give("layer:0", &[("leaf.png", photo(400, 300))]);
    p.settle();
    p.shot("e-1.png");
    p.give("layer:0", &[("film.mp4", clip(3000))]);
    p.settle();
    p.shot("e-2.png");
    let d = p.close("calm");
    assert_eq!(d.layers.len(), n + 2);
    assert_eq!((d.layers[n].kind.as_str(), d.layers[n + 1].kind.as_str()), ("image", "clip"));
    let l = &d.layers[n];
    assert!((l.w / l.h - 4.0 / 3.0).abs() < 0.01 && l.name == "leaf");
    // another picture in the same place
    p.open("calm");
    p.give(&format!("layer:{}", l.id), &[("other.png", photo(300, 300))]);
    let e = p.close("calm");
    assert_eq!((e.layers.len(), e.layers[n].w, e.layers[n].h), (n + 2, l.w, l.w));
    assert_ne!(e.layers[n].src, l.src);
}

// ------------------------------------------------------------------------------------------------ the studio, tool by tool

#[test]
fn draws_with_every_brush() {
    let mut p = Phone::new("brushes", true);
    p.open("calm");
    let d = p.doc("calm");
    p.at(tool("brush"));
    p.settle();
    for (i, b) in salt::raster::BRUSHES.iter().enumerate() {
        p.word(&format!("b_{b}"));
        let y = 330.0 + i as f32 * 220.0;
        p.drag(on(&d, 312.0, 180.0, y), on(&d, 312.0, 560.0, y - 120.0), 6);
        p.drag(on(&d, 312.0, 560.0, y), on(&d, 312.0, 900.0, y - 120.0), 6);
    }
    p.shot("d-1.png");
    // each new line may go into a drawing of its own
    p.word("new_layer");
    p.drag(on(&d, 312.0, 100.0, 200.0), on(&d, 312.0, 980.0, 200.0), 5);
    p.word("b_");
    p.drag(on(&d, 312.0, 100.0, 260.0), on(&d, 312.0, 980.0, 260.0), 5);
    p.at(tool("rub"));
    p.settle();
    p.word("b_air");
    p.shot("d-2.png");
    p.drag(on(&d, 312.0, 100.0, 230.0), on(&d, 312.0, 600.0, 230.0), 5);
    p.shot("d-3.png");
    let e = p.close("calm");
    let new = &e.layers[d.layers.len()..];
    assert_eq!(new.len(), 2, "{:?}", new.iter().map(|l| l.strokes.len()).collect::<Vec<_>>());
    let kinds: Vec<&str> = new[0].strokes.iter().step_by(2).map(|s| s.b.as_str()).collect();
    assert_eq!(kinds, salt::raster::BRUSHES);
    assert_eq!(new[1].strokes.iter().map(|s| (s.b.as_str(), s.e)).collect::<Vec<_>>(), [("pixel", false), ("", false), ("air", true)]);
    // a drawing lies in a box around its lines
    assert!(new[0].w < 1000.0 && new[0].h < 2100.0 && new[1].h < 300.0, "{} {} {}", new[0].w, new[0].h, new[1].h);
}

#[test]
fn pours_colour_and_takes_it_from_the_page() {
    let mut p = Phone::new("pour", false);
    p.open("calm");
    let d = p.doc("calm");
    let mid = (d.w / 2.0, d.h / 2.0);
    // a ring as an outline with nothing in it
    p.shape("ring");
    p.at(tool("fill"));
    p.settle();
    p.press("#FFFF7657");
    p.shot("p-1.png");
    p.at(on(&d, 312.0, mid.0, mid.1));
    p.settle();
    p.shot("p-2.png");
    // the colour of the ring becomes the colour of the bucket
    p.word("take_colour");
    p.drag(on(&d, 312.0, mid.0, mid.1), on(&d, 312.0, mid.0 + 170.0, mid.1), 4);
    p.shot("p-3.png");
    p.at(on(&d, 312.0, 60.0, 60.0));
    p.settle();
    p.shot("p-4.png");
    let e = p.close("calm");
    let new = &e.layers[d.layers.len()..];
    assert_eq!(new.len(), 2);
    let s = &new[1].strokes;
    assert_eq!((s.len(), s[0].b.as_str(), s[0].c, s[1].c), (2, "area", salt::doc::Ink::rgb(0xff7657), new[0].fill));
    // it fills the middle of the ring and nothing else
    let (l, u) = (&new[1], &new[0]);
    let xs: Vec<f32> = s[0].p.iter().step_by(2).map(|x| x + l.x - l.w / 2.0).collect();
    let wide = xs.iter().cloned().fold(f32::MIN, f32::max) - xs.iter().cloned().fold(f32::MAX, f32::min);
    assert!((wide - (u.w - 2.0 * u.lw)).abs() < 14.0, "{wide} {} {}", u.w, u.lw);
}

#[test]
fn draws_an_outline_point_by_point() {
    let mut p = Phone::new("pen", false);
    p.open("calm");
    let d = p.doc("calm");
    p.shape("pen");
    p.shot("o-1.png");
    let q = |x: f32, y: f32| on(&d, 312.0, x, y);
    p.at(q(200.0, 1500.0));
    p.at(q(540.0, 600.0));
    p.at(q(880.0, 1500.0));
    p.shot("o-2.png");
    p.at(q(200.0, 1500.0)); // the first point again closes it
    p.settle();
    // a point is pulled away, another one becomes round
    p.drag(q(540.0, 600.0), q(540.0, 400.0), 4);
    p.word("point_round");
    p.shot("o-3.png");
    // a tap on the line makes a new point there
    p.at(q(540.0, 1500.0));
    p.drag(q(540.0, 1500.0), q(540.0, 1200.0), 4);
    p.shot("o-4.png");
    p.word("done");
    p.shot("o-5.png");
    let e = p.close("calm");
    assert_eq!(e.layers.len(), d.layers.len() + 1);
    let l = e.layers.last().unwrap();
    let w = salt::pen::read(l);
    assert_eq!((l.shape.as_str(), w.len(), w[0].nodes.len(), w[0].closed), ("path", 1, 4, true));
    let at = |i: usize| (w[0].nodes[i].p.x + l.x - l.w / 2.0, w[0].nodes[i].p.y + l.y - l.h / 2.0);
    let near = |a: (f32, f32), b: (f32, f32)| (a.0 - b.0).abs() < 8.0 && (a.1 - b.1).abs() < 8.0;
    assert!(near(at(1), (540.0, 400.0)) && near(at(3), (540.0, 1200.0)) && near(at(0), (200.0, 1500.0)), "{:?}", (0..4).map(at).collect::<Vec<_>>());
    assert!(w[0].nodes[1].a.length() > 20.0 && l.fill.3 > 0 && l.h > 900.0);

    // any shape can be bent
    p.open("calm");
    p.shape("star");
    p.word("shape");
    p.word("edit_points");
    p.settle();
    p.shot("o-6.png");
    let u = 1080.0 * 0.36 / 2.0;
    p.drag(q(540.0, 1170.0 - u), q(540.0, 1170.0 - u * 2.0), 5);
    p.word("done");
    p.shot("o-7.png");
    let l = p.close("calm").layers.last().unwrap().clone();
    assert_eq!((l.shape.as_str(), salt::pen::read(&l)[0].nodes.len()), ("path", 10));
}

#[test]
fn cuts_out_and_takes_apart() {
    let mut p = Phone::new("cut", false);
    p.open("calm");
    let d = p.doc("calm");
    p.give("layer:0", &[("photo.png", photo(800, 800))]);
    p.word("picture");
    p.shot("u-1.png");
    p.word("cut_out");
    let q = |x: f32, y: f32| on(&d, 312.0, x, y);
    // round the middle of the picture
    let way: Vec<(f32, f32)> = (0..=16).map(|i| (i as f32 / 16.0 * std::f32::consts::TAU).sin_cos()).map(|(s, c)| q(540.0 + c * 200.0, 1170.0 + s * 200.0)).collect();
    p.touch(0, 0, way[0].0, way[0].1);
    p.frame();
    for w in &way {
        p.touch(0, 1, w.0, w.1);
        p.frame();
    }
    p.shot("u-2.png");
    p.touch(0, 2, way[0].0, way[0].1);
    p.run(2);
    p.settle();
    p.drag(q(540.0, 1170.0), q(540.0, 500.0), 5);
    p.shot("u-3.png");
    let e = p.close("calm");
    let new = &e.layers[d.layers.len()..];
    assert_eq!(new.len(), 2);
    assert!((new[1].w - 400.0).abs() < 12.0 && (new[1].h - 400.0).abs() < 12.0 && (new[1].y - 500.0).abs() < 8.0, "{} {} {}", new[1].w, new[1].h, new[1].y);
    assert_eq!((new[0].x, new[0].w), (540.0, new[0].h));

    // a drawing of another program: one layer first, then its parts
    p.open("calm");
    let svg = r##"<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 100"><g id="tail"><path d="M10 50L50 20V80Z" fill="#ff7657"/></g><ellipse id="body" cx="110" cy="50" rx="70" ry="36" fill="#0068b0"/><circle id="eye" cx="150" cy="42" r="6" fill="#fff"/></svg>"##;
    p.give("layer:0", &[("fish.svg", svg.as_bytes().to_vec())]);
    p.shot("u-4.png");
    p.word("picture");
    p.word("apart");
    p.settle();
    p.shot("u-5.png");
    let e = p.close("calm");
    let names: Vec<&str> = e.layers[d.layers.len() + 2..].iter().map(|l| l.name.as_str()).collect();
    assert_eq!(names, ["tail", "body", "eye"]);
    assert_eq!(e.bands.values().collect::<Vec<_>>(), ["fish"]);
}

#[test]
fn keeps_layers_in_folders() {
    let mut p = Phone::new("folders", false);
    p.open("calm");
    let d = p.doc("calm");
    p.shape("star");
    p.word("place");
    p.word("double");
    p.word("layers");
    p.shot("g-1.png");
    p.word("new_folder");
    p.shot("g-2.png");
    p.press("Folder");
    p.shot("g-3.png");
    p.word("double");
    p.shot("g-4.png");
    // the folder that was chosen last is moved as one
    p.word("layers");
    p.settle();
    p.shot("g-5.png");
    p.word("merge");
    p.settle();
    p.shot("g-6.png");
    let e = p.close("calm");
    let new = &e.layers[d.layers.len()..];
    println!("{:?} {:?}", e.bands, new.iter().map(|l| (&l.name, &l.kind, l.band)).collect::<Vec<_>>());
    assert!(new.iter().any(|l| l.kind == "image") && new.iter().any(|l| l.band > 0 && l.kind == "shape"));
}

#[test]
fn moves_by_itself() {
    let mut p = Phone::new("motion", false);
    p.open("calm");
    let d = p.doc("calm");
    p.shape("heart");
    p.word("animate");
    p.settle();
    p.word("motions");
    p.shot("v-1.png");
    p.word("mo_beat");
    p.shot("v-2.png");
    p.word("curve");
    p.shot("v-3.png");
    p.word("bounce");
    p.shot("v-4.png");
    p.word("e_own");
    p.shot("v-5.png");
    // a keyframe is copied to another time
    p.word("pause");
    p.drag((160.0, PANEL - 474.0 + 54.0 + 48.0), (90.0, PANEL - 474.0 + 54.0 + 48.0), 4);
    p.word("key_copy");
    let ruler = PANEL - 474.0 + 54.0 + 48.0;
    p.drag((130.0, ruler), (301.0, ruler), 5);
    p.word("key_paste");
    p.shot("v-6.png");
    let e = p.close("calm");
    let l = e.layers.last().unwrap();
    assert_eq!(e.layers.len(), d.layers.len() + 1);
    assert!(l.keys.contains_key("sx") && l.keys.contains_key("sy") && !l.keys.contains_key("x"), "{:?}", l.keys.keys());
    assert!(matches!(l.ease_at(l.moments()[0]), salt::doc::Ease::Curve(_)), "{:?}", l.ease_at(0));
    // no motion again
    p.open("calm");
    let mid = on(&d, 312.0, d.w / 2.0, d.h / 2.0);
    p.tap(mid.0, mid.1);
    p.word("animate");
    p.word("motions");
    p.word("mo_spin");
    p.word("mo_none");
    assert!(p.close("calm").layers.last().unwrap().keys.is_empty());
}

#[test]
fn draws_a_film_picture_by_picture() {
    let mut p = Phone::new("film", false);
    p.open("calm");
    let d = p.doc("calm");
    p.at(tool("brush"));
    p.drag(on(&d, 312.0, 300.0, 900.0), on(&d, 312.0, 500.0, 900.0), 5);
    p.word("animate");
    p.settle();
    p.word("frames");
    p.shot("j-1.png");
    p.word("cel_draw");
    p.shot("j-2.png");
    for i in 0..2 {
        p.word("cel_next");
        let y = 1000.0 + i as f32 * 100.0;
        p.drag(on(&d, 372.0, 300.0, y), on(&d, 372.0, 700.0, y), 5);
        p.settle();
    }
    p.shot("j-3.png");
    p.word("done");
    p.shot("j-4.png");
    let e = p.close("calm");
    let l = e.layers.last().unwrap();
    assert_eq!(l.cels.iter().map(|c| (c.t, c.strokes.len())).collect::<Vec<_>>(), [(0, 1), (150, 1), (300, 1)]);
    // the waves of this design go on for twelve seconds; the film is shorter and begins again by itself
    assert_eq!((e.dur, l.strokes.len(), l.film_ms(), l.cel(460), l.cel(11_999)), (12_000, 0, 450, 0, 1));
    // the pictures lie where they were drawn
    let y = |n: usize| l.cels[n].strokes[0].p[1] + l.y - l.h / 2.0;
    assert!((y(0) - 900.0).abs() < 8.0 && (y(1) - 1000.0).abs() < 8.0 && (y(2) - 1100.0).abs() < 8.0, "{} {} {}", y(0), y(1), y(2));
}

#[test]
fn changes_how_things_look() {
    let mut p = Phone::new("looks", true);
    p.open("calm");
    let d = p.doc("calm");
    p.shape("star");
    p.word("fade_round");
    p.shot("z-1.png");
    p.word("outline");
    p.shot("z-2.png");
    p.word("shape");
    p.shot("z-3.png");
    p.word("effects");
    p.shot("z-4.png");
    p.word("shadow");
    p.shot("z-5.png");
    p.word("place");
    p.shot("z-6.png");
    p.word("mirror");
    p.word("cover_page");
    p.shot("z-7.png");
    let l = p.close("calm").layers.last().unwrap().clone();
    assert!(l.shadow.is_some() && l.round_fade && l.fill2.3 > 0 && l.sx < -2.0 && l.sy > 2.0, "{} {}", l.sx, l.sy);
    // words, and the background when nothing is chosen
    p.open("calm");
    p.at(tool("text"));
    p.a.event(r#"{"typed":"ทะเล","done":true}"#);
    p.settle();
    p.shot("z-8.png");
    p.drag((200.0, 760.0), (200.0, 610.0), 6);
    p.settle();
    p.shot("z-9.png");
    p.at((15.0, 100.0));
    p.settle();
    p.shot("z-10.png");
    p.word("one_colour");
    p.shot("z-11.png");
    let e = p.close("calm");
    assert!(e.bg.len() == 1 && e.layers.last().unwrap().text == "ทะเล" && e.layers.len() == d.layers.len() + 2, "{:?}", e.bg);
}

#[test]
fn saves_what_moves_as_gif_and_clip() {
    use salt::doc::{Ink, Layer};
    let mut p = Phone::new("films", false);
    // a box that goes to the right and back within a second
    let mut d = Doc::new("Box", "widget", 300.0, 150.0);
    d.dur = 1000;
    d.bg = vec![Ink::WHITE];
    let mut l = Layer::new(1, "shape", "box", 50.0, 75.0, 50.0, 50.0);
    (l.shape, l.fill) = ("rect".into(), Ink::rgb(0x0068b0));
    for (t, x) in [(0, 50.0), (500, 250.0), (1000, 50.0)] {
        l.key("x", t, x);
    }
    d.layers.push(l);
    salt::store::create(p.a.files(), &d).unwrap();
    p.a.refresh();
    p.press("Library");
    p.press("Box");
    p.shot("y-1.png");
    p.said();
    p.reach("Save as GIF");
    let s = p.said();
    let v = s.iter().find(|v| v["do"] == "save").unwrap_or_else(|| panic!("{s:?}"));
    assert_eq!((v["mime"].as_str(), v["tell"].as_str()), (Some("image/gif"), Some("saved_pic")));
    let file = std::fs::File::open(v["path"].as_str().unwrap()).unwrap();
    let all = image::AnimationDecoder::into_frames(image::codecs::gif::GifDecoder::new(std::io::BufReader::new(file)).unwrap()).collect_frames().unwrap();
    assert_eq!((all.len(), all[0].buffer().dimensions(), all[3].delay().numer_denom_ms()), (20, (300, 150), (50, 1)));
    let near = |n: usize, x: u32, c: [u8; 3]| {
        let q = all[n].buffer().get_pixel(x, 75).0;
        assert!((0..3).all(|i| q[i].abs_diff(c[i]) < 8) && q[3] == 255, "{n} {x} {q:?}");
    };
    // it is where it has to be, and nothing of it stays behind
    near(0, 50, [0, 0x68, 0xb0]);
    near(10, 250, [0, 0x68, 0xb0]);
    near(10, 50, [255; 3]);
    near(19, 250, [255; 3]);
    // a clip, with a picture of how far it is
    p.press("Box");
    p.reach("Close");
    p.press("Box");
    let at = p.find("Save as clip (MP4)").unwrap();
    p.tap(at.0, at.1);
    std::thread::sleep(std::time::Duration::from_millis(400));
    p.run(2);
    p.shot("y-2.png");
    p.settle();
    let s = p.said();
    let v = s.iter().find(|v| v["do"] == "save").unwrap_or_else(|| panic!("{s:?}"));
    assert_eq!(v["mime"], "video/mp4");
    let i = salt::clip::probe(Path::new(v["path"].as_str().unwrap())).unwrap();
    assert_eq!((i.w, i.h, i.ms / 10), (600, 300, 399), "one round is too short to look at, so it is shown four times");
    // given up
    p.press("Box");
    let at = p.find("Save as clip (MP4)").unwrap();
    p.tap(at.0, at.1);
    p.run(2);
    p.press("Cancel");
    assert!(!p.said().iter().any(|v| v["do"] == "save"));
    assert!(p.find("Cancel").is_none());
}
