//! Opens the whole app without a phone: touches it like a finger and looks at the pictures it draws.
use salt::{
    app::App,
    doc::Doc,
    gpu::{FORMAT, Gpu, Tex},
};
use std::{
    path::{Path, PathBuf},
    sync::Arc,
};

/// The user's phone at half its size, so that drawing without a graphics chip stays quick.
const W: u32 = 540;
const H: u32 = 1170;
const D: f32 = 1.3125;

struct Phone {
    a: App,
    t: Tex,
    now: f64,
    files: PathBuf,
}

impl Phone {
    fn new(name: &str, thai: bool) -> Phone {
        let root = PathBuf::from(concat!(env!("CARGO_MANIFEST_DIR"), "/../app/src/main/assets"));
        let files = std::env::temp_dir().join("salt-pages").join(name);
        let _ = std::fs::remove_dir_all(&files);
        for f in std::fs::read_dir(root.join("samples")).unwrap() {
            let f = f.unwrap();
            let d = files.join("library").join(f.file_name());
            std::fs::create_dir_all(d.join("assets")).unwrap();
            std::fs::copy(f.path().join("project.json"), d.join("project.json")).unwrap();
            if std::fs::read_to_string(d.join("project.json")).unwrap().contains("shark.glb") {
                std::fs::copy(root.join("models/shark.glb"), d.join("assets/shark.glb")).unwrap();
            }
        }
        let g = Arc::new(Gpu::open(Gpu::instance(false), None).expect("graphics"));
        let read = |n: &str| std::fs::read_to_string(root.join(n)).unwrap();
        let mut a = App::new(g.clone(), FORMAT, files.clone(), &read("words.json"), &read("icons.json"));
        (a.size, a.density, a.top, a.bottom) = ((W, H), D, 34.0, 48.0);
        a.event(&serde_json::json!({"lang": if thai { "th" } else { "en" }, "home": "sea", "lock": "calm", "last": "swim", "facts": {"tz": 25200}}).to_string());
        let t = g.canvas(W, H);
        let mut p = Phone { a, t, now: 1.0, files };
        p.run(2);
        p
    }
    fn frame(&mut self) -> f64 {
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
    fn said(&mut self) -> Vec<serde_json::Value> {
        self.a.out.drain(..).map(|s| serde_json::from_str(&s).unwrap()).collect()
    }
    fn doc(&self, id: &str) -> Doc {
        Doc::parse(&std::fs::read_to_string(self.files.join("library").join(id).join("project.json")).unwrap()).unwrap()
    }
}

const BAR: f32 = H as f32 / D - 48.0 - 31.0;
fn tab(i: usize) -> (f32, f32) {
    (411.4 / 4.0 * (i as f32 + 0.5), BAR)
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
    let t = tab(1);
    p.tap(t.0, t.1);
    p.settle();
    p.shot(&format!("{n}-2.png"));
    let t = tab(2);
    p.tap(t.0, t.1);
    p.settle();
    p.shot(&format!("{n}-3.png"));
    let t = tab(3);
    p.tap(t.0, t.1);
    p.settle();
    p.shot(&format!("{n}-4.png"));
    p.drag((200.0, 600.0), (200.0, 60.0), 6);
    p.settle();
    p.settle();
    p.shot(&format!("{n}-4b.png"));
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
/// Middle of a tool in the editor's row (0 move … 6 three).
fn tool(i: usize) -> (f32, f32) {
    let w = (411.4 - 16.0) / 7.0;
    (8.0 + w * (i as f32 + 0.5), PANEL - 312.0 + 8.0 + 38.0 + 8.0 + 29.0)
}

impl Phone {
    fn at(&mut self, q: (f32, f32)) {
        self.tap(q.0, q.1);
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
    p.at(tool(3));
    p.shot("s-2.png");
    p.tap(60.0, tool(3).1 + 80.0);
    p.settle();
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
    p.at(tool(3));
    p.tap(60.0, tool(3).1 + 80.0);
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
    p.at(tool(3));
    p.tap(60.0, tool(3).1 + 80.0);
    p.at(undo);
    p.frame();
    assert_eq!(p.close("calm").layers.len(), n + 1);
}

#[test]
fn draws_with_the_brush_and_rubs() {
    let mut p = Phone::new("brush", false);
    p.open("calm");
    p.at(tool(1));
    p.shot("b-1.png");
    let n = p.doc("calm").layers.len();
    p.drag((150.0, 160.0), (260.0, 260.0), 8);
    p.drag((260.0, 160.0), (150.0, 260.0), 8);
    p.shot("b-2.png");
    p.at(tool(2));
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
    p.at(tool(3));
    p.tap(60.0, tool(3).1 + 80.0); // a square in the middle, already chosen
    quick(&mut p, &[(20.0, 120.0)]);
    p.shot("f-1.png");
    p.drag(mid, (mid.0 + 40.0, mid.1), 4); // a tap beside the page lets go of it, so this moves nothing
    quick(&mut p, &[mid]);
    p.shot("f-2.png");
    p.drag(mid, (mid.0, mid.1 - 50.0), 4); // a tap on it chooses it again
    quick(&mut p, &[(mid.0, mid.1 - 50.0), (mid.0 + 10.0, mid.1 - 50.0), (mid.0 + 30.0, mid.1 - 50.0)]); // pulled aside in one go
    let line = [(130.0, 300.0), (150.0, 320.0), (190.0, 330.0), (230.0, 310.0), (250.0, 280.0)];
    p.at(tool(1));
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
    assert_eq!(b[0].p.len(), 10);
    for (a, b) in b[0].p.iter().zip(&b[1].p) {
        assert!((a - b).abs() < 0.11, "{a} {b}");
    }
}

#[test]
fn writes_words() {
    let mut p = Phone::new("words", true);
    p.open("calm");
    p.at(tool(4));
    let s = p.said();
    assert!(s.iter().any(|v| v["do"] == "type"), "{s:?}");
    p.a.event(r#"{"typed":"ปิ่นน้ำที่นี่","done":false}"#);
    p.frame();
    p.a.event(r#"{"typed":"ปิ่นน้ำที่นี่","done":true}"#);
    p.settle();
    p.shot("w-1.png");
    p.tap(110.0, tool(0).1 + 53.0);
    p.settle();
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
    p.at(tool(3));
    p.tap(150.0, tool(3).1 + 80.0);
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
    let y = tool(0).1 + 53.0;
    let mid = (205.7, 34.0 + 52.0 + (PANEL - 312.0 - 86.0) / 2.0);
    let old = p.doc("swim").layers.iter().find(|l| l.model.is_some()).unwrap().clone();
    p.tap(mid.0, mid.1);
    p.settle();
    p.shot("m-2.png");
    p.drag(mid, (mid.0 + 60.0, mid.1 + 20.0), 5);
    p.shot("m-3.png");
    p.tap(120.0, y);
    p.settle();
    p.shot("m-4.png");
    p.tap(190.0, y);
    p.settle();
    p.shot("m-5.png");
    p.tap(265.0, y);
    p.settle();
    p.shot("m-6.png");
    p.tap(330.0, y);
    p.settle();
    p.shot("m-7.png");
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

#[test]
fn sheets_and_questions() {
    let mut p = Phone::new("sheets", false);
    p.settle();
    p.tap(110.0, 200.0);
    p.settle();
    p.shot("q-1.png");
    p.tap(60.0, H as f32 / D - 48.0 - 120.0);
    p.settle();
    let s = p.said();
    assert!(s.iter().any(|v| v["do"] == "state" && v["home"].is_string()), "{s:?}");
    let t = tab(1);
    p.tap(t.0, t.1);
    p.settle();
    p.tap(80.0, 240.0);
    p.settle();
    p.shot("q-2.png");
    p.tap(100.0, H as f32 / D - 48.0 - 40.0);
    p.settle();
    p.shot("q-3.png");
    let n = p.a.items.len();
    p.tap(300.0, H as f32 / D - 48.0 - 92.0);
    p.settle();
    assert_eq!(p.a.items.len(), n - 1);
    p.shot("q-4.png");
}
