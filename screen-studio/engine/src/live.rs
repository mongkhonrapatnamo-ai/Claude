//! What a design can follow: the clock, the date, the battery, the song that plays, the calendar. The phone tells, the design asks for it with words in braces.

use crate::{
    doc::{Ink, Layer},
    fonts::{self, Type},
    raster,
};
use serde::Deserialize;
use std::{
    collections::BTreeMap,
    sync::{Arc, RwLock},
};
use tiny_skia as sk;

/// A moment on the clock of the wall.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Now {
    pub y: i32,
    pub mo: i32,
    pub d: i32,
    /// 0 = Sunday
    pub wd: i32,
    pub h: i32,
    pub mi: i32,
    pub s: i32,
    pub ms: i32,
}

/// Days since 1970 to year, month, day.
pub fn date(z: i64) -> (i32, i32, i32) {
    let z = z + 719468;
    let (e, n) = (z.div_euclid(146097), z.rem_euclid(146097));
    let y = (n - n / 1460 + n / 36524 - n / 146096) / 365;
    let q = n - (365 * y + y / 4 - y / 100);
    let m = (5 * q + 2) / 153;
    let mo = if m < 10 { m + 3 } else { m - 9 };
    ((y + e * 400 + (mo <= 2) as i64) as i32, mo as i32, (q - (153 * m + 2) / 5 + 1) as i32)
}
pub fn days(y: i32, m: i32, d: i32) -> i64 {
    let y = (y - (m <= 2) as i32) as i64;
    let (e, n) = (y.div_euclid(400), y.rem_euclid(400));
    let q = (153 * (m as i64 + if m > 2 { -3 } else { 9 }) + 2) / 5 + d as i64 - 1;
    e * 146097 + n * 365 + n / 4 - n / 100 + q - 719468
}

impl Now {
    /// From milliseconds since 1970 that already have the zone in them.
    pub fn from(ms: i64) -> Now {
        let (z, r) = (ms.div_euclid(86_400_000), ms.rem_euclid(86_400_000));
        let (y, mo, d) = date(z);
        Now { y, mo, d, wd: (z + 4).rem_euclid(7) as i32, h: (r / 3_600_000) as i32, mi: (r / 60_000 % 60) as i32, s: (r / 1000 % 60) as i32, ms: (r % 1000) as i32 }
    }
    pub fn days(&self) -> i64 {
        days(self.y, self.mo, self.d)
    }
    /// Milliseconds since 1970, with the zone in them.
    pub fn millis(&self) -> i64 {
        self.days() * 86_400_000 + self.today()
    }
    pub fn today(&self) -> i64 {
        ((self.h * 60 + self.mi) * 60 + self.s) as i64 * 1000 + self.ms as i64
    }
}

#[derive(Clone, Debug, Default, PartialEq, Deserialize)]
#[serde(default)]
pub struct Song {
    pub title: String,
    pub artist: String,
    pub app: String,
    pub on: bool,
    /// lengths in milliseconds; `at` is the place in the song when the phone's clock said `when` (since 1970)
    pub len: i64,
    pub at: i64,
    pub when: i64,
    /// file with the cover, and a number that changes with it
    pub cover: String,
    pub stamp: i64,
}

#[derive(Clone, Debug, Default, PartialEq, Deserialize)]
#[serde(default)]
pub struct Event {
    pub title: String,
    pub place: String,
    /// milliseconds since 1970 with the zone in them
    pub from: i64,
    pub to: i64,
    pub all: bool,
    pub c: Option<Ink>,
}

#[derive(Clone, Debug, Default, PartialEq, Deserialize)]
#[serde(default)]
pub struct Facts {
    #[serde(skip)]
    pub now: Now,
    pub thai: bool,
    /// seconds ahead of UTC
    pub tz: i64,
    pub battery: Option<i32>,
    pub charging: bool,
    pub song: Option<Song>,
    /// None = the calendar may not be read
    pub events: Option<Vec<Event>>,
    pub alarm: Option<i64>,
    pub zones: BTreeMap<String, i64>,
    /// parts of the phone's memory and storage in use, in hundredths
    pub storage: Option<i32>,
    pub memory: Option<i32>,
    /// 0 = the week begins on Sunday, 1 = on Monday
    pub monday: bool,
    /// shows made-up things where nothing is known, so that one sees what a design looks like
    #[serde(skip)]
    pub sample: bool,
}

static FACTS: RwLock<Option<Arc<Facts>>> = RwLock::new(None);

/// The phone tells something new; what it does not mention stays as it was.
pub fn told(json: &str) {
    let Ok(new) = serde_json::from_str::<serde_json::Map<String, serde_json::Value>>(json) else { return };
    let mut all = ALL.lock().unwrap_or_else(|e| e.into_inner());
    let all = all.get_or_insert_with(Default::default);
    all.extend(new);
    if let Ok(f) = serde_json::from_value::<Facts>(serde_json::Value::Object(all.clone())) {
        *FACTS.write().unwrap_or_else(|e| e.into_inner()) = Some(Arc::new(f));
    }
}
static ALL: std::sync::Mutex<Option<serde_json::Map<String, serde_json::Value>>> = std::sync::Mutex::new(None);

/// Everything known now.
pub fn facts() -> Facts {
    let mut f = FACTS.read().unwrap_or_else(|e| e.into_inner()).as_ref().map(|f| Facts::clone(f)).unwrap_or_default();
    let ms = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map_or(0, |d| d.as_millis() as i64);
    f.now = Now::from(ms + f.tz * 1000);
    f.thai = crate::state::thai();
    f
}

impl Facts {
    /// How old the moon is, 0..1 (0 = new, 0.5 = full).
    pub fn moon(&self) -> f64 {
        crate::town::moon_at(self.now.millis() / 1000 - self.tz)
    }
    /// Quarter past five on a Tuesday, for small pictures.
    pub fn still() -> Facts {
        Facts { now: Now { y: 2026, mo: 12, d: 29, wd: 2, h: 17, mi: 36, s: 0, ms: 0 }, battery: Some(76), sample: true, ..Default::default() }
    }
    fn song(&self) -> Option<Song> {
        let t = |e: &str, th: &str| if self.thai { th.to_string() } else { e.to_string() };
        // a player that doesn't tell its songs: at least one sees that music is on
        let known = self
            .song
            .clone()
            .filter(|s| !s.title.is_empty() || s.on)
            .map(|s| if s.title.is_empty() { Song { title: t("Music is playing", "กำลังเล่นเพลง"), ..s } } else { s });
        known.or_else(|| {
            self.sample.then(|| Song {
                title: t("Song title", "ชื่อเพลง"), artist: t("Artist", "ศิลปิน"), on: true, len: 200_000, at: 84_000, when: 0, ..Default::default()
            })
        })
    }
    fn event(&self, i: usize) -> Option<Event> {
        let now = self.now.millis();
        if let Some(e) = &self.events
            && (!e.is_empty() || !self.sample)
        {
            return e.iter().filter(|e| e.to > now).nth(i).cloned();
        }
        if !self.sample {
            return None;
        }
        let t = |e: &str, th: &str| if self.thai { th.to_string() } else { e.to_string() };
        let day = self.now.days() * 86_400_000;
        let (n, h, d) = [
            (t("Team meeting", "ประชุมทีม"), 18.5, 0),
            (t("Dinner with friends", "กินข้าวกับเพื่อน"), 19.5, 0),
            (t("Swim", "ว่ายน้ำ"), 7.0, 1),
            (t("Send the drawings", "ส่งงานวาด"), 13.0, 1),
        ]
        .into_iter()
        .nth(i)?;
        let from = day + d * 86_400_000 + (h * 3_600_000.0) as i64;
        Some(Event {
            title: n,
            place: t("Room 4", "ห้อง 4"),
            from,
            to: from + 3_600_000,
            all: false,
            c: Some([Ink::rgb(0x0068b0), Ink::rgb(0xff7657), Ink::rgb(0x3aa17e), Ink::rgb(0x7a5af0)][i % 4]),
        })
    }

    /// How far along something is, 0..1.
    pub fn part(&self, src: &str) -> f32 {
        let n = &self.now;
        let day = n.today() as f64 / 86_400_000.0;
        let month = |m: i32| (days(n.y + m / 12, m % 12 + 1, 1) - days(n.y, m, 1)) as f64;
        (match src {
            // hands go on by the minute: a widget follows them without waking the phone more often
            "hour" => ((n.h * 60 + n.mi) % 720) as f64 / 720.0,
            "day" => (n.h * 60 + n.mi) as f64 / 1440.0,
            "minute" => n.mi as f64 / 60.0,
            "second" => n.s as f64 / 60.0,
            "sweep" => (n.s as f64 + n.ms as f64 / 1000.0) / 60.0,
            "week" => (((n.wd - self.monday as i32).rem_euclid(7)) as f64 + day) / 7.0,
            "month" => (n.d as f64 - 1.0 + day) / month(n.mo),
            "year" => {
                let a = days(n.y, 1, 1);
                ((n.days() - a) as f64 + day) / (days(n.y + 1, 1, 1) - a) as f64
            }
            "battery" => self.battery.unwrap_or(if self.sample { 76 } else { 0 }) as f64 / 100.0,
            "storage" => self.storage.unwrap_or(if self.sample { 58 } else { 0 }) as f64 / 100.0,
            "memory" => self.memory.unwrap_or(if self.sample { 47 } else { 0 }) as f64 / 100.0,
            "song" => self.song().filter(|s| s.len > 0).map_or(0.0, |s| {
                let gone = if s.on && s.when > 0 { (n.millis() - self.tz * 1000 - s.when).max(0) } else { 0 };
                ((s.at + gone) as f64 / s.len as f64).min(1.0)
            }),
            "playing" => self.song().is_some_and(|s| s.on) as i32 as f64,
            "paused" => !self.song().is_some_and(|s| s.on) as i32 as f64,
            _ => src.strip_prefix("event").and_then(|n| n.parse::<usize>().ok()).map_or(0.0, |n| self.event(n.max(1) - 1).is_some() as i32 as f64),
        }) as f32
    }
    /// A colour that something alive has: that of the calendar an event stands in.
    pub fn ink(&self, src: &str) -> Option<Ink> {
        self.event(src.strip_prefix("event")?.parse::<usize>().ok()?.max(1) - 1)?.c
    }
    /// How far a stretch of days is: how many there are, and which one is today (0 = the first). Of a day: its hours.
    fn stretch(&self, of: &str) -> (i64, i64) {
        let n = &self.now;
        let (a, b) = match of {
            "day" => return (24, n.h as i64),
            "week" => (n.days() - (n.wd - self.monday as i32).rem_euclid(7) as i64, 0),
            "month" => (days(n.y, n.mo, 1), days(n.y + n.mo / 12, n.mo % 12 + 1, 1)),
            _ => (days(n.y, 1, 1), days(n.y + 1, 1, 1)),
        };
        (if b == 0 { 7 } else { b - a }, n.days() - a)
    }
}

// ------------------------------------------------------------------------------------------------ words

/// A piece of a sentence that follows something.
#[derive(Clone, Debug, PartialEq)]
pub enum Piece {
    Said(String),
    /// a pattern of the clock or the date, whether in Thai, and the zone it is meant for
    Time(String, bool, String),
    Fact(String),
}

/// Splits what stands in `live`: a bare pattern such as HH:mm, or a sentence with {…} in it.
pub fn pieces(live: &str) -> Vec<Piece> {
    let one = |s: &str| {
        let (s, zone) = s.split_once('@').unwrap_or((s, ""));
        let (thai, p) = s.strip_prefix("th:").map_or((false, s), |p| (true, p));
        if is_time(p) { Piece::Time(p.into(), thai, zone.into()) } else { Piece::Fact(s.into()) }
    };
    if !live.contains('{') {
        return vec![one(live)];
    }
    let (mut out, mut rest) = (vec![], live);
    while let Some(a) = rest.find('{') {
        let Some(b) = rest[a..].find('}') else { break };
        if a > 0 {
            out.push(Piece::Said(rest[..a].into()));
        }
        out.push(one(&rest[a + 1..a + b]));
        rest = &rest[a + b + 1..];
    }
    if !rest.is_empty() {
        out.push(Piece::Said(rest.into()));
    }
    out
}

/// Only made of letters that stand for parts of a time.
fn is_time(p: &str) -> bool {
    let mut quote = false;
    !p.is_empty()
        && !p.starts_with("days")
        && !p.starts_with('%')
        && p.chars().any(|c| c.is_ascii_alphabetic())
        && p.chars().all(|c| {
            if c == '\'' {
                quote = !quote;
            }
            quote || !c.is_ascii_alphabetic() || "HhmsaEdMyBWN".contains(c)
        })
}

/// One part of a pattern: the letter and how often it stands there, or text between.
#[derive(Clone, Debug, PartialEq)]
pub enum Token {
    Part(char, usize),
    Text(String),
}
pub fn tokens(p: &str) -> Vec<Token> {
    let (mut out, mut quote): (Vec<Token>, bool) = (vec![], false);
    for c in p.chars() {
        if c == '\'' {
            quote = !quote;
            continue;
        }
        if !quote && c.is_ascii_alphabetic() {
            if let Some(Token::Part(l, n)) = out.last_mut()
                && *l == c
            {
                *n += 1;
            } else {
                out.push(Token::Part(c, 1));
            }
        } else if let Some(Token::Text(t)) = out.last_mut() {
            t.push(c);
        } else {
            out.push(Token::Text(c.into()));
        }
    }
    out
}

pub const DAY: [&str; 7] = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
pub const MONTH: [&str; 12] = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
pub const DAY_TH: [&str; 7] = ["อาทิตย์", "จันทร์", "อังคาร", "พุธ", "พฤหัสบดี", "ศุกร์", "เสาร์"];
pub const DAY_TH_SHORT: [&str; 7] = ["อา.", "จ.", "อ.", "พ.", "พฤ.", "ศ.", "ส."];
pub const MONTH_TH: [&str; 12] = ["มกราคม", "กุมภาพันธ์", "มีนาคม", "เมษายน", "พฤษภาคม", "มิถุนายน", "กรกฎาคม", "สิงหาคม", "กันยายน", "ตุลาคม", "พฤศจิกายน", "ธันวาคม"];
pub const MONTH_TH_SHORT: [&str; 12] = ["ม.ค.", "ก.พ.", "มี.ค.", "เม.ย.", "พ.ค.", "มิ.ย.", "ก.ค.", "ส.ค.", "ก.ย.", "ต.ค.", "พ.ย.", "ธ.ค."];

/// A number up to 99 in words: its tens and what comes after them.
fn counted(n: i32, thai: bool) -> (String, &'static str) {
    let (t, o) = ((n / 10 % 10) as usize, (n % 10) as usize);
    if thai {
        const D: [&str; 10] = ["ศูนย์", "หนึ่ง", "สอง", "สาม", "สี่", "ห้า", "หก", "เจ็ด", "แปด", "เก้า"];
        let tens = match t {
            0 => return (String::new(), D[o]),
            1 => "สิบ".to_string(),
            2 => "ยี่สิบ".into(),
            t => format!("{}สิบ", D[t]),
        };
        return (tens, ["", "เอ็ด"].get(o).unwrap_or(&D[o]));
    }
    const S: [&str; 10] = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"];
    const E: [&str; 10] = ["ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    const T: [&str; 10] = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
    match (t, o) {
        (0, o) => (String::new(), S[o]),
        (1, o) => (E[o].into(), ""),
        (t, 0) => (T[t].into(), ""),
        (t, o) => (format!("{} ", T[t]), S[o]),
    }
}
pub fn spelled(n: i32, thai: bool) -> String {
    let (t, o) = counted(n, thai);
    t + o
}

/// The number of the clock or the calendar that a letter follows, and how many different ones there are: h(our), m(inute), s(econd), w(eekday), d(ay), M(onth).
pub fn follows(c: char) -> Option<(char, i32)> {
    Some(match c {
        'H' | 'h' | 'W' | 'a' => ('h', 24),
        'm' | 'N' => ('m', 60),
        's' => ('s', 60),
        'E' => ('w', 7),
        'd' => ('d', 31),
        'M' => ('M', 12),
        _ => return None,
    })
}
/// What a part of a pattern says when its number is the `v`th, cut into pieces of which each has only a few different words.
/// A clock on the home screen is put together from pictures of them. Always as many pieces, and together the same as [said].
pub fn split(c: char, n: usize, v: i32, thai: bool) -> Vec<String> {
    let Some((of, _)) = follows(c) else { return vec![] };
    let mut t = Now { y: 2026, mo: 1, d: 1, ..Default::default() };
    match of {
        'h' => t.h = v,
        'm' => t.mi = v,
        's' => t.s = v,
        'w' => t.wd = v,
        'd' => t.d = v + 1,
        _ => t.mo = v + 1,
    }
    let s = said(c, n, &t, thai);
    match (c, thai) {
        ('W', true) => {
            let (a, b) = counted(v, true);
            vec![a, b.into()]
        }
        ('N', true) if v == 0 => vec![s, String::new(), String::new()],
        ('N', true) => {
            let (a, b) = counted(v, true);
            vec![a, b.into(), "นาที".into()]
        }
        ('N', false) => match v {
            0 => vec![s, String::new()],
            1..10 => vec!["oh ".into(), counted(v, false).1.into()],
            v => {
                let (a, b) = counted(v, false);
                vec![a, b.into()]
            }
        },
        _ if s.bytes().all(|b| b.is_ascii_digit()) => {
            let at = s.len() - 1;
            vec![s[..at].into(), s[at..].into()]
        }
        _ => vec![s],
    }
}

/// What one part of a pattern says at this moment.
pub fn said(c: char, n: usize, t: &Now, thai: bool) -> String {
    let two = |v: i32| if n >= 2 { format!("{v:02}") } else { v.to_string() };
    match c {
        'H' => two(t.h),
        'h' => two((t.h + 11) % 12 + 1),
        'm' => two(t.mi),
        's' => two(t.s),
        'a' => (if t.h < 12 { "AM" } else { "PM" }).into(),
        'd' => two(t.d),
        'M' => match n {
            1 | 2 => two(t.mo),
            3 => (if thai { MONTH_TH_SHORT[(t.mo - 1) as usize] } else { &MONTH[(t.mo - 1) as usize][..3] }).into(),
            _ => (if thai { MONTH_TH } else { MONTH })[(t.mo - 1) as usize].into(),
        },
        'E' => match n {
            1..=3 => (if thai { DAY_TH_SHORT[t.wd as usize] } else { &DAY[t.wd as usize][..3] }).into(),
            _ => (if thai { DAY_TH } else { DAY })[t.wd as usize].into(),
        },
        'y' => {
            if n == 2 {
                format!("{:02}", t.y % 100)
            } else {
                t.y.to_string()
            }
        }
        'B' => (t.y + 543).to_string(),
        // hour and minute in words
        'W' => spelled(if thai { t.h } else { (t.h + 11) % 12 + 1 }, thai),
        'N' => match (t.mi, thai) {
            (0, true) => "ตรง".into(),
            (0, false) => "o’clock".into(),
            (m, true) => spelled(m, true) + "นาที",
            (m @ 1..10, false) => format!("oh {}", spelled(m, false)),
            (m, false) => spelled(m, false),
        },
        c => c.to_string().repeat(n),
    }
}

pub fn time(p: &str, t: &Now, thai: bool) -> String {
    tokens(p)
        .into_iter()
        .map(|k| match k {
            Token::Part(c, n) => said(c, n, t, thai),
            Token::Text(s) => s,
        })
        .collect()
}

/// How many seconds another place is ahead of UTC. As long as the phone has not said it, the winter time of the places we know.
fn ahead(f: &Facts, zone: &str) -> Option<i64> {
    f.zones.get(zone).copied().or_else(|| crate::ready::PLACES.iter().find(|p| p.0 == zone).map(|p| p.3 * 60))
}
/// The clock of another place, or here when nothing is known about it.
pub fn there(f: &Facts, zone: &str) -> Now {
    ahead(f, zone).map_or(f.now, |z| Now::from(f.now.millis() + (z - if f.sample && f.tz == 0 { 25_200 } else { f.tz }) * 1000))
}

fn fact(k: &str, f: &Facts) -> String {
    // th: or en: in front of it asks for one language, whatever the app speaks
    let (k, thai) = [("th:", true), ("en:", false)].iter().find_map(|(p, t)| Some((k.strip_prefix(p)?, *t))).unwrap_or((k, f.thai));
    let t = |e: &str, th: &str| if thai { th.to_string() } else { e.to_string() };
    let hm = |ms: i64| time("HH:mm", &Now::from(ms), false);
    if let Some(d) = k.strip_prefix("days:") {
        let mut p = d.splitn(3, '-').filter_map(|v| v.parse::<i32>().ok());
        let (Some(y), Some(m), Some(d)) = (p.next(), p.next(), p.next()) else { return String::new() };
        if !(1..=12).contains(&m) || !(1..=31).contains(&d) {
            return String::new();
        }
        return (days(y, m, d) - f.now.days()).abs().to_string();
    }
    if let Some(z) = k.strip_prefix("gap:") {
        let m = (there(f, z).millis() - f.now.millis()) / 60_000;
        let h = m.abs() / 60;
        let part = ["", "¼", "½", "¾"][(m.abs() % 60 / 15) as usize];
        let n = format!("{}{}{part}", if m < 0 { "−" } else { "+" }, if h == 0 && !part.is_empty() { String::new() } else { h.to_string() });
        return if m == 0 { t("Same time", "เวลาเดียวกัน") } else { t(&format!("{n} h"), &format!("{n} ชม.")) };
    }
    if let Some(d) = k.strip_prefix("daysword:") {
        let mut p = d.splitn(3, '-').filter_map(|v| v.parse::<i32>().ok());
        let (Some(y), Some(m), Some(d)) = (p.next(), p.next(), p.next()) else { return String::new() };
        return match days(y, m.clamp(1, 12), d) - f.now.days() {
            0 => t("days · it is today", "วัน · ถึงแล้ววันนี้"),
            1 => t("day to go", "วันที่เหลือ"),
            -1 => t("day ago", "วันที่ผ่านมา"),
            2.. => t("days to go", "วันที่เหลือ"),
            _ => t("days ago", "วันที่ผ่านมา"),
        };
    }
    if let Some(r) = k.strip_prefix("event") {
        let (n, what) = r.split_once('.').unwrap_or((r, ""));
        let Some(e) = f.event(n.parse::<usize>().unwrap_or(1).saturating_sub(1)) else {
            return match (n, what, f.events.is_none()) {
                ("1", "", true) => t("Tap to connect the calendar", "แตะเพื่อเชื่อมปฏิทิน"),
                ("1", "", _) => t("Nothing planned", "ไม่มีนัด"),
                // where there is little room
                ("1", "short", true) => t("Calendar", "ปฏิทิน"),
                ("1", "short", _) => t("No plans", "ไม่มีนัด"),
                _ => String::new(),
            };
        };
        let a = Now::from(e.from);
        let gap = a.days() - f.now.days();
        let day = match gap {
            ..=0 => t("Today", "วันนี้"),
            1 => t("Tomorrow", "พรุ่งนี้"),
            2..=6 => time("EEEE", &a, thai),
            _ => time("d MMM", &a, thai),
        };
        return match what {
            "time" if e.all => t("All day", "ทั้งวัน"),
            "time" => hm(e.from),
            "end" => {
                if e.all {
                    String::new()
                } else {
                    hm(e.to)
                }
            }
            "day" => day,
            "when" => {
                if e.all {
                    day
                } else {
                    format!("{day} {}", hm(e.from))
                }
            }
            "place" => e.place,
            _ => e.title,
        };
    }
    let song = |g: &dyn Fn(&Song) -> String| f.song().map(|s| g(&s)).unwrap_or_default();
    match k {
        "battery" => f.battery.or(f.sample.then_some(76)).map(|b| b.to_string()).unwrap_or_default(),
        "charging" => {
            if f.charging {
                t("Charging", "กำลังชาร์จ")
            } else {
                String::new()
            }
        }
        "song" => f.song().map_or_else(|| t("Nothing is playing", "ไม่มีเพลงเล่นอยู่"), |s| s.title),
        "artist" => song(&|s| s.artist.clone()),
        "player" => song(&|s| s.app.clone()),
        "alarm" => f.alarm.map(hm).or_else(|| f.sample.then(|| "06:30".into())).unwrap_or_else(|| t("No alarm", "ไม่ได้ตั้งปลุก")),
        // when it rings: today says nothing, everything else says the day
        "alarmday" => match f.alarm.map(Now::from) {
            Some(a) => match a.days() - f.now.days() {
                0 => t("Today", "วันนี้"),
                1 => t("Tomorrow", "พรุ่งนี้"),
                _ => time("EEEE", &a, thai),
            },
            None if f.sample => t("Tomorrow", "พรุ่งนี้"),
            None => String::new(),
        },
        "storage" => f.storage.or(f.sample.then_some(58)).map(|b| b.to_string()).unwrap_or_default(),
        "memory" => f.memory.or(f.sample.then_some(47)).map(|b| b.to_string()).unwrap_or_default(),
        "greeting" => match f.now.h {
            5..=11 => t("Good morning", "สวัสดีตอนเช้า"),
            12..=16 => t("Good afternoon", "สวัสดีตอนบ่าย"),
            17..=20 => t("Good evening", "สวัสดีตอนเย็น"),
            _ => t("Good night", "ราตรีสวัสดิ์"),
        },
        "moon" => {
            const EN: [&str; 8] = ["New moon", "Waxing crescent", "First quarter", "Waxing gibbous", "Full moon", "Waning gibbous", "Last quarter", "Waning crescent"];
            const TH: [&str; 8] =
                ["เดือนดับ", "ข้างขึ้น\u{200b}เสี้ยว", "ขึ้น\u{200b}ครึ่งดวง", "ข้างขึ้น\u{200b}ค่อนดวง", "เต็มดวง", "ข้างแรม\u{200b}ค่อนดวง", "แรม\u{200b}ครึ่งดวง", "ข้างแรม\u{200b}เสี้ยว"];
            let i = (f.moon() * 8.0).round() as usize % 8;
            t(EN[i], TH[i])
        }
        "moonlight" => (((1.0 - (f.moon() * std::f64::consts::TAU).cos()) / 2.0 * 100.0).round() as i32).to_string(),
        "%year" | "%month" | "%week" | "%day" => ((f.part(&k[1..]) * 100.0).floor() as i32).to_string(),
        "dayofyear" => (f.now.days() - days(f.now.y, 1, 1) + 1).to_string(),
        "yearleft" => (days(f.now.y + 1, 1, 1) - f.now.days()).to_string(),
        "daysleft" => {
            let n = days(f.now.y + 1, 1, 1) - f.now.days();
            t(&format!("{n} day{} left", if n == 1 { "" } else { "s" }), &format!("เหลืออีก {n} วัน"))
        }
        _ => String::new(),
    }
}

/// The words of a layer that follows something, as they are now.
pub fn words(live: &str, f: &Facts) -> String {
    pieces(live)
        .into_iter()
        .map(|p| match p {
            Piece::Said(s) => s,
            Piece::Time(p, th, z) => time(&p, &if z.is_empty() { f.now } else { there(f, &z) }, th),
            Piece::Fact(k) => fact(&k, f),
        })
        .collect()
}

/// The day a countdown runs to, in milliseconds.
fn when(k: &str) -> i64 {
    let v: Vec<i32> = k.rsplit(':').next().unwrap_or_default().split('-').filter_map(|v| v.parse().ok()).collect();
    if let [y, m, d] = v[..] { days(y, m.clamp(1, 12), d) * 86_400_000 } else { 0 }
}

/// The words at their widest, whatever the clock says: the room they need.
pub fn widest(live: &str, ty: &Type, f: &Facts) -> String {
    let long = |v: Vec<String>| v.into_iter().map(|s| (fonts::width(&s, ty), s)).max_by(|a, b| a.0.total_cmp(&b.0)).map(|m| m.1).unwrap_or_default();
    let digit = long((0..10).map(|d| d.to_string()).collect());
    let all = |c: char, n: usize, thai: bool| -> Vec<String> {
        let t = |h, mi, d, mo, wd| Now { y: 2026, mo, d, wd, h, mi, s: 0, ms: 0 };
        match c {
            'a' => vec!["AM".into(), "PM".into()],
            'E' => (0..7).map(|w| said(c, n, &t(0, 0, 1, 1, w), thai)).collect(),
            'M' if n > 2 => (1..13).map(|m| said(c, n, &t(0, 0, 1, m, 0), thai)).collect(),
            'W' => (0..24).map(|h| said(c, n, &t(h, 0, 1, 1, 0), thai)).collect(),
            'N' => (0..60).map(|m| said(c, n, &t(0, m, 1, 1, 0), thai)).collect(),
            'y' | 'B' => vec![digit.repeat(if n == 2 && c == 'y' { 2 } else { 4 })],
            _ => vec![digit.repeat(2)],
        }
    };
    pieces(live)
        .into_iter()
        .map(|p| match p {
            Piece::Said(s) => s,
            Piece::Time(p, thai, _) => tokens(&p)
                .into_iter()
                .map(|k| match k {
                    Token::Part(c, n) => long(all(c, n, thai)),
                    Token::Text(s) => s,
                })
                .collect(),
            Piece::Fact(k) => match k.trim_start_matches("th:").trim_start_matches("en:") {
                "battery" | "storage" | "memory" | "dayofyear" | "yearleft" | "%year" | "%month" | "%week" | "%day" | "moonlight" => "100".into(),
                "alarm" => long(vec![format!("{0}{0}:{0}{0}", digit), fact(&k, &Facts { thai: f.thai, ..Default::default() })]),
                "greeting" => long([8, 13, 18, 23].map(|h| fact(&k, &Facts { now: Now { h, ..f.now }, thai: f.thai, ..Default::default() })).into()),
                "moon" => long((0..8).map(|i| fact(&k, &Facts { now: Now::from(947_182_440_000 + i * 318_930_350), thai: f.thai, ..Default::default() })).collect()),
                "alarmday" => long((0..7).map(|i| fact(&k, &Facts { alarm: Some(f.now.millis() + i * 86_400_000), ..f.clone() })).collect()),
                "daysleft" => fact(&k, &Facts { now: Now { mo: 1, d: 1, ..f.now }, ..f.clone() }),
                n if n.starts_with("days:") => "100".into(),
                n if n.starts_with("daysword:") => long((-2..3).map(|i| fact(&k, &Facts { now: Now::from(when(n) - i * 86_400_000), ..f.clone() })).collect()),
                _ => fact(&k, &Facts { sample: true, ..f.clone() }),
            },
        })
        .collect()
}

/// How soon the words can be different, in milliseconds.
pub fn next(live: &str) -> i64 {
    let mut n = 60_000;
    for p in pieces(live) {
        if let Piece::Time(p, ..) = p
            && tokens(&p).iter().any(|t| matches!(t, Token::Part('s', _)))
        {
            n = 1000;
        }
    }
    n
}

/// Above a column of a calendar; 0 = Sunday.
pub fn day_letter(w: usize, thai: bool) -> &'static str {
    if thai { DAY_TH_SHORT[w % 7].trim_end_matches('.') } else { &DAY[w % 7][..1] }
}
/// The days of this month in rows, today with a dot behind it.
pub fn month(m: &mut sk::PixmapMut, l: &Layer, t: sk::Transform, f: &Facts) {
    let n = f.now;
    let (cw, ch) = (l.w / 7.0, l.h / 7.0);
    let size = if l.size > 0.0 { l.size } else { cw.min(ch) * 0.5 };
    let first = days(n.y, n.mo, 1);
    let lead = ((first + 4).rem_euclid(7) - f.monday as i64).rem_euclid(7);
    let count = days(n.y + n.mo / 12, n.mo % 12 + 1, 1) - first;
    let ty = Type { weight: l.weight, font: &l.font, ..Type::plain(size, l.weight) };
    let mut put = |s: &str, c: i64, r: i64, ink: Ink| {
        let (p, _, h) = fonts::letters(s, &ty);
        if let Some(p) = p {
            m.fill_path(&p, &raster::paint(ink), sk::FillRule::Winding, t.pre_translate(cw * (c as f32 + 0.5), ch * (r as f32 + 0.5) - h / 2.0), None);
        }
    };
    let faint = Ink(l.fill.0, l.fill.1, l.fill.2, (l.fill.3 as f32 * 0.55) as u8);
    let accent = if l.line.3 > 0 { l.line } else { Ink::rgb(0x0068b0) };
    for i in 0..7 {
        let w = ((i + f.monday as i64) % 7) as usize;
        put(day_letter(w, l.live == "th"), i, 0, faint);
    }
    let mut dots = vec![];
    for d in 1..=count {
        let at = lead + d - 1;
        dots.push((d, at % 7, at / 7 + 1));
    }
    if let Some((_, c, r)) = dots.iter().find(|q| q.0 == n.d as i64) {
        let (x, y, q) = (cw * (*c as f32 + 0.5), ch * (*r as f32 + 0.5), cw.min(ch) * 0.48);
        if let Some(b) = sk::PathBuilder::from_circle(x, y, q) {
            m.fill_path(&b, &raster::paint(accent), sk::FillRule::Winding, t, None);
        }
    }
    let on = if accent.light() > 0.6 { Ink::rgb(0x10151c) } else { Ink::WHITE };
    let mut put = |s: &str, c: i64, r: i64, ink: Ink| {
        let (p, _, h) = fonts::letters(s, &ty);
        if let Some(p) = p {
            m.fill_path(&p, &raster::paint(ink), sk::FillRule::Winding, t.pre_translate(cw * (c as f32 + 0.5), ch * (r as f32 + 0.5) - h / 2.0), None);
        }
    };
    for (d, c, r) in dots {
        put(&d.to_string(), c, r, if d == n.d as i64 { on } else { l.fill });
    }
}

/// One dot for every day of a year (or month, week) or hour of a day: those behind us, today, those to come.
pub fn dots(m: &mut sk::PixmapMut, l: &Layer, t: sk::Transform, f: &Facts) {
    let (n, now) = f.stretch(&l.live);
    // as many columns as make the dots stand evenly in the box
    let cols = (1..=n).min_by(|a, b| {
        let off = |c: i64| ((l.w / c as f32) / (l.h / (n as f32 / c as f32).ceil())).ln().abs();
        off(*a).total_cmp(&off(*b))
    });
    let cols = cols.unwrap_or(1);
    let rows = (n + cols - 1) / cols;
    let step = (l.w / cols as f32).min(l.h / rows as f32);
    let (x0, y0) = ((l.w - step * cols as f32) / 2.0, (l.h - step * rows as f32) / 2.0);
    let r = step * 0.5 * if l.inner > 0.0 { l.inner } else { 0.62 };
    let today = if l.fill2.3 > 0 { l.fill2 } else { l.line };
    for (which, ink, k) in [(0, l.line, 1.0), (1, today, 1.25), (2, l.fill, 1.0)] {
        let mut b = sk::PathBuilder::new();
        for i in 0..n {
            if (i - now).signum() + 1 == which {
                b.push_circle(x0 + step * ((i % cols) as f32 + 0.5), y0 + step * ((i / cols) as f32 + 0.5), r * k);
            }
        }
        if let Some(p) = b.finish() {
            m.fill_path(&p, &raster::paint(ink), sk::FillRule::Winding, t, None);
        }
    }
}

/// The moon as it stands tonight: `fill` is its light, `line` the part in the dark.
pub fn moon(m: &mut sk::PixmapMut, l: &Layer, t: sk::Transform, f: &Facts) {
    let age = f.moon();
    let r = l.w.min(l.h) / 2.0;
    let (cx, cy) = (l.w / 2.0, l.h / 2.0);
    if let Some(p) = sk::PathBuilder::from_circle(cx, cy, r) {
        m.fill_path(&p, &raster::paint(l.line), sk::FillRule::Winding, t, None);
    }
    // the light's edge is half an ellipse: from the lit rim to the line between light and dark
    let lit = if age < 0.5 { 1.0 } else { -1.0 }; // the right side while it grows
    let inner = (age * std::f64::consts::TAU).cos() as f32 * r * lit;
    let mut b = sk::PathBuilder::new();
    const N: i32 = 48;
    for i in 0..=N {
        let a = i as f32 / N as f32 * std::f32::consts::PI;
        let (x, y) = (cx + a.sin() * r * lit, cy - a.cos() * r);
        if i == 0 { b.move_to(x, y) } else { b.line_to(x, y) }
    }
    for i in (0..=N).rev() {
        let a = i as f32 / N as f32 * std::f32::consts::PI;
        b.line_to(cx + a.sin() * inner, cy - a.cos() * r);
    }
    b.close();
    if let Some(p) = b.finish() {
        m.fill_path(&p, &raster::paint(l.fill), sk::FillRule::Winding, t, None);
        // a few seas, only where there is light
        let Some(mut lit) = sk::Mask::new(m.width(), m.height()) else { return };
        lit.fill_path(&p, sk::FillRule::Winding, true, t);
        let sea = l.fill.mix(l.line, 0.22);
        for (x, y, q) in [(-0.32, -0.28, 0.2), (0.18, -0.42, 0.13), (0.3, 0.08, 0.22), (-0.2, 0.3, 0.16), (0.05, -0.08, 0.1), (0.12, 0.52, 0.12)] {
            if let Some(c) = sk::PathBuilder::from_circle(cx + x * r, cy + y * r, q * r) {
                m.fill_path(&c, &raster::paint(sea), sk::FillRule::Winding, t, Some(&lit));
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn knows_the_widest_words() {
        let f = Facts::still();
        let t = Type::plain(100.0, 600);
        for (live, now) in [
            ("HH:mm", "20:48"),
            ("{EEEE} {d}", "Wednesday 28"),
            ("{th:EEEE}", "พฤหัสบดี"),
            ("{battery}%", "100%"),
            ("{W}\n{N}", "eleven\ntwenty seven"),
            ("{en:greeting}", "Good afternoon"),
        ] {
            let w = widest(live, &t, &f);
            assert!(fonts::width(&w, &t) >= fonts::width(now, &t) - 0.01, "{live}: {w}");
        }
        assert_eq!(words("{en:greeting} {th:greeting}", &f), "Good evening สวัสดีตอนเย็น");
        assert_eq!(words("{%day} {alarmday}", &f), "73 Tomorrow");
        assert_eq!(f.stretch("year"), (365, 362));
        assert_eq!(f.stretch("month"), (31, 28));
        assert_eq!(f.stretch("week"), (7, 2));
        assert_eq!((f.part("event1"), f.part("event9")), (1.0, 0.0));
        // full moon on Christmas Eve 2026
        assert_eq!(words("{en:moon}", &Facts { now: Now { d: 24, ..f.now }, ..f.clone() }), "Full moon");
    }

    #[test]
    fn dates_there_and_back() {
        for z in (-800_000..800_000).step_by(977) {
            let (y, m, d) = date(z);
            assert_eq!(days(y, m, d), z);
        }
        let n = Now::from(days(2026, 12, 30) * 86_400_000 + 5 * 3_600_000 + 7 * 60_000 + 9_010);
        assert_eq!((n.y, n.mo, n.d, n.wd, n.h, n.mi, n.s, n.ms), (2026, 12, 30, 3, 5, 7, 9, 10));
    }

    #[test]
    fn says_what_is_asked() {
        let mut f = Facts::still();
        let w = |s: &str, f: &Facts| words(s, f);
        assert_eq!(w("HH:mm", &f), "17:36");
        assert_eq!(w("EEE d MMM", &f), "Tue 29 Dec");
        assert_eq!(w("h:mm a", &f), "5:36 PM");
        assert_eq!(w("{th:EEEE}ที่ {th:d MMMM BBBB}", &f), "อังคารที่ 29 ธันวาคม 2569");
        assert_eq!(w("{W} {N}", &f), "five thirty six");
        assert_eq!(w("{th:W}นาฬิกา {th:N}", &f), "สิบเจ็ดนาฬิกา สามสิบหกนาที");
        let at = |mi: i32| Facts { now: Now { mi, ..f.now }, ..f.clone() };
        assert_eq!((w("{W} {N}", &at(0)), w("{W} {N}", &at(5)), w("{th:N}", &at(0))), ("five o’clock".into(), "five oh five".into(), "ตรง".into()));
        assert_eq!(w("{en:gap:Europe/London} {th:gap:Asia/Kolkata} {en:gap:Asia/Bangkok}", &f), "−7 h −1½ ชม. Same time");
        assert_eq!(w("{en:daysword:2026-12-30} {en:daysword:2026-12-20} {en:daysleft}", &f), "day to go days ago 3 days left");
        assert_eq!(w("{battery}% left", &f), "76% left");
        assert_eq!(w("{days:2027-04-13} days", &f), "105 days");
        f.zones.insert("Asia/Tokyo".into(), 9 * 3600);
        f.tz = 7 * 3600;
        assert_eq!(w("Tokyo {HH:mm@Asia/Tokyo}", &f), "Tokyo 19:36");
        assert_eq!(w("{event1.time} {event1}", &f), "18:30 Team meeting");
        f.sample = false;
        assert_eq!((w("{song}", &f), w("{artist}", &f), w("{event1}", &f)), ("Nothing is playing".into(), "".into(), "Tap to connect the calendar".into()));
        f.events = Some(vec![Event { title: "Late".into(), from: f.now.millis() - 9, to: f.now.millis() - 1, ..Default::default() }]);
        assert_eq!(w("{event1}{event2}", &f), "Nothing planned");
        assert_eq!((f.part("day") * 1000.0).round(), 733.0);
        assert!(next("{HH:mm:ss}") == 1000 && next("HH:mm") == 60_000);
    }

    #[test]
    fn remembers_what_the_phone_told() {
        told(r#"{"battery":50,"tz":25200}"#);
        told(r#"{"charging":true,"song":{"title":"A","len":1000,"at":500}}"#);
        let f = facts();
        assert!(f.battery == Some(50) && f.charging && f.tz == 25200 && f.part("song") == 0.5 && f.now.y >= 2026);
    }
}
