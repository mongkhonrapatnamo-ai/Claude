//! One door for everything the phone's side wants to know or have done. It takes a slip of JSON and gives one back; most of it may take a while and belongs on a thread of its own.

use crate::{bring, fonts, gpu::Gpu, live, paper::Paper, raster::Pic, state, store, widget, words};
use serde_json::{Value, json};
use std::{
    collections::HashMap,
    path::{Path, PathBuf},
    sync::{
        Arc, Mutex, RwLock,
        atomic::{AtomicU32, Ordering},
    },
};

/// Where everything is kept and how large the screen is.
#[derive(Clone, Debug, Default)]
pub struct Home {
    pub files: PathBuf,
    /// for things that may be thrown away
    pub cache: PathBuf,
    /// in dots, upright
    pub screen: (f32, f32),
}
static HOME: RwLock<Option<Home>> = RwLock::new(None);
pub fn home() -> Home {
    HOME.read().unwrap_or_else(|e| e.into_inner()).clone().unwrap_or(Home { screen: (1080.0, 2340.0), ..Default::default() })
}
pub fn set_home(h: Home) {
    *HOME.write().unwrap_or_else(|e| e.into_inner()) = Some(h);
}

/// Pictures that wait to be fetched.
static PICS: Mutex<Option<HashMap<u32, Vec<Pic>>>> = Mutex::new(None);
pub fn with_pics<R>(f: impl FnOnce(&mut HashMap<u32, Vec<Pic>>) -> R) -> R {
    f(PICS.lock().unwrap_or_else(|e| e.into_inner()).get_or_insert_with(HashMap::new))
}

type Card<'a> = &'a dyn Fn() -> Result<Arc<Gpu>, String>;

/// How old the small picture of a scene may be: its light follows the day.
const OLD: u64 = 10 * 60_000;

/// The small picture of a design, made again when the design is newer.
pub fn thumb(gpu: &Gpu, files: &Path, id: &str) -> Result<PathBuf, String> {
    let dir = store::dir(files, id);
    let (t, p) = (dir.join("thumb.png"), dir.join("project.json"));
    let made = store::changed(&t);
    let fresh = made >= store::changed(&p) && t.is_file();
    if fresh && !dir.join("lives").exists() {
        return Ok(t);
    }
    let d = store::load(files, id)?;
    let scene = d.scene().is_some();
    if fresh && scene && store::now().saturating_sub(made) < OLD {
        return Ok(t);
    }
    // a note for the next time, so that not every design has to be read for this
    let _ = if scene { std::fs::write(dir.join("lives"), "") } else { std::fs::remove_file(dir.join("lives")) };
    let k = (360.0 / d.w).min(780.0 / d.h);
    let f = live::Facts { thai: state::thai(), ..if scene { live::facts() } else { live::Facts::still() } };
    // clips often begin in the dark
    let ms = if d.layers.iter().any(|l| l.kind == "clip") { d.layers.iter().map(|l| l.len as i64).max().unwrap_or(0).min(8000) / 4 } else { d.dur as i64 / 5 };
    let pic = crate::page::picture(gpu, &dir, &d, ((d.w * k) as u32).max(1), ((d.h * k) as u32).max(1), ms, &f)?;
    let tmp = dir.join("thumb.tmp");
    std::fs::write(&tmp, pic.png()?).and_then(|_| std::fs::rename(&tmp, &t)).map_err(|e| e.to_string())?;
    Ok(t)
}

/// Brings a file into the library as a design of its own and draws its small picture. What can't be drawn is not kept.
pub fn take(card: Card, h: &Home, path: &Path, name: &str) -> Result<bring::Got, String> {
    let g = bring::design(&h.files, path, &bring::title(name), h.screen)?;
    if let bring::Got::Design(id) = &g
        && let Err(e) = card().and_then(|g| thumb(&g, &h.files, id))
    {
        log::warn!("small picture: {e}");
    }
    state::touch();
    Ok(g)
}

pub fn ask(card: Card, q: &Value) -> Result<Value, String> {
    let t = |k: &str| q[k].as_str().unwrap_or_default();
    let h = home();
    let f = &h.files;
    match t("ask") {
        // before anything else: where the files are, and what the first version left behind
        "begin" => {
            let h =
                Home { files: t("files").into(), cache: t("cache").into(), screen: (q["w"].as_f64().unwrap_or(1080.0) as f32, q["h"].as_f64().unwrap_or(2340.0) as f32) };
            fonts::folder(h.files.join("fonts"));
            let fresh = !h.files.join("state.json").is_file();
            state::open(&h.files, q["old"].as_str());
            if fresh && q["old"].as_str().is_none_or(|o| o.len() < 3) && t("lang") == "th" {
                state::change(|s| s.lang = "th".into());
            }
            let had: u32 = state::get().notes.get("designs").and_then(|v| v.parse().ok()).unwrap_or(0);
            store::begin(&h.files, had);
            state::change(|s| s.notes.insert("designs".into(), store::VERSION.to_string()));
            set_home(h);
            // clocks of other places need to know when summer time begins there: the phone does
            Ok(json!({"zones": crate::ready::PLACES.map(|p| p.0).to_vec()}))
        }
        "words" => Ok(Value::Object(q["keys"].as_array().into_iter().flatten().filter_map(|k| k.as_str()).map(|k| (k.to_string(), json!(words::plain(k)))).collect())),
        "facts" => {
            live::told(&q.to_string());
            Ok(json!({}))
        }
        // files that only the phone can read
        "needs_help" => Ok(json!(bring::needs_help(Path::new(t("path"))))),
        "bring" => Ok(match take(card, &h, Path::new(t("path")), t("name"))? {
            bring::Got::Design(id) => json!({"id": id}),
            bring::Got::Font(n) => json!({"font": n}),
            _ => json!({}),
        }),
        // the screen went off: the next one may be due
        "wake" => {
            let s = state::get();
            if s.turn == state::Turn::Wake {
                state::change(|s| s.wakes += 1);
            }
            Ok(json!(s.turn == state::Turn::Wake))
        }
        "colours" => {
            let id = Paper::wanted(f, q["locked"].as_bool().unwrap_or(false), live::facts().now.millis()).ok_or("nothing")?;
            let p = thumb(&*card()?, f, &id)?;
            // the light in a scene is another one after a while
            let again = if store::dir(f, &id).join("lives").exists() { OLD + 5000 } else { 0 };
            Ok(json!({"path": p.to_string_lossy(), "id": id, "again": again}))
        }
        // the small picture of a design
        "thumb" => Ok(json!({"path": thumb(&*card()?, f, t("id"))?.to_string_lossy()})),
        "widget" => {
            let o: widget::Order = serde_json::from_value(q.clone()).map_err(|e| e.to_string())?;
            let (mut v, pics) = widget::plan(&*card()?, f, &o, &live::facts())?;
            static N: AtomicU32 = AtomicU32::new(1);
            let key = N.fetch_add(1, Ordering::Relaxed);
            v["key"] = json!(key);
            with_pics(|p| p.insert(key, pics));
            Ok(v)
        }
        // changes when a widget has to be made anew
        "mark" => Ok(json!(widget::mark(f, q["id"].as_i64().unwrap_or(0) as i32, t("kind"), q["plays"] == true, &live::facts()).unwrap_or(0))),
        "done" => {
            with_pics(|p| p.remove(&(q["key"].as_u64().unwrap_or(0) as u32)));
            Ok(json!({}))
        }
        // a widget got its place on the home screen, or a new design
        "place" => {
            let id = q["id"].as_i64().ok_or("id")? as i32;
            state::change(|s| {
                s.widgets.insert(id, state::Widget { project: t("project").into(), app: t("app").into(), label: t("label").into(), kind: t("kind").into() })
            });
            Ok(json!({}))
        }
        "gone" => {
            state::change(|s| {
                for i in q["ids"].as_array().into_iter().flatten().filter_map(|i| i.as_i64()) {
                    s.widgets.remove(&(i as i32));
                }
            });
            Ok(json!({}))
        }
        // which widgets show this design ("" = every one of them)
        "showing" => {
            let s = state::get();
            Ok(s.widgets.iter().filter(|(_, w)| t("project").is_empty() || w.project == t("project")).map(|(i, _)| *i).collect())
        }
        o => Err(format!("what is {o}?")),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn answers_the_phone() {
        let f = std::env::temp_dir().join(format!("salt-ask-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&f);
        std::fs::create_dir_all(&f).unwrap();
        let none = || Err("no graphics here".to_string());
        let a = |v: Value| ask(&none, &v);
        let old = r#"{"lang":"th","home":"deep","lock":"calm","last":"","widgets":[{"id":7,"project":"clock","app":"","label":""}]}"#;
        a(json!({"ask": "begin", "files": f, "cache": f, "w": 1080, "h": 2340, "old": old})).unwrap();
        assert_eq!((state::get().home.as_str(), state::get().thai(), store::has(&f, "sea")), ("deep", true, true));
        assert_eq!(a(json!({"ask": "showing", "project": "clock"})).unwrap(), json!([7]));
        a(json!({"ask": "place", "id": 9, "project": "coral", "app": "com.x", "label": "X"})).unwrap();
        a(json!({"ask": "gone", "ids": [7]})).unwrap();
        assert_eq!(state::get().widgets.keys().copied().collect::<Vec<_>>(), [9]);
        let p = f.join("x.png");
        image::RgbaImage::from_pixel(30, 60, image::Rgba([1, 2, 3, 255])).save(&p).unwrap();
        assert_eq!(a(json!({"ask": "needs_help", "path": p})).unwrap(), json!(false));
        let id = a(json!({"ask": "bring", "path": p, "name": "my_photo.png"})).unwrap()["id"].as_str().unwrap().to_string();
        assert_eq!(store::load(&f, &id).unwrap().name, "my photo");
        assert_eq!(a(json!({"ask": "wake"})).unwrap(), json!(false));
        state::change(|s| s.take(state::Turn::Wake, 0));
        assert_eq!((a(json!({"ask": "wake"})).unwrap(), state::get().wakes), (json!(true), 1));
        assert!(a(json!({"ask": "words", "keys": ["added"]})).unwrap()["added"].as_str().is_some_and(|s| s != "added" && !s.contains('\u{200b}')));
        assert!(a(json!({"ask": "dance"})).is_err());
        let _ = std::fs::remove_dir_all(&f);
    }
}
