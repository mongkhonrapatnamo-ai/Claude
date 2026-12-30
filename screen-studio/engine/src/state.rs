//! What is chosen: language, wallpapers and their turns, widgets. One file (state.json) and one truth for the app, the wallpaper and the widgets.

use crate::store;
use serde::{Deserialize, Serialize};
use serde_json::Value;
use std::{
    collections::BTreeMap,
    path::{Path, PathBuf},
    sync::{
        Mutex,
        atomic::{AtomicBool, AtomicU64, Ordering},
    },
};

const HOUR: i64 = 3_600_000;
const DAY: i64 = 24 * HOUR;
/// How many wallpapers may take turns.
pub const MOST: usize = 200;

/// When the wallpapers take turns.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Turn {
    #[default]
    Never,
    Wake,
    Hour,
    Day,
    Times,
}
impl Turn {
    pub const ALL: [Turn; 5] = [Turn::Never, Turn::Wake, Turn::Hour, Turn::Day, Turn::Times];
    pub fn key(self) -> &'static str {
        ["never", "wake", "hour", "day", "times"][self as usize]
    }
}

/// One of the wallpapers that take turns, and the time of the day it is for: 0 morning, 1 day, 2 evening, 3 night.
#[derive(Clone, Debug, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(default)]
pub struct One {
    pub id: String,
    pub time: u8,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Place {
    Both,
    Home,
    Lock,
}

/// What one widget on the home screen shows and opens.
#[derive(Clone, Debug, PartialEq, Default, Serialize, Deserialize)]
#[serde(default)]
pub struct Widget {
    pub project: String,
    /// an app's package name
    #[serde(skip_serializing_if = "String::is_empty")]
    pub app: String,
    #[serde(skip_serializing_if = "String::is_empty")]
    pub label: String,
    #[serde(skip_serializing_if = "String::is_empty")]
    pub kind: String,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct State {
    pub lang: String,
    pub home: String,
    /// "" = the same as the home screen
    pub lock: String,
    /// the design that was open last
    pub last: String,
    pub turn: Turn,
    pub set: Vec<One>,
    /// when the user chose what is to be seen (their own clock, ms), and how often the screen went off since: the turns are counted from there
    pub since: i64,
    pub wakes: i64,
    /// of the drawn scenes; "" = by season
    pub weather: String,
    pub widgets: BTreeMap<i32, Widget>,
    /// how the icons of all apps are drawn
    #[serde(skip_serializing_if = "String::is_empty")]
    pub icons: String,
    /// the user's own answers to small questions: which hints were seen, what was connected
    pub notes: BTreeMap<String, String>,
}
impl Default for State {
    fn default() -> Self {
        State {
            lang: "en".into(),
            home: "sea".into(),
            lock: "calm".into(),
            last: String::new(),
            turn: Turn::Never,
            set: vec![],
            since: 0,
            wakes: 0,
            weather: String::new(),
            widgets: BTreeMap::new(),
            icons: String::new(),
            notes: BTreeMap::new(),
        }
    }
}

/// The four times of the day.
pub fn time_of(now: i64) -> u8 {
    match now.rem_euclid(DAY) / HOUR {
        5..=9 => 0,
        10..=15 => 1,
        16..=18 => 2,
        _ => 3,
    }
}
/// A new day begins when one gets up, not in the middle of the night.
fn day(now: i64) -> i64 {
    (now - 5 * HOUR).div_euclid(DAY)
}
/// The times that so many pictures are for until the user says otherwise.
pub fn usual(n: usize) -> Vec<u8> {
    match n {
        1 => vec![1],
        2 => vec![1, 3],
        3 => vec![0, 1, 3],
        n => (0..n).map(|i| (i % 4) as u8).collect(),
    }
}

/// The place of the one to be seen among all of them. The turns begin with `chosen`.
pub fn pick(turn: Turn, times: &[u8], chosen: usize, since: i64, wakes: i64, now: i64) -> Option<usize> {
    let n = times.len();
    if n == 0 {
        return None;
    }
    let chosen = chosen.min(n - 1);
    let on = |by: i64| (chosen as i64 + by).rem_euclid(n as i64) as usize;
    Some(match turn {
        Turn::Never => chosen,
        Turn::Wake => on(wakes),
        Turn::Hour => on(now.div_euclid(HOUR) - since.div_euclid(HOUR)),
        Turn::Day => on(day(now) - day(since)),
        // where none is for this time, the one of the time before stays; several for the same time have a day each
        Turn::Times => (0..4)
            .find_map(|back| {
                let t = (time_of(now) + 4 - back) % 4;
                let fit: Vec<usize> = (0..n).filter(|i| times[*i] == t).collect();
                (!fit.is_empty()).then(|| fit[day(now).rem_euclid(fit.len() as i64) as usize])
            })
            .unwrap_or(chosen),
    })
}

impl State {
    pub fn thai(&self) -> bool {
        self.lang == "th"
    }
    fn at(&self, id: &str) -> Option<usize> {
        self.set.iter().position(|o| o.id == id)
    }

    /// Which wallpaper is to be seen. The lock screen takes part in the turns unless it has one of its own.
    pub fn behind(&self, locked: bool, now: i64) -> &str {
        if locked && !self.lock.is_empty() {
            return &self.lock;
        }
        let Some(at) = self.at(&self.home).filter(|_| self.turn != Turn::Never) else { return &self.home };
        let times: Vec<u8> = self.set.iter().map(|o| o.time).collect();
        pick(self.turn, &times, at, self.since, self.wakes, now).map_or(&self.home, |i| &self.set[i].id)
    }
    /// How long until another one could be wanted by the clock (ms).
    pub fn next(&self, now: i64) -> i64 {
        match self.turn {
            Turn::Never | Turn::Wake => DAY,
            _ => HOUR - now.rem_euclid(HOUR),
        }
    }

    /// The user wants to see this one now. The screen they do not speak of stays as it is. While wallpapers take turns it becomes one of them.
    pub fn choose(&mut self, id: &str, place: Place, now: i64) {
        if place == Place::Lock {
            self.lock = if id == self.home && self.turn == Turn::Never { String::new() } else { id.into() };
            return;
        }
        if place == Place::Both {
            self.lock.clear();
        } else if self.lock.is_empty() && id != self.home {
            // the lock screen goes on showing what it shows now
            self.lock = self.behind(true, now).to_string();
        }
        if self.lock == id && self.turn == Turn::Never {
            self.lock.clear();
        }
        (self.home, self.since, self.wakes) = (id.into(), now, 0);
        if self.turn == Turn::Never {
            return;
        }
        self.put(id);
        if self.turn != Turn::Times || self.behind(false, now) == id {
            return;
        }
        // the hours choose: it becomes one of this time of the day and gets the place whose day it is
        let Some(at) = self.at(id) else { return };
        let mut one = self.set.remove(at);
        one.time = time_of(now);
        for i in (0..=self.set.len()).rev() {
            self.set.insert(i, one.clone());
            if i == 0 || self.behind(false, now) == id {
                return;
            }
            self.set.remove(i);
        }
    }

    /// Lets it take part in the turns.
    pub fn put(&mut self, id: &str) {
        if self.at(id).is_none() && self.set.len() < MOST {
            let time = *usual(self.set.len() + 1).last().unwrap();
            self.set.push(One { id: id.into(), time });
        }
    }
    /// Takes it out of the turns. What stood next to it takes its place.
    pub fn out(&mut self, id: &str, now: i64) {
        let Some(at) = self.at(id) else { return };
        self.set.remove(at);
        if self.set.is_empty() {
            self.turn = Turn::Never;
        } else if self.home == id && self.turn != Turn::Never {
            let next = self.set[at.min(self.set.len() - 1)].id.clone();
            (self.home, self.since, self.wakes) = (next, now, 0);
        }
    }
    /// It is no longer in the library. `next` = what can stand in for it.
    pub fn gone(&mut self, id: &str, next: Option<&str>, now: i64) {
        self.out(id, now);
        if self.lock == id {
            self.lock.clear();
        }
        if self.last == id {
            self.last.clear();
        }
        if self.home == id {
            (self.home, self.since, self.wakes) = (next.unwrap_or_default().into(), now, 0);
        }
        if self.lock == self.home {
            self.lock.clear();
        }
    }
    /// Changes when they take turns, or that they no longer do.
    pub fn take(&mut self, turn: Turn, now: i64) {
        // what is seen now stays until the first turn
        let seen = self.behind(false, now).to_string();
        if turn == Turn::Times && self.turn != turn {
            let times = usual(self.set.len());
            for (o, t) in self.set.iter_mut().zip(times) {
                o.time = t;
            }
        }
        if turn != Turn::Never && self.at(&seen).is_none() {
            self.put(&seen);
        }
        (self.turn, self.home, self.since, self.wakes) = (turn, seen, now, 0);
        if turn == Turn::Never && self.lock == self.home {
            self.lock.clear();
        }
    }

    /// Whatever is odd or missing becomes what it usually is.
    fn mend(&mut self) {
        if self.lang != "th" {
            self.lang = "en".into();
        }
        let mut seen = std::collections::HashSet::new();
        self.set.retain(|o| store::good(&o.id) && seen.insert(o.id.clone()));
        self.set.truncate(MOST);
        for o in &mut self.set {
            o.time = o.time.min(3);
        }
        self.wakes = self.wakes.max(0);
        if self.set.is_empty() {
            self.turn = Turn::Never;
        }
    }
    pub fn read(s: &str) -> State {
        let mut o: State = serde_json::from_str(s).unwrap_or_else(|_| {
            // one odd value must not cost everything else: take over what fits
            let mut all = serde_json::to_value(State::default()).unwrap_or_default();
            if let (Ok(Value::Object(j)), Some(a)) = (serde_json::from_str(s), all.as_object_mut()) {
                for (k, v) in j {
                    let was = a.insert(k.clone(), v);
                    if serde_json::from_value::<State>(Value::Object(a.clone())).is_err() {
                        match was {
                            Some(w) => a.insert(k, w),
                            None => a.remove(&k),
                        };
                    }
                }
            }
            serde_json::from_value(all).unwrap_or_default()
        });
        o.mend();
        o
    }
    /// The way version 0.1 kept it.
    fn old(s: &str) -> Option<State> {
        let j: Value = serde_json::from_str(s).ok()?;
        let t = |v: &Value, k: &str| v[k].as_str().unwrap_or_default().to_string();
        let mut o = State { lang: t(&j, "lang"), home: j["home"].as_str()?.into(), lock: t(&j, "lock"), last: t(&j, "last"), ..Default::default() };
        for w in j["widgets"].as_array().into_iter().flatten() {
            if let Some(id) = w["id"].as_i64() {
                o.widgets.insert(id as i32, Widget { project: t(w, "project"), app: t(w, "app"), label: t(w, "label"), ..Default::default() });
            }
        }
        if o.lock == o.home {
            o.lock.clear();
        }
        o.mend();
        Some(o)
    }
}

// ------------------------------------------------------------------------------------------------ the one that counts

struct Kept {
    path: PathBuf,
    now: State,
}
static KEPT: Mutex<Option<Kept>> = Mutex::new(None);
static STAMP: AtomicU64 = AtomicU64::new(1);
static THAI: AtomicBool = AtomicBool::new(false);
/// The chosen language, asked for in every picture.
pub fn thai() -> bool {
    THAI.load(Ordering::Relaxed)
}

/// Reads the file. `old`: what version 0.1 left behind.
pub fn open(files: &Path, old: Option<&str>) {
    let path = files.join("state.json");
    let now = std::fs::read_to_string(&path).ok().map(|s| State::read(&s)).or_else(|| old.and_then(State::old)).unwrap_or_default();
    THAI.store(now.thai(), Ordering::Relaxed);
    *KEPT.lock().unwrap_or_else(|e| e.into_inner()) = Some(Kept { path, now });
    STAMP.fetch_add(1, Ordering::Relaxed);
}
pub fn get() -> State {
    KEPT.lock().unwrap_or_else(|e| e.into_inner()).as_ref().map(|k| k.now.clone()).unwrap_or_default()
}
/// Changes with every change.
pub fn stamp() -> u64 {
    STAMP.load(Ordering::Relaxed)
}
/// Something in the library looks different now: whoever shows it looks again.
pub fn touch() {
    STAMP.fetch_add(1, Ordering::Relaxed);
}
/// Changes something and writes it down, first beside the old file so that a crash can't leave half of one.
pub fn change<R>(f: impl FnOnce(&mut State) -> R) -> R {
    let mut g = KEPT.lock().unwrap_or_else(|e| e.into_inner());
    let k = g.get_or_insert_with(|| Kept { path: PathBuf::new(), now: State::default() });
    let before = k.now.clone();
    let r = f(&mut k.now);
    if k.now != before {
        if !k.path.as_os_str().is_empty()
            && let Ok(s) = serde_json::to_string(&k.now)
        {
            let t = k.path.with_extension("tmp");
            if let Err(e) = std::fs::write(&t, s).and_then(|_| std::fs::rename(&t, &k.path)) {
                log::error!("state: {e}");
            }
        }
        THAI.store(k.now.thai(), Ordering::Relaxed);
        STAMP.fetch_add(1, Ordering::Relaxed);
    }
    r
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::live::days;

    fn on(d: i64, h: i64, m: i64) -> i64 {
        days(2026, 12, 25) * DAY + d * DAY + h * HOUR + m * 60_000
    }
    fn now() -> i64 {
        on(0, 22, 10)
    }
    fn of(ids: &[&str]) -> State {
        let mut s = State { home: "scene".into(), lock: String::new(), ..Default::default() };
        for i in ids {
            s.put(i);
        }
        s
    }
    fn see(s: &State, t: i64) -> (&str, &str) {
        (s.behind(false, t), s.behind(true, t))
    }

    #[test]
    fn takes_turns() {
        let p = |t, times: &[u8], at, wakes| pick(t, times, 1, now(), wakes, at);
        assert_eq!(pick(Turn::Hour, &[], 1, now(), 0, now()), None);
        assert_eq!(pick(Turn::Never, &[0], 5, now(), 0, now()), Some(0));
        for t in [Turn::Never, Turn::Wake, Turn::Hour, Turn::Day] {
            assert_eq!(p(t, &[0, 1, 2], now(), 0), Some(1), "the turns begin with the one that was tapped");
        }
        let four = |f: &dyn Fn(i64) -> Option<usize>| (0..4).map(|i| f(i).unwrap()).collect::<Vec<_>>();
        assert_eq!(four(&|i| p(Turn::Wake, &[0, 1, 2], now(), i)), [1, 2, 0, 1]);
        assert_eq!(four(&|i| p(Turn::Hour, &[0, 1, 2], on(0, 22 + i, 0), 0)), [1, 2, 0, 1]);
        // not at midnight, but in the morning
        assert_eq!((p(Turn::Day, &[0, 1, 2], now() + 4 * HOUR, 0), p(Turn::Day, &[0, 1, 2], now() + 8 * HOUR, 0)), (Some(1), Some(2)));
    }

    #[test]
    fn follows_the_time_of_the_day() {
        let p = |times: &[u8], h| pick(Turn::Times, times, 1, now(), 0, on(0, h, 0)).unwrap();
        assert_eq!([0, 4, 5, 10, 15, 16, 19].map(|h| p(&[0, 1, 2, 3], h)), [3, 3, 0, 1, 1, 2, 3]);
        // where there is none for the time, the one before stays
        assert_eq!([2, 7, 12, 17].map(|h| p(&usual(2), h)), [1, 1, 0, 0]);
        // two for the same time change from day to day
        let q = |t| pick(Turn::Times, &[3, 3], 1, now(), 0, t);
        assert!(q(now()) != q(now() + DAY) && q(now()) == q(now() + 5 * HOUR));
    }

    #[test]
    fn shows_what_was_chosen_for_each_screen() {
        let mut s = of(&["a", "b"]);
        s.turn = Turn::Never;
        assert_eq!(see(&s, now()), ("scene", "scene"));
        s.choose("a", Place::Both, now());
        assert_eq!(see(&s, now()), ("a", "a"));
        // another one on the home screen: the lock screen keeps what it had
        s.choose("b", Place::Home, now());
        assert_eq!(see(&s, now()), ("b", "a"));
        s.choose("scene", Place::Lock, now());
        assert_eq!(see(&s, now()), ("b", "scene"));
        // the same on both is nothing of its own for the lock screen
        s.choose("b", Place::Lock, now());
        assert_eq!(s.lock, "");
        s.choose("a", Place::Lock, now());
        s.choose("a", Place::Home, now());
        assert_eq!((s.home.as_str(), s.lock.as_str()), ("a", ""));
    }

    #[test]
    fn leaves_a_lock_screen_of_its_own_alone() {
        let mut s = of(&["a", "b", "c"]);
        s.choose("b", Place::Both, now());
        s.take(Turn::Hour, now());
        assert_eq!([0, 1, 2].map(|i| s.behind(false, now() + i * HOUR)), ["b", "c", "a"]);
        assert_eq!(s.behind(true, now() + HOUR), "c");
        s.choose("a", Place::Lock, now());
        assert_eq!(see(&s, now() + HOUR), ("c", "a"));
        s.take(Turn::Times, now());
        assert_eq!(s.set.iter().map(|o| o.time).collect::<Vec<_>>(), [0, 1, 3]);
        assert_eq!(s.behind(false, now()), "c");
        // choosing one that did not take part brings it in
        s.take(Turn::Day, now());
        s.choose("new", Place::Home, now());
        assert_eq!((s.set.len(), s.behind(false, now())), (4, "new"));
        // the lock screen went along until now: it keeps what it showed when only the home screen gets another one
        s.choose("a", Place::Both, now());
        s.choose("b", Place::Home, now() + DAY);
        assert_eq!(see(&s, now() + DAY), ("b", "b"), "the day after a it was b's turn anyway");
        // no longer taking turns: what is seen stays
        s.take(Turn::Never, now() + 2 * DAY);
        assert_eq!(see(&s, now() + 9 * DAY).0, "c");
    }

    #[test]
    fn shows_a_new_one_at_once_although_the_hours_choose() {
        for d in 0..4 {
            for h in [2, 7, 12, 17, 22] {
                for others in 1..14 {
                    let ids: Vec<String> = (0..others).map(|i| format!("a{i}")).collect();
                    let mut s = of(&ids.iter().map(|s| s.as_str()).collect::<Vec<_>>());
                    s.choose("a0", Place::Both, now());
                    s.take(Turn::Times, now());
                    let was: Vec<One> = s.set.clone();
                    let at = on(d, h, 0);
                    s.choose("new", Place::Both, at);
                    assert_eq!(see(&s, at), ("new", "new"));
                    assert_eq!(s.set.iter().filter(|o| o.id != "new").cloned().collect::<Vec<_>>(), was, "the others are all still there, in their order");
                }
            }
        }
    }

    #[test]
    fn drops_one_wherever_it_was_used() {
        let mut s = of(&["a", "b", "c"]);
        s.choose("b", Place::Both, now());
        s.choose("c", Place::Lock, now());
        s.take(Turn::Day, now());
        s.gone("b", Some("sea"), now());
        assert_eq!((s.home.as_str(), s.lock.as_str(), s.turn), ("c", "", Turn::Day));
        s.gone("c", Some("sea"), now());
        s.gone("a", Some("sea"), now());
        s.gone("x", Some("sea"), now());
        assert_eq!((s.home.as_str(), s.set.len(), s.turn), ("sea", 0, Turn::Never));
    }

    #[test]
    fn makes_do_with_whatever_it_reads() {
        for t in ["", "[1]", "{}", "null"] {
            assert_eq!(State::read(t), State::default());
        }
        let s = State::read(r#"{"lang":"th","home":7,"turn":"hologram","wakes":-4,"set":[{"id":"a","time":9},{"id":"a"},{"id":"../x"}],"widgets":{"5":{"project":"clock"}}}"#);
        assert_eq!((s.lang.as_str(), s.home.as_str(), s.turn, s.wakes), ("th", "sea", Turn::Never, 0));
        assert_eq!(s.set, [One { id: "a".into(), time: 3 }]);
        assert_eq!(s.widgets[&5].project, "clock");
        let o = State::old(r#"{"lang":"th","home":"x1","lock":"x1","last":"b","widgets":[{"id":12,"project":"coral","app":"com.a","label":"A"}]}"#).unwrap();
        assert_eq!((o.home.as_str(), o.lock.as_str(), o.widgets[&12].app.as_str()), ("x1", "", "com.a"));
        let again = State::read(&serde_json::to_string(&o).unwrap());
        assert_eq!(again, o);
    }
}
