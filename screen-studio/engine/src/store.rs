//! The library on disk: one folder for each design with project.json, assets/ and thumb.png.

use crate::{
    doc::{Doc, Ink, Layer, Model},
    zip,
};
use std::{
    collections::HashMap,
    path::{Path, PathBuf},
    sync::atomic::{AtomicU32, Ordering},
    time::{Duration, SystemTime, UNIX_EPOCH},
};

/// The designs that are there from the beginning, newest first, and since which [VERSION].
const FIRST: [(&str, &str, u32); 10] = [
    ("town", include_str!("../samples/town.json"), 3),
    ("winter", include_str!("../samples/winter.json"), 3),
    ("calm", include_str!("../samples/calm.json"), 1),
    ("clock", include_str!("../samples/clock.json"), 1),
    ("coral", include_str!("../samples/coral.json"), 1),
    ("deep", include_str!("../samples/deep.json"), 1),
    ("night", include_str!("../samples/night.json"), 1),
    ("sea", include_str!("../samples/sea.json"), 1),
    ("sway", include_str!("../samples/sway.json"), 1),
    ("swim", include_str!("../samples/swim.json"), 1),
];
pub static SHARK: &[u8] = include_bytes!("../models/shark.glb");

/// A name that can be a folder and nothing else.
pub fn good(id: &str) -> bool {
    (1..=40).contains(&id.len()) && id.bytes().all(|c| c.is_ascii_alphanumeric())
}
pub fn dir(files: &Path, id: &str) -> PathBuf {
    files.join("library").join(if good(id) { id } else { "none" })
}
pub fn has(files: &Path, id: &str) -> bool {
    good(id) && dir(files, id).join("project.json").is_file()
}
/// When a file was written, in milliseconds.
pub fn changed(p: &Path) -> u64 {
    std::fs::metadata(p).and_then(|m| m.modified()).ok().and_then(|t| t.duration_since(UNIX_EPOCH).ok()).map_or(0, |d| d.as_millis() as u64)
}
pub fn now() -> u64 {
    since() as u64
}
fn since() -> u128 {
    SystemTime::now().duration_since(UNIX_EPOCH).map_or(0, |d| d.as_millis())
}

/// A name no other design has.
pub fn new_id() -> String {
    static N: AtomicU32 = AtomicU32::new(0);
    let mut t = since() * 1000 + (std::process::id() as u128 * 7 + N.fetch_add(1, Ordering::Relaxed) as u128) % 1000;
    let mut s = vec![];
    while t > 0 {
        s.push(b"0123456789abcdefghijklmnopqrstuvwxyz"[(t % 36) as usize]);
        t /= 36;
    }
    s.reverse();
    String::from_utf8(s).unwrap_or_default()
}

pub fn load(files: &Path, id: &str) -> Result<Doc, String> {
    Doc::parse(&std::fs::read_to_string(dir(files, id).join("project.json")).map_err(|e| e.to_string())?)
}
/// Written next to the old one first, so a crash can't leave half a file.
pub fn save(files: &Path, id: &str, d: &Doc) -> Result<(), String> {
    write(&dir(files, id), &d.text())
}
fn write(dir: &Path, text: &str) -> Result<(), String> {
    let t = dir.join("project.tmp");
    std::fs::create_dir_all(dir.join("assets")).and_then(|_| std::fs::write(&t, text)).and_then(|_| std::fs::rename(&t, dir.join("project.json"))).map_err(|e| e.to_string())
}
/// So many designs fit into the library.
pub const MOST: usize = 400;
pub fn room(files: &Path) -> Result<(), String> {
    let n = std::fs::read_dir(files.join("library")).map_or(0, |d| d.count());
    if n < MOST { Ok(()) } else { Err("too_many".into()) }
}
pub fn create(files: &Path, d: &Doc) -> Result<String, String> {
    room(files)?;
    let id = new_id();
    save(files, &id, d)?;
    Ok(id)
}
pub fn copy(files: &Path, id: &str) -> Result<String, String> {
    room(files)?;
    let mut d = load(files, id)?;
    let n = new_id();
    let (a, b) = (dir(files, id).join("assets"), dir(files, &n).join("assets"));
    let done = (|| -> std::io::Result<()> {
        std::fs::create_dir_all(&b)?;
        for f in std::fs::read_dir(&a).into_iter().flatten() {
            let f = f?;
            std::fs::copy(f.path(), b.join(f.file_name()))?;
        }
        Ok(())
    })()
    .map_err(|e| e.to_string());
    d.name += " 2";
    if let Err(e) = done.and_then(|_| save(files, &n, &d)) {
        let _ = std::fs::remove_dir_all(dir(files, &n));
        return Err(e);
    }
    Ok(n)
}
pub fn delete(files: &Path, id: &str) {
    if good(id) {
        let _ = std::fs::remove_dir_all(dir(files, id));
    }
}
/// Takes away files that no layer uses any more.
pub fn tidy(files: &Path, id: &str, d: &Doc) {
    let used = d.files();
    for f in std::fs::read_dir(dir(files, id).join("assets")).into_iter().flatten().flatten() {
        if f.file_name().to_str().is_some_and(|n| !used.contains(&n)) {
            let _ = std::fs::remove_file(f.path());
        }
    }
}

/// The paper shark, for a design that wants something in 3D to begin with.
pub fn shark(files: &Path, id: &str) -> Result<(), String> {
    let a = dir(files, id).join("assets");
    std::fs::create_dir_all(&a).and_then(|_| std::fs::write(a.join("shark.glb"), SHARK)).map_err(|e| e.to_string())
}

/// The first launch brings a few designs to play with; a newer version brings its new ones once.
pub fn begin(files: &Path, had: u32) {
    let first = !files.join("library").is_dir();
    if !first && had >= VERSION {
        return;
    }
    for (n, (id, text, since)) in FIRST.iter().enumerate() {
        if (first || had < *since && !has(files, id)) && write(&dir(files, id), text).is_ok() {
            if text.contains("shark.glb") {
                let _ = shark(files, id);
            }
            let t = SystemTime::now() - Duration::from_secs(n as u64 + 1);
            let _ = std::fs::File::options().write(true).open(dir(files, id).join("project.json")).and_then(|f| f.set_modified(t));
        }
    }
}
/// Goes up when there are new designs in [begin].
pub const VERSION: u32 = 3;

// ------------------------------------------------------------------------------------------------ pages of a size

/// The sizes a design can begin with: name, kind, cells across and down (0 = the whole screen).
pub const SIZES: [(&str, &str, u32, u32); 9] = [
    ("paper", "paper", 0, 0),
    ("three", "paper", 0, 0),
    ("wide", "widget", 4, 2),
    ("small", "widget", 2, 2),
    ("bar", "widget", 4, 1),
    ("half", "widget", 2, 1),
    ("big", "widget", 4, 4),
    ("tall", "widget", 2, 4),
    ("icon", "icon", 1, 1),
];
/// Page size and kind.
pub fn size(what: &str, screen: (f32, f32)) -> (f32, f32, &'static str) {
    match SIZES.iter().find(|s| s.0 == what) {
        Some((_, k, 1, 1)) => (250.0, 275.0, k),
        Some((_, k, x, y)) if *x > 0 => ([0.0, 0.0, 500.0, 755.0, 1010.0][*x as usize], [0.0, 270.0, 550.0, 830.0, 1110.0][*y as usize], k),
        _ => (screen.0.min(screen.1).max(1.0), screen.0.max(screen.1).max(1.0), "paper"),
    }
}
/// Which of the sizes a page is closest to.
pub fn nearest(w: f32, h: f32, kind: &str) -> &'static str {
    let far = |s: &(&'static str, &str, u32, u32)| {
        let (a, b, _) = size(s.0, (1080.0, 2340.0));
        ((a / w).ln().abs() + (b / h).ln().abs() + ((a / b) / (w / h)).ln().abs() * 2.0).abs()
    };
    SIZES.iter().filter(|s| s.1 == kind && s.0 != "three").min_by(|a, b| far(a).total_cmp(&far(b))).map_or("wide", |s| s.0)
}
/// An empty page, or the paper shark for a 3D scene.
pub fn fresh(files: &Path, what: &str, name: &str, screen: (f32, f32)) -> Result<String, String> {
    let (w, h, kind) = size(what, screen);
    let mut d = Doc::new(name, kind, w, h);
    if kind != "paper" {
        d.bg = vec![Ink::CLEAR];
    }
    if what != "three" {
        return create(files, &d);
    }
    d.bg = vec![Ink::WHITE, Ink::rgb(0xdcebf5)];
    let mut l = Layer::new(1, "model", "Shark", w / 2.0, h / 2.0, w, w);
    l.model = Some(Model { src: "shark.glb".into(), ..Default::default() });
    d.layers.push(l);
    let id = create(files, &d)?;
    shark(files, &id)?;
    Ok(id)
}

// ------------------------------------------------------------------------------------------------ what is there

#[derive(Clone, Debug, Default)]
pub struct Item {
    pub id: String,
    pub name: String,
    pub kind: String,
    pub w: f32,
    pub h: f32,
    pub moves: bool,
    pub solid: bool,
    /// a picture or clip of the user's own
    pub shot: bool,
    /// how long its clip is (ms)
    pub clip: i32,
    /// a GIF or something like it
    pub film: bool,
    /// the drawn scene in it, and its weather
    pub scene: String,
    pub weather: String,
    /// made from a recipe, so its look can be changed with a tap
    pub made: bool,
    pub changed: u64,
}
impl Item {
    fn of(id: &str, d: Doc, changed: u64) -> Item {
        Item {
            id: id.into(),
            moves: d.moves(),
            solid: d.layers.iter().any(|l| l.model.is_some()),
            shot: d.from == "shot" && d.layers.len() == 1,
            clip: d.layers.iter().filter(|l| l.kind == "clip").map(|l| if l.to > l.from { l.to - l.from } else { l.len }).max().unwrap_or(0),
            film: d.layers.iter().any(|l| l.frames.len() > 1),
            scene: d.scene().map(|l| l.shape.clone()).unwrap_or_default(),
            weather: d.scene().map(|l| l.d.clone()).unwrap_or_default(),
            made: !d.made.is_empty(),
            name: d.name,
            kind: d.kind,
            w: d.w,
            h: d.h,
            changed,
        }
    }
}

/// Everything in the library. Only what was changed is read again.
#[derive(Default)]
pub struct Lib {
    have: HashMap<String, Item>,
}
impl Lib {
    pub fn list(&mut self, files: &Path) -> Vec<Item> {
        let mut seen = HashMap::new();
        for e in std::fs::read_dir(files.join("library")).into_iter().flatten().flatten() {
            let Some(id) = e.file_name().into_string().ok().filter(|i| good(i)) else { continue };
            let t = changed(&e.path().join("project.json"));
            if t == 0 {
                continue;
            }
            let i = match self.have.remove(&id) {
                Some(i) if i.changed == t => i,
                _ => match load(files, &id) {
                    Ok(d) => Item::of(&id, d, t),
                    Err(_) => continue,
                },
            };
            seen.insert(id, i);
        }
        self.have = seen;
        let mut v: Vec<Item> = self.have.values().cloned().collect();
        v.sort_by(|a, b| b.changed.cmp(&a.changed).then_with(|| a.id.cmp(&b.id)));
        v
    }
}

// ------------------------------------------------------------------------------------------------ one file to send

/// The name as a file may have it.
pub fn plain(name: &str) -> String {
    let s: String = name.chars().filter(|c| c.is_alphanumeric() || " _-".contains(*c) || ('\u{e00}'..='\u{e7f}').contains(c)).collect();
    let s = s.trim();
    if s.is_empty() { "project".into() } else { s.chars().take(60).collect() }
}
/// The whole design as one file.
pub fn pack(files: &Path, id: &str, out: &Path) -> Result<PathBuf, String> {
    let d = load(files, id)?;
    let from = dir(files, id);
    let to = out.join(format!("{}.salt.zip", plain(&d.name)));
    std::fs::create_dir_all(out).map_err(|e| e.to_string())?;
    let mut all = vec![("project.json".to_string(), from.join("project.json"))];
    let mut seen = std::collections::HashSet::new();
    all.extend(d.files().into_iter().filter(|n| seen.insert(n.to_string())).map(|n| (format!("assets/{n}"), from.join("assets").join(n))).filter(|f| f.1.is_file()));
    zip::write(&to, &all)?;
    Ok(to)
}
/// Opens such a file. Names that point outside are refused, and so is anything unreasonably big.
pub fn unpack(files: &Path, from: &Path) -> Result<String, String> {
    let mut f = std::fs::File::open(from).map_err(|e| e.to_string())?;
    let all = zip::list(&mut f)?;
    if !all.iter().any(|e| e.name == "project.json") {
        return Err("bad_file".into());
    }
    room(files)?;
    let id = new_id();
    let d = dir(files, &id);
    let mut left = 400u64 << 20;
    let done = (|| -> Result<(), String> {
        std::fs::create_dir_all(d.join("assets")).map_err(|e| e.to_string())?;
        for e in &all {
            let to = match e.name.strip_prefix("assets/") {
                Some(n) if !n.is_empty() && !n.contains("..") && !n.starts_with('.') && !n.contains(['/', '\\', '\0', ':']) => d.join("assets").join(n),
                None if e.name == "project.json" => d.join("project.json"),
                _ => continue,
            };
            zip::unpack(&mut f, e, &mut std::fs::File::create(to).map_err(|e| e.to_string())?, &mut left)?;
        }
        // written again the way we write it, without anything we don't know
        let doc = load(files, &id)?;
        save(files, &id, &doc)
    })();
    if let Err(e) = done {
        delete(files, &id);
        return Err(e);
    }
    Ok(id)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn keeps_designs() {
        let f = std::env::temp_dir().join(format!("salt-store-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&f);
        begin(&f, 0);
        let mut lib = Lib::default();
        let all = lib.list(&f);
        assert_eq!((all.len(), all[0].id.as_str()), (FIRST.len(), FIRST[0].0));
        assert!(all.iter().any(|i| i.id == "swim" && i.solid) && all.iter().any(|i| i.kind == "icon"));
        assert!(new_id() != new_id() && good(&new_id()) && !good("../a") && !good(""));
        let c = copy(&f, "swim").unwrap();
        assert_eq!(load(&f, &c).unwrap().name, load(&f, "swim").unwrap().name + " 2");
        assert!(dir(&f, &c).join("assets/shark.glb").is_file());
        // sent away and brought back
        let z = pack(&f, &c, &f.join("out")).unwrap();
        assert!(z.to_str().unwrap().ends_with(".salt.zip"));
        let b = unpack(&f, &z).unwrap();
        assert_eq!(load(&f, &b).unwrap(), load(&f, &c).unwrap());
        assert!(dir(&f, &b).join("assets/shark.glb").is_file());
        assert_eq!(lib.list(&f).len(), FIRST.len() + 2);
        delete(&f, &c);
        delete(&f, "..");
        assert_eq!(lib.list(&f).len(), FIRST.len() + 1);
        // nothing gets out of its folder
        std::fs::write(f.join("x"), "{}").unwrap();
        let bad = f.join("bad.zip");
        zip::write(&bad, &[("project.json".into(), dir(&f, "sea").join("project.json")), ("assets/../../evil".into(), f.join("x"))]).unwrap();
        let id = unpack(&f, &bad).unwrap();
        assert!(!f.join("library").join("evil").exists() && !dir(&f, &id).join("evil").exists());
        let n = fresh(&f, "bar", "Bar", (1080.0, 2340.0)).unwrap();
        let d = load(&f, &n).unwrap();
        assert_eq!((d.w, d.h, d.kind.as_str()), (1010.0, 270.0, "widget"));
        assert_eq!(size("paper", (2340.0, 1080.0)), (1080.0, 2340.0, "paper"));
        assert_eq!(plain(" a/b: ที่ "), "ab ที่");
        assert_eq!((nearest(1010.0, 550.0, "widget"), nearest(500.0, 550.0, "widget"), nearest(700.0, 700.0, "widget"), nearest(250.0, 275.0, "icon")), ("wide", "small", "small", "icon"));
        let _ = std::fs::remove_dir_all(&f);
    }
}
