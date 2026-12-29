//! The project file: layers, keyframes and how a value is read at a moment in time.
//! The Kotlin twin is `shell/…/Doc.kt`; both are checked with `scenes/check-time.json`.

use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;

pub const LINEAR: u8 = 0;
pub const SMOOTH: u8 = 1;
pub const HOLD: u8 = 2;

/// One keyframe: time in milliseconds, value, and how it moves on to the next one.
#[derive(Clone, Copy, Debug, PartialEq, Serialize, Deserialize)]
pub struct Key(pub i32, pub f32, #[serde(default)] pub u8);

pub fn at(keys: &[Key], t: i32) -> Option<f32> {
    let first = keys.first()?;
    if t <= first.0 { return Some(first.1); }
    let i = keys.partition_point(|k| k.0 <= t);
    let a = keys[i - 1];
    let Some(b) = keys.get(i) else { return Some(a.1) };
    let f = (t - a.0) as f32 / (b.0 - a.0).max(1) as f32;
    let f = match a.2 { HOLD => 0.0, SMOOTH => f * f * (3.0 - 2.0 * f), _ => f };
    Some(a.1 + (b.1 - a.1) * f)
}

#[derive(Clone, Copy, PartialEq, Eq, Debug, Default)]
pub struct Ink(pub u8, pub u8, pub u8, pub u8);

impl Ink {
    pub const fn rgb(v: u32) -> Self { Ink((v >> 16) as u8, (v >> 8) as u8, v as u8, 255) }
    pub fn hex(self) -> String { format!("#{:02X}{:02X}{:02X}{:02X}", self.3, self.0, self.1, self.2) }
    pub fn parse(s: &str) -> Option<Self> {
        let h = s.strip_prefix('#')?;
        let v = u32::from_str_radix(h, 16).ok()?;
        Some(match h.len() { 6 => Ink::rgb(v), 8 => Ink((v >> 16) as u8, (v >> 8) as u8, v as u8, (v >> 24) as u8), _ => return None })
    }
}
impl Serialize for Ink {
    fn serialize<S: serde::Serializer>(&self, s: S) -> Result<S::Ok, S::Error> { s.serialize_str(&self.hex()) }
}
impl<'de> Deserialize<'de> for Ink {
    fn deserialize<D: serde::Deserializer<'de>>(d: D) -> Result<Self, D::Error> {
        let s = String::deserialize(d)?;
        Ink::parse(&s).ok_or_else(|| serde::de::Error::custom("not a colour"))
    }
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Stroke {
    pub c: Ink,
    pub w: f32,
    #[serde(default, skip_serializing_if = "is_false")]
    pub e: bool,
    /// x, y, x, y … in page units
    pub p: Vec<f32>,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize, Default)]
#[serde(default)]
pub struct Paint {
    #[serde(skip_serializing_if = "Option::is_none")]
    pub c: Option<Ink>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub m: Option<f32>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub r: Option<f32>,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Part { pub on: bool, pub tx: f32, pub ty: f32, pub tz: f32, pub rx: f32, pub ry: f32, pub rz: f32, pub s: f32 }
impl Default for Part { fn default() -> Self { Part { on: true, tx: 0.0, ty: 0.0, tz: 0.0, rx: 0.0, ry: 0.0, rz: 0.0, s: 1.0 } } }

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Model {
    pub src: String,
    /// which pose plays; -1 = none
    pub clip: i32,
    pub speed: f32,
    pub yaw: f32, pub pitch: f32, pub dist: f32, pub fov: f32,
    pub lyaw: f32, pub lpitch: f32, pub lpower: f32, pub amb: f32,
    #[serde(skip_serializing_if = "BTreeMap::is_empty")]
    pub mats: BTreeMap<String, Paint>,
    #[serde(skip_serializing_if = "BTreeMap::is_empty")]
    pub parts: BTreeMap<String, Part>,
}
impl Default for Model {
    fn default() -> Self {
        Model { src: String::new(), clip: 0, speed: 1.0, yaw: -35.0, pitch: 14.0, dist: 1.0, fov: 32.0, lyaw: -40.0, lpitch: 50.0,
            lpower: 1.0, amb: 1.0, mats: BTreeMap::new(), parts: BTreeMap::new() }
    }
}

fn is_false(b: &bool) -> bool { !*b }
fn is_zero(v: &f32) -> bool { *v == 0.0 }
fn yes() -> bool { true }
fn one() -> f32 { 1.0 }
fn bold() -> u16 { 600 }
fn clear() -> Ink { Ink(0, 0, 0, 0) }
fn is_clear(c: &Ink) -> bool { c.3 == 0 }

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Layer {
    pub id: u32,
    pub name: String,
    /// image, shape, text, draw or model
    #[serde(rename = "type")]
    pub kind: String,
    #[serde(default = "yes")]
    pub on: bool,
    pub x: f32,
    pub y: f32,
    #[serde(default = "one")]
    pub sx: f32,
    #[serde(default = "one")]
    pub sy: f32,
    #[serde(default)]
    pub r: f32,
    #[serde(default = "one")]
    pub o: f32,
    pub w: f32,
    pub h: f32,
    #[serde(default, skip_serializing_if = "String::is_empty")]
    pub src: String,
    /// pictures of a moving image: file and how long it shows (ms)
    #[serde(default, skip_serializing_if = "Vec::is_empty")]
    pub frames: Vec<(String, i32)>,
    /// rect, oval, star or line
    #[serde(default, skip_serializing_if = "String::is_empty")]
    pub shape: String,
    #[serde(default = "clear", skip_serializing_if = "is_clear")]
    pub fill: Ink,
    #[serde(default = "clear", skip_serializing_if = "is_clear")]
    pub line: Ink,
    #[serde(default, skip_serializing_if = "is_zero")]
    pub lw: f32,
    #[serde(default, skip_serializing_if = "is_zero")]
    pub round: f32,
    #[serde(default, skip_serializing_if = "String::is_empty")]
    pub text: String,
    #[serde(default, skip_serializing_if = "is_zero")]
    pub size: f32,
    #[serde(default = "bold")]
    pub weight: u16,
    /// text that follows the clock: a pattern such as HH:mm
    #[serde(default, skip_serializing_if = "String::is_empty")]
    pub live: String,
    #[serde(default, skip_serializing_if = "Vec::is_empty")]
    pub strokes: Vec<Stroke>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub model: Option<Model>,
    #[serde(default, skip_serializing_if = "BTreeMap::is_empty")]
    pub keys: BTreeMap<String, Vec<Key>>,
}

/// Where a layer is at one moment.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Place { pub x: f32, pub y: f32, pub sx: f32, pub sy: f32, pub r: f32, pub o: f32 }

impl Layer {
    pub fn new(id: u32, kind: &str, name: &str, x: f32, y: f32, w: f32, h: f32) -> Self {
        Layer { id, name: name.into(), kind: kind.into(), on: true, x, y, sx: 1.0, sy: 1.0, r: 0.0, o: 1.0, w, h, src: String::new(), frames: vec![],
            shape: String::new(), fill: clear(), line: clear(), lw: 0.0, round: 0.0, text: String::new(), size: 0.0, weight: 600, live: String::new(),
            strokes: vec![], model: None, keys: BTreeMap::new() }
    }

    /// The value without keyframes.
    pub fn base(&self, prop: &str) -> f32 {
        match prop {
            "x" => self.x, "y" => self.y, "sx" => self.sx, "sy" => self.sy, "r" => self.r, "o" => self.o,
            _ => {
                let Some(m) = &self.model else { return 0.0 };
                match prop {
                    "yaw" => m.yaw, "pitch" => m.pitch, "dist" => m.dist, "fov" => m.fov, "lyaw" => m.lyaw, "lpitch" => m.lpitch, "lpower" => m.lpower, "amb" => m.amb,
                    _ => {
                        let Some((name, f)) = prop.strip_prefix("p:").and_then(|s| s.rsplit_once(':')) else { return 0.0 };
                        let p = m.parts.get(name).cloned().unwrap_or_default();
                        match f { "tx" => p.tx, "ty" => p.ty, "tz" => p.tz, "rx" => p.rx, "ry" => p.ry, "rz" => p.rz, "s" => p.s, _ => 0.0 }
                    }
                }
            }
        }
    }

    fn set_base(&mut self, prop: &str, v: f32) {
        match prop {
            "x" => self.x = v, "y" => self.y = v, "sx" => self.sx = v, "sy" => self.sy = v, "r" => self.r = v, "o" => self.o = v,
            _ => {
                let Some(m) = &mut self.model else { return };
                match prop {
                    "yaw" => m.yaw = v, "pitch" => m.pitch = v, "dist" => m.dist = v, "fov" => m.fov = v,
                    "lyaw" => m.lyaw = v, "lpitch" => m.lpitch = v, "lpower" => m.lpower = v, "amb" => m.amb = v,
                    _ => {
                        let Some((name, f)) = prop.strip_prefix("p:").and_then(|s| s.rsplit_once(':')) else { return };
                        let p = m.parts.entry(name.into()).or_default();
                        match f { "tx" => p.tx = v, "ty" => p.ty = v, "tz" => p.tz = v, "rx" => p.rx = v, "ry" => p.ry = v, "rz" => p.rz = v, "s" => p.s = v, _ => {} }
                    }
                }
            }
        }
    }

    pub fn val(&self, prop: &str, t: i32) -> f32 {
        self.keys.get(prop).and_then(|k| at(k, t)).unwrap_or_else(|| self.base(prop))
    }

    pub fn place(&self, t: i32) -> Place {
        if self.keys.is_empty() { return Place { x: self.x, y: self.y, sx: self.sx, sy: self.sy, r: self.r, o: self.o }; }
        Place { x: self.val("x", t), y: self.val("y", t), sx: self.val("sx", t), sy: self.val("sy", t), r: self.val("r", t), o: self.val("o", t) }
    }

    /// Changes a value. While animating a keyframe is made at `t`; otherwise the whole movement shifts along.
    pub fn set(&mut self, prop: &str, t: i32, v: f32, animate: bool) {
        if animate {
            if !self.keys.contains_key(prop) && t > 0 { let b = self.base(prop); self.keys.insert(prop.into(), vec![Key(0, b, SMOOTH)]); }
            self.key(prop, t, v);
        } else if let Some(k) = self.keys.get_mut(prop) {
            let d = v - at(k, t).unwrap_or(v);
            for q in k.iter_mut() { q.1 += d; }
        } else { self.set_base(prop, v); }
    }

    pub fn key(&mut self, prop: &str, t: i32, v: f32) {
        let k = self.keys.entry(prop.into()).or_default();
        match k.binary_search_by_key(&t, |q| q.0) { Ok(i) => k[i].1 = v, Err(i) => { let e = if i > 0 { k[i - 1].2 } else { SMOOTH }; k.insert(i, Key(t, v, e)); } }
    }

    /// Every moment that has a keyframe, in order.
    pub fn moments(&self) -> Vec<i32> {
        let mut v: Vec<i32> = self.keys.values().flatten().map(|k| k.0).collect();
        v.sort_unstable(); v.dedup(); v
    }

    pub fn drop_moment(&mut self, t: i32) {
        let gone: Vec<(String, f32)> = self.keys.iter().filter(|(_, k)| k.len() == 1 && k[0].0 == t).map(|(p, k)| (p.clone(), k[0].1)).collect();
        for (p, v) in gone { self.keys.remove(&p); self.set_base(&p, v); }
        for k in self.keys.values_mut() { k.retain(|q| q.0 != t); }
    }

    pub fn move_moment(&mut self, from: i32, to: i32) {
        if from == to { return; }
        for k in self.keys.values_mut() {
            if let Ok(i) = k.binary_search_by_key(&from, |q| q.0) { let mut q = k.remove(i); q.0 = to; match k.binary_search_by_key(&to, |q| q.0) { Ok(j) => k[j] = q, Err(j) => k.insert(j, q) } }
        }
    }

    pub fn ease_at(&self, t: i32) -> u8 { self.keys.values().flatten().find(|k| k.0 == t).map_or(SMOOTH, |k| k.2) }
    pub fn set_ease(&mut self, t: i32, e: u8) { for k in self.keys.values_mut() { for q in k.iter_mut() { if q.0 == t { q.2 = e; } } } }

    pub fn moves(&self) -> bool {
        self.on && (self.keys.values().any(|k| k.len() > 1) || self.frames.len() > 1 || self.model.as_ref().is_some_and(|m| m.clip >= 0 && m.speed != 0.0))
    }

    /// Which picture of a moving image shows at `t` (it keeps its own rhythm).
    pub fn frame(&self, t: i64) -> usize {
        let all: i64 = self.frames.iter().map(|f| f.1.max(10) as i64).sum();
        if all == 0 { return 0; }
        let mut left = t.rem_euclid(all);
        for (i, f) in self.frames.iter().enumerate() { left -= f.1.max(10) as i64; if left < 0 { return i; } }
        0
    }
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Doc {
    pub v: u32,
    pub name: String,
    /// paper, widget or icon
    pub kind: String,
    pub w: f32,
    pub h: f32,
    pub dur: i32,
    /// loop, swing (there and back) or once
    #[serde(rename = "loop", default)]
    pub looping: String,
    /// one or two colours; clear = see-through
    pub bg: Vec<Ink>,
    #[serde(default)]
    pub layers: Vec<Layer>,
}

impl Doc {
    pub fn new(name: &str, kind: &str, w: f32, h: f32) -> Self {
        Doc { v: 1, name: name.into(), kind: kind.into(), w, h, dur: 4000, looping: "loop".into(), bg: vec![Ink::rgb(0xffffff)], layers: vec![] }
    }
    pub fn parse(s: &str) -> Result<Self, String> {
        let mut d: Doc = serde_json::from_str(s).map_err(|e| e.to_string())?;
        if d.v > 1 { return Err("made by a newer version".into()); }
        d.dur = d.dur.clamp(200, 600_000);
        for l in &mut d.layers { for k in l.keys.values_mut() { k.sort_by_key(|q| q.0); } l.keys.retain(|_, k| !k.is_empty()); }
        Ok(d)
    }
    pub fn text(&self) -> String { serde_json::to_string(self).unwrap_or_default() }
    pub fn next_id(&self) -> u32 { self.layers.iter().map(|l| l.id).max().unwrap_or(0) + 1 }
    pub fn moves(&self) -> bool { self.layers.iter().any(Layer::moves) }

    /// The moment on the timeline after `ms` of playing.
    pub fn wrap(&self, ms: i64) -> i32 {
        let d = self.dur.max(1) as i64;
        (match self.looping.as_str() { "once" => ms.clamp(0, d), "swing" => { let m = ms.rem_euclid(d * 2); if m > d { d * 2 - m } else { m } } _ => ms.rem_euclid(d) }) as i32
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn same_answers_as_kotlin() {
        let v: serde_json::Value = serde_json::from_str(include_str!("../../../scenes/check-time.json")).unwrap();
        let d = Doc::parse(&v["doc"].to_string()).unwrap();
        for c in v["wrap"].as_array().unwrap() {
            let mut d = d.clone(); d.looping = c[0].as_str().unwrap().into();
            assert_eq!(d.wrap(c[1].as_i64().unwrap()), c[2].as_i64().unwrap() as i32, "{c}");
        }
        for c in v["values"].as_array().unwrap() {
            let l = &d.layers[c[0].as_u64().unwrap() as usize];
            let got = l.val(c[1].as_str().unwrap(), c[2].as_i64().unwrap() as i32);
            assert!((got - c[3].as_f64().unwrap() as f32).abs() < 1e-3, "{c} gave {got}");
        }
        for c in v["frames"].as_array().unwrap() { assert_eq!(d.layers[c[0].as_u64().unwrap() as usize].frame(c[1].as_i64().unwrap()), c[2].as_u64().unwrap() as usize, "{c}"); }
        assert_eq!(Doc::parse(&d.text()).unwrap(), d);
    }

    #[test]
    fn keys_follow_the_hand() {
        let mut l = Layer::new(1, "shape", "a", 100.0, 50.0, 10.0, 10.0);
        l.set("x", 0, 110.0, false); assert_eq!(l.x, 110.0);
        l.set("x", 1000, 210.0, true);                       // the start is kept by itself
        assert_eq!((l.val("x", 0), l.val("x", 1000), l.val("x", 500)), (110.0, 210.0, 160.0));
        l.set("x", 1000, 220.0, false);                      // not animating: everything shifts
        assert_eq!((l.val("x", 0), l.val("x", 1000)), (120.0, 220.0));
        l.move_moment(1000, 500); assert_eq!(l.moments(), [0, 500]);
        l.drop_moment(0); l.drop_moment(500); assert!(l.keys.is_empty()); assert_eq!(l.x, 220.0);
    }
}
