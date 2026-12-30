//! The wallpaper and the widgets without a phone: scenes, clips, going from one design to another. Pictures go to $SALT_OUT.
use salt::{
    ask, clip,
    doc::*,
    gpu::{FORMAT, Gpu},
    live::{Facts, Now},
    page::{self, Eye, Stage, Target},
    paper::{Next, Paper, See},
    raster::Pic,
    ready::{self, Look, Own},
    state::{self, Place as Where, Turn},
    store, widget,
};
use serde_json::{Value, json};
use std::{
    path::{Path, PathBuf},
    sync::{Arc, Mutex, MutexGuard},
};

/// What is chosen exists once in a process.
static ONE: Mutex<()> = Mutex::new(());
fn one() -> MutexGuard<'static, ()> {
    ONE.lock().unwrap_or_else(|e| e.into_inner())
}
fn save(p: &Pic, name: &str) {
    if let Ok(d) = std::env::var("SALT_OUT") {
        image::RgbaImage::from_raw(p.w, p.h, p.px.clone()).unwrap().save(PathBuf::from(d).join(name)).unwrap();
    }
}
fn gpu() -> Arc<Gpu> {
    Gpu::open(Gpu::instance(false), None).expect("graphics").shared()
}
fn home(name: &str) -> PathBuf {
    let f = std::env::temp_dir().join(format!("salt-wall-{name}"));
    let _ = std::fs::remove_dir_all(&f);
    std::fs::create_dir_all(f.join("cache")).unwrap();
    ask::ask(&|| Err("not yet".into()), &json!({"ask": "begin", "files": f, "cache": f.join("cache"), "w": 1080, "h": 2340})).unwrap();
    f
}
fn at(p: &Pic, x: f32, y: f32) -> [i32; 3] {
    let i = ((y * p.h as f32) as usize * p.w as usize + (x * p.w as f32) as usize) * 4;
    [0, 1, 2].map(|n| p.px[i + n] as i32)
}
fn near(a: [i32; 3], b: [i32; 3], d: i32) -> bool {
    a.iter().zip(b).all(|(a, b)| (a - b).abs() <= d)
}
fn moment(h: i32, mi: i32, s: i32) -> Now {
    Now { y: 2026, mo: 12, d: 30, wd: 3, h, mi, s, ms: 0 }
}

#[test]
fn draws_the_scenes() {
    let (g, f) = (gpu(), home("scenes").join("library/town"));
    let mut pics = vec![];
    for (name, h, mi, weather) in [("town", 12, 0, "clear"), ("town", 17, 50, ""), ("town", 21, 0, "rain"), ("town", 6, 40, "blossom"), ("winter", 22, 0, "")] {
        let mut d = Doc::new(name, "paper", 1080.0, 2340.0);
        let mut l = Layer::new(1, "scene", name, 540.0, 1170.0, 1080.0, 2340.0);
        (l.shape, l.d) = (name.into(), weather.into());
        d.layers.push(l);
        let facts = Facts { now: moment(h, mi, 12), ..Default::default() };
        let p = page::picture(&g, &f, &d, 1080, 2340, 0, &facts).unwrap();
        // blocks of four dots with sharp edges
        for x in (0..1080).step_by(4) {
            let r: Vec<_> = (0..4).map(|i| at(&p, (x as f32 + i as f32 + 0.5) / 1080.0, 0.7)).collect();
            assert!(r.iter().all(|c| *c == r[0]), "{name} {x} {r:?}");
        }
        save(&p.clone().shrink(405, 878), &format!("scene-{name}-{h}.png"));
        pics.push(p);
    }
    let light = |p: &Pic| p.px.chunks(4).step_by(37).map(|c| c[0] as u64 + c[1] as u64 + c[2] as u64).sum::<u64>();
    assert!(light(&pics[0]) > light(&pics[1]) && light(&pics[1]) > light(&pics[2]), "it gets dark in the evening");
    // in a wide box the shore is seen, not squashed
    let mut d = Doc::new("wide", "widget", 1010.0, 550.0);
    let mut l = Layer::new(1, "scene", "", 505.0, 275.0, 1010.0, 550.0);
    (l.shape, l.round) = ("town".into(), 60.0);
    d.layers.push(l);
    d.bg = vec![Ink::CLEAR];
    let p = page::picture(&g, &f, &d, 1010, 550, 0, &Facts { now: moment(18, 30, 0), ..Default::default() }).unwrap();
    assert_eq!((p.px[3], p.px[(275 * 1010 + 505) * 4 + 3]), (0, 255));
    save(&p, "scene-wide.png");
}

/// A bar walks over it from left to right; above it is blue, below red.
#[test]
fn draws_a_clip() {
    let g = gpu();
    let f = home("clip").join("library/clip");
    std::fs::create_dir_all(f.join("assets")).unwrap();
    for turn in [0, 90, 180, 270] {
        let file = format!("c{turn}.mp4");
        std::fs::write(f.join("assets").join(&file), format!(r#"SALTCLIP{{"w":640,"h":360,"ms":2000,"fps":25,"turn":{turn}}}"#)).unwrap();
        let i = clip::probe(&f.join("assets").join(&file)).unwrap();
        assert_eq!((i.w, i.h), if turn % 180 == 90 { (360, 640) } else { (640, 360) });
        let mut d = Doc::new("clip", "paper", i.w as f32, i.h as f32);
        d.bg = vec![Ink::WHITE];
        let mut l = Layer::new(1, "clip", "", i.w as f32 / 2.0, i.h as f32 / 2.0, i.w as f32, i.h as f32);
        (l.src, l.len) = (file, 2000);
        d.layers.push(l);
        let p = page::picture(&g, &f, &d, i.w, i.h, 1000, &Facts::default()).unwrap();
        save(&p, &format!("clip-{turn}.png"));
        // BT.709, not full: Y 60 with Cb 170, Cr 100 is blue, with Cb 100, Cr 180 red; Y 235 on the bar
        let (blue, red) = ([1, 57, 140], [146, 32, 0]);
        // where the upper left and the lower right of the stored picture are now
        let (a, b, bar) = match turn {
            0 => ((0.2, 0.2), (0.8, 0.8), (0.5, 0.2)),
            90 => ((0.8, 0.2), (0.2, 0.8), (0.8, 0.5)),
            180 => ((0.8, 0.8), (0.2, 0.2), (0.5, 0.8)),
            _ => ((0.2, 0.8), (0.8, 0.2), (0.2, 0.5)),
        };
        assert!(near(at(&p, a.0, a.1), blue, 6), "{turn}: {:?} should be blue", at(&p, a.0, a.1));
        assert!(near(at(&p, b.0, b.1), red, 6), "{turn}: {:?} should be red", at(&p, b.0, b.1));
        assert!(at(&p, bar.0, bar.1)[1] > 180, "{turn}: {:?} should be the bar", at(&p, bar.0, bar.1));
    }
    // only a part of it, larger: the upper right quarter
    let mut d = Doc::new("clip", "paper", 640.0, 360.0);
    let mut l = Layer::new(1, "clip", "", 320.0, 180.0, 640.0, 360.0);
    (l.src, l.len, l.crop) = ("c0.mp4".into(), 2000, Some([0.75, 0.25, 2.0]));
    d.layers.push(l);
    let p = page::picture(&g, &f, &d, 640, 360, 1000, &Facts::default()).unwrap();
    save(&p, "clip-part.png");
    assert!(at(&p, 0.02, 0.5)[0] > 180 && [0.1, 0.9].iter().all(|y| near(at(&p, 0.6, *y), [1, 57, 140], 6)), "{:?} {:?}", at(&p, 0.02, 0.5), at(&p, 0.6, 0.9));
}

struct Screen {
    g: Arc<Gpu>,
    paper: Paper,
    up: i64,
    facts: Facts,
}
impl Screen {
    fn look(&mut self, locked: bool) -> (Pic, Next) {
        let t = self.g.canvas(270, 585);
        let n = self.paper.frame(&self.g, &Target { clear: Ink::WHITE, ..Target::canvas(&t) }, See { locked, up: self.up, saver: false }, &self.facts);
        (self.g.read(&t).unwrap(), n)
    }
    /// Goes on until nothing has to be waited for.
    fn until(&mut self, locked: bool, id: &str) -> (Pic, i32) {
        for n in 0..400 {
            self.up += 33;
            let (p, _) = self.look(locked);
            if self.paper.shown() == Some(id) {
                return (p, n);
            }
            std::thread::sleep(std::time::Duration::from_millis(5));
        }
        panic!("{id} does not come, {:?} is there", self.paper.shown());
    }
}
fn plain(f: &Path, name: &str, c: Ink) -> String {
    let mut d = Doc::new(name, "paper", 1080.0, 2340.0);
    d.bg = vec![c];
    store::create(f, &d).unwrap()
}

#[test]
fn goes_from_one_to_the_other() {
    let (_one, f) = (one(), home("paper"));
    let g = gpu();
    let (red, blue, green) = (plain(&f, "red", Ink::rgb(0xff0000)), plain(&f, "blue", Ink::rgb(0x0000ff)), plain(&f, "green", Ink::rgb(0x00ff00)));
    let facts = Facts { now: moment(9, 0, 0), ..Default::default() };
    let now = facts.now.millis();
    state::change(|s| {
        s.choose(&red, Where::Both, now);
        s.choose(&blue, Where::Lock, now);
    });
    let mut s = Screen { g, paper: Paper::new(&f), up: 10_000, facts };
    s.until(false, &red);
    let (p, n) = s.look(false);
    assert!(near(at(&p, 0.5, 0.5), [255, 0, 0], 1) && n == Next::Sleep, "{:?} {n:?}", at(&p, 0.5, 0.5));
    // locked: it goes over softly
    let (p, _) = s.until(true, &blue);
    let mut seen = vec![at(&p, 0.5, 0.5)];
    for _ in 0..14 {
        s.up += 33;
        seen.push(at(&s.look(true).0, 0.5, 0.5));
    }
    assert!(seen[0][0] > 200 && seen.last() == Some(&[0, 0, 255]), "{seen:?}");
    assert!(seen.iter().filter(|c| c[0] > 20 && c[2] > 20).count() >= 5 && seen.windows(2).all(|w| w[1][0] <= w[0][0]), "{seen:?}");
    // out of sight the home screen gets ready, so that it is there at once
    assert!((0..200).any(|_| {
        std::thread::sleep(std::time::Duration::from_millis(3));
        s.paper.ahead(&s.g.clone(), (270, 585), false, &s.facts.clone())
    }));
    s.up += 60_000;
    assert_eq!(at(&s.look(false).0, 0.5, 0.5), [255, 0, 0]);
    // by the time of day; the next picture is wanted when the next one comes
    state::change(|st| {
        st.set.clear();
        for (i, t) in [(&red, 0u8), (&green, 1), (&blue, 2), (&blue, 3)] {
            st.put(i);
            if let Some(o) = st.set.iter_mut().find(|o| o.id == *i) {
                o.time = t;
            }
        }
        st.take(Turn::Times, now);
        for o in &mut st.set {
            o.time = if o.id == red {
                0
            } else if o.id == green {
                1
            } else {
                2
            };
        }
        st.lock = String::new();
    });
    let st = state::get();
    let days: Vec<String> = [7, 12, 19].map(|h| st.behind(false, moment(h, 0, 0).millis()).to_string()).to_vec();
    assert_eq!(days, [red.clone(), green.clone(), blue.clone()]);
    s.facts.now = moment(12, 0, 0);
    s.up += 100;
    s.until(false, &green);
    s.up += 2000;
    let (p, n) = s.look(false);
    assert_eq!(at(&p, 0.5, 0.5), [0, 255, 0]);
    assert!(matches!(n, Next::In(ms) if ms > 600_000 && ms < 8 * 3_600_000), "{n:?}");
}

#[test]
fn a_scene_as_wallpaper() {
    let (_one, f) = (one(), home("sleepy"));
    let g = gpu();
    state::change(|s| s.choose("town", Where::Both, 0));
    let mut s = Screen { g: g.clone(), paper: Paper::new(&f), up: 10_000, facts: Facts { now: moment(18, 10, 0), ..Default::default() } };
    s.until(false, "town");
    for _ in 0..20 {
        s.up += 33;
        s.look(false);
    }
    s.facts.now.ms = 450;
    let (a, n) = s.look(false);
    assert_eq!(n, Next::In(54));
    s.facts.now.s = 1;
    let (b, _) = s.look(false);
    assert!(a.px != b.px, "the water should move");
    // the small picture and the colours are new after a while
    let r = ask::ask(&|| Ok(g.clone()), &json!({"ask": "colours", "locked": false})).unwrap();
    assert_eq!(r["id"], "town");
    assert!(r["again"].as_u64().unwrap() > 60_000 && Path::new(r["path"].as_str().unwrap()).is_file(), "{r}");
}

#[test]
fn plans_the_widgets() {
    let (_one, f) = (one(), home("widgets"));
    let g = gpu();
    let facts = Facts { now: moment(10, 9, 0), battery: Some(76), ..Default::default() };
    let order = |id: i32, kind: &str, plays: bool| widget::Order {
        id,
        kind: kind.into(),
        sizes: vec![(320.0, 170.0), (240.0, 130.0)],
        density: 2.0,
        most: 3_000_000.0,
        plays,
        fine: 1.0,
    };
    // the white clock goes on by itself; on older phones the phone writes the time with its own letters
    let (v, pics) = widget::plan(&g, &f, &order(1, "wide", true), &facts).unwrap();
    assert!(v["views"][0]["play"].is_array() && !pics.is_empty() && v["taps"][0]["tap"] == "alarms", "{v}");
    // the program knows the dates of one week only, so it is made anew once a day, and not with every minute
    assert_eq!(v["lives"], true);
    let mark = |now| widget::mark(&f, 1, "wide", true, &Facts { now, ..facts.clone() }).unwrap();
    assert!(mark(moment(10, 9, 0)) == mark(moment(23, 59, 0)) && mark(moment(10, 9, 0)) != mark(Now::from(moment(10, 9, 0).millis() + 86_400_000)));
    let (v, pics) = widget::plan(&g, &f, &order(1, "wide", false), &facts).unwrap();
    let parts = v["views"][0]["parts"].as_array().unwrap();
    assert!(parts.iter().any(|p| p["time"] == "HH':'mm" || p["time"] == "H':'mm"), "{parts:?}");
    assert!(parts[0]["pic"] == 0 && !pics.is_empty() && v["lives"] == false, "{v}");
    for (i, p) in pics.iter().enumerate() {
        save(p, &format!("plan-clock-{i}.png"));
    }
    state::change(|s| s.notes.insert("simple".into(), "1".into()));
    assert!(widget::plan(&g, &f, &order(1, "wide", true), &facts).unwrap().0["views"][0]["parts"].is_array(), "the simple way is a choice");
    state::change(|s| s.notes.remove("simple"));
    // the little sea moves by itself on new phones and as a few pictures on older ones
    state::change(|s| s.widgets.insert(2, state::Widget { project: "sway".into(), kind: "small".into(), ..Default::default() }));
    let (v, pics) = widget::plan(&g, &f, &order(2, "small", true), &facts).unwrap();
    assert!(v["views"][0]["play"].as_array().is_some_and(|o| o.len() > 5) && pics.len() > 1);
    let (v, pics) = widget::plan(&g, &f, &order(2, "small", false), &facts).unwrap();
    assert_eq!((v["views"][0]["film"].as_array().unwrap().len(), pics.len()), (16, 32));
    let all: usize = pics.iter().map(|p| p.px.len() / 4).sum();
    assert!(all < 3_100_000, "{all}");
    // a scene in a widget stands still and is made anew with the time
    let d = Doc::parse(r##"{"v":2,"name":"Harbour","kind":"widget","w":1010,"h":550,"bg":["#24365A"],"layers":[{"id":1,"name":"","type":"scene","x":505,"y":275,"w":1010,"h":550,"shape":"town"}]}"##).unwrap();
    let id = store::create(&f, &d).unwrap();
    state::change(|s| s.widgets.insert(3, state::Widget { project: id, kind: "wide".into(), ..Default::default() }));
    let (v, pics) = widget::plan(&g, &f, &order(3, "wide", true), &facts).unwrap();
    assert!(v["lives"] == true && v["views"][0]["parts"].as_array().unwrap().len() == 1 && pics.len() == 2, "{v}");
    save(&pics[0], "plan-scene.png");
    // several places to tap; a calendar that may not be read yet leads to where it is allowed
    let d = ready::find("today").unwrap().make("wide", &Look::default(), &Own::default());
    let id = store::create(&f, &d).unwrap();
    state::change(|s| s.widgets.insert(4, state::Widget { project: id, kind: "wide".into(), ..Default::default() }));
    let told = |v: &Value| v["taps"].as_array().unwrap().iter().map(|t| t["tap"].as_str().unwrap_or_default().to_string()).collect::<Vec<_>>();
    let (v, _) = widget::plan(&g, &f, &order(4, "wide", true), &facts).unwrap();
    assert_eq!(told(&v), ["alarms", "battery", "allow.calendar"]);
    let may = Facts { events: Some(vec![]), ..facts.clone() };
    for plays in [true, false] {
        let (v, _) = widget::plan(&g, &f, &order(4, "wide", plays), &may).unwrap();
        assert_eq!(told(&v), ["alarms", "battery", "calendar"]);
        assert!(v["views"][0]["taps"].as_array().unwrap().iter().filter(|t| t[0] == 1).count() == 1 && v["lives"] == true, "{v}");
    }
    // it is made anew when the battery is another one, not every minute
    let mark = |f2: &Facts| widget::mark(&f, 4, "wide", true, f2).unwrap();
    assert_eq!(mark(&may), mark(&Facts { now: moment(22, 41, 7), ..may.clone() }));
    assert_ne!(mark(&may), mark(&Facts { battery: Some(75), ..may.clone() }));
    // music: three keys, and the rest opens the player
    let d = ready::find("music").unwrap().make("wide", &Look::default(), &Own::default());
    let id = store::create(&f, &d).unwrap();
    state::change(|s| s.widgets.insert(5, state::Widget { project: id, kind: "wide".into(), ..Default::default() }));
    let (v, _) = widget::plan(&g, &f, &order(5, "wide", true), &facts).unwrap();
    let t = told(&v);
    assert!(t[0] == "music.open" && ["music.prev", "music.play", "music.next"].iter().all(|k| t.contains(&k.to_string())), "{t:?}");
    let _ = (Eye::cover(&d, 10.0, 10.0), Stage::new(&f), FORMAT);
}
