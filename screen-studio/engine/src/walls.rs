//! Takes over the library of the older wallpaper app (Mewander Walls). It is only read there: nothing in it is changed or deleted.

use crate::{
    bring::{self, Got},
    state::{self, One, Turn},
    store,
};
use serde::Deserialize;
use std::{collections::HashMap, path::Path};

/// One picture or clip as the older app keeps it.
#[derive(Clone, Debug, Deserialize)]
#[serde(default)]
pub struct Shot {
    pub id: String,
    pub kind: String,
    /// the point of the picture that is in the middle of the screen, 0..1, and how much closer than needed
    pub x: f32,
    pub y: f32,
    pub zoom: f32,
    /// time of the day it is for, 0..3
    pub time: i64,
}
impl Default for Shot {
    fn default() -> Self {
        Shot { id: String::new(), kind: String::new(), x: 0.5, y: 0.5, zoom: 1.0, time: 1 }
    }
}
#[derive(Clone, Debug, Default, Deserialize)]
#[serde(default)]
pub struct Old {
    pub back: String,
    #[serde(rename = "lockBack")]
    pub lock_back: String,
    pub turn: String,
    pub weather: Option<serde_json::Value>,
    pub shots: Vec<Shot>,
}

impl Old {
    /// The weather over the harbour as ours is called; "" = as the season has it.
    fn sky(&self) -> &'static str {
        const ALL: [&str; 4] = ["clear", "snow", "rain", "blossom"];
        match &self.weather {
            Some(serde_json::Value::String(s)) => ALL.into_iter().find(|w| s.eq_ignore_ascii_case(w)).unwrap_or(""),
            Some(v) => v.as_u64().and_then(|n| ALL.get(n as usize).copied()).unwrap_or(""),
            None => "",
        }
    }
}

pub fn read(list: &str) -> Old {
    let mut o: Old = serde_json::from_str(list).unwrap_or_default();
    o.shots.retain(|s| store::good(&s.id));
    o.shots.truncate(state::MOST);
    o
}
fn list() -> Old {
    read(&state::get().notes.get("walls_list").cloned().unwrap_or_default())
}
/// Old name to new name of everything that was taken over so far.
fn known() -> HashMap<String, String> {
    state::get().notes.get("walls").and_then(|s| serde_json::from_str(s).ok()).unwrap_or_default()
}

/// A file from there becomes a design of ours, with the same part of it on the screen.
pub fn take(files: &Path, old: &str, path: &Path, screen: (f32, f32)) -> Result<String, String> {
    let l = list();
    let s = l.shots.iter().find(|s| s.id == old).ok_or("not in the list")?;
    let n = l.shots.iter().position(|s| s.id == old).unwrap_or(0) + 1;
    let Got::Design(id) = bring::design(files, path, &format!("Walls {n}"), screen)? else { return Err("not a picture".into()) };
    let mut d = store::load(files, &id)?;
    if let Some(l) = d.layers.first_mut()
        && s.zoom.is_finite()
    {
        l.crop = Some([s.x.clamp(0.0, 1.0), s.y.clamp(0.0, 1.0), s.zoom.clamp(1.0, 6.0)]);
    }
    store::save(files, &id, &d)?;
    let mut all = known();
    all.insert(old.into(), id.clone());
    let all = serde_json::to_string(&all).unwrap_or_default();
    state::change(|s| s.notes.insert("walls".into(), all));
    Ok(id)
}

/// Everything is here: the same pictures as before are chosen, and they take turns as before. Says how many there are.
pub fn finish(files: &Path, now: i64) -> usize {
    let (l, k) = (list(), known());
    let new = |old: &str| -> Option<String> {
        match old {
            "winter" | "town" => store::has(files, old).then(|| old.to_string()),
            o => k.get(o).filter(|n| store::has(files, n)).cloned(),
        }
    };
    let here = l.shots.iter().filter(|s| new(&s.id).is_some()).count();
    // the weather that was chosen there, unless one was chosen here
    if !l.sky().is_empty()
        && let Ok(mut d) = store::load(files, "town")
        && let Some(n) = d.layers.iter().position(|l| l.kind == "scene" && l.d.is_empty())
    {
        d.layers[n].d = l.sky().into();
        if let Err(e) = store::save(files, "town", &d) {
            log::warn!("weather: {e}");
        }
    }
    state::change(|s| {
        for o in &l.shots {
            if let Some(id) = new(&o.id)
                && !s.set.iter().any(|x| x.id == id)
                && s.set.len() < state::MOST
            {
                s.set.push(One { id, time: o.time.clamp(0, 3) as u8 });
            }
        }
        if let Some(h) = new(&l.back) {
            s.choose(&h, state::Place::Both, now);
        }
        if let Some(h) = new(&l.lock_back) {
            s.choose(&h, state::Place::Lock, now);
        }
        let turn = match l.turn.as_str() {
            "Wake" => Turn::Wake,
            "Hour" => Turn::Hour,
            "Day" => Turn::Day,
            "Times" => Turn::Times,
            _ => Turn::Never,
        };
        if turn != Turn::Never && s.set.len() > 1 {
            // the times of the day stay as they were
            let times: Vec<u8> = s.set.iter().map(|o| o.time).collect();
            s.take(turn, now);
            for (o, t) in s.set.iter_mut().zip(times) {
                o.time = t;
            }
        }
        s.notes.insert("walls_done".into(), here.to_string());
        s.notes.entry("walls".into()).or_insert_with(|| "{}".into());
    });
    here
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reads_the_older_list() {
        let o = read(
            r#"{"back":"a1","lockBack":"","turn":"Times","since":638,"wakes":3,"weather":"Snow","shots":[{"id":"a1","kind":"Still","x":0.4,"y":0.6,"zoom":1.5,"time":2,"length":0},{"id":"../x"},{"id":"b2","kind":"Clip"}]}"#,
        );
        assert_eq!((o.back.as_str(), o.turn.as_str(), o.shots.len()), ("a1", "Times", 2));
        assert_eq!((o.shots[0].x, o.shots[0].zoom, o.shots[1].zoom), (0.4, 1.5, 1.0));
        assert!(read("nonsense").shots.is_empty());
        assert_eq!((o.sky(), read(r#"{"weather":3}"#).sky(), read(r#"{"weather":null}"#).sky(), read("{}").sky()), ("snow", "blossom", "", ""));
    }
}
