//! The project file: layers, keyframes and how a value is read at a moment in time.

use serde::{Deserialize, Deserializer, Serialize, Serializer, de::Error as _, ser::SerializeSeq};
use std::{borrow::Cow, collections::BTreeMap};

/// How a value moves on from one keyframe to the next.
#[derive(Clone, Copy, Debug, PartialEq, Default)]
pub enum Ease {
    Even,
    #[default]
    Smooth,
    Hold,
    /// two handles, as in CSS and most drawing programs
    Curve([f32; 4]),
    Bounce,
    Spring,
}

impl Ease {
    pub const START: Ease = Ease::Curve([0.42, 0.0, 1.0, 1.0]);
    pub const END: Ease = Ease::Curve([0.0, 0.0, 0.58, 1.0]);
    pub const OVER: Ease = Ease::Curve([0.34, 1.56, 0.64, 1.0]);

    pub fn at(self, f: f32) -> f32 {
        match self {
            Ease::Even => f,
            Ease::Smooth => f * f * (3.0 - 2.0 * f),
            Ease::Hold => 0.0,
            Ease::Curve([x1, y1, x2, y2]) => {
                let c = |a: f32, b: f32, s: f32| ((1.0 - 3.0 * b + 3.0 * a) * s + (3.0 * b - 6.0 * a)) * s * s + 3.0 * a * s;
                // the curve gives time and value for a place on it: look for the place where the time is f
                let (mut lo, mut hi) = (0.0f32, 1.0f32);
                for _ in 0..22 {
                    let m = (lo + hi) / 2.0;
                    if c(x1, x2, m) < f { lo = m } else { hi = m }
                }
                c(y1, y2, (lo + hi) / 2.0)
            }
            Ease::Bounce => {
                let (n, d) = (7.5625f32, 2.75f32);
                let g = |x: f32, a: f32, b: f32| n * (x - a / d).powi(2) + b;
                if f < 1.0 / d {
                    n * f * f
                } else if f < 2.0 / d {
                    g(f, 1.5, 0.75)
                } else if f < 2.5 / d {
                    g(f, 2.25, 0.9375)
                } else {
                    g(f, 2.625, 0.984375)
                }
            }
            Ease::Spring => 1.0 - (-6.0 * f).exp() * (f * 13.0).cos() * (1.0 - f),
        }
    }
    fn code(self) -> u8 {
        match self {
            Ease::Even => 0,
            Ease::Smooth => 1,
            Ease::Hold => 2,
            Ease::Curve(_) => 3,
            Ease::Bounce => 4,
            Ease::Spring => 5,
        }
    }
}

/// One keyframe: time in milliseconds, value, and how it moves on to the next one. In the file: [time, value, kind of movement, the curve's four numbers].
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Key(pub i32, pub f32, pub Ease);

impl Serialize for Key {
    fn serialize<S: Serializer>(&self, s: S) -> Result<S::Ok, S::Error> {
        let mut q = s.serialize_seq(None)?;
        q.serialize_element(&self.0)?;
        q.serialize_element(&self.1)?;
        q.serialize_element(&self.2.code())?;
        if let Ease::Curve(c) = self.2 {
            for v in c {
                q.serialize_element(&v)?;
            }
        }
        q.end()
    }
}
impl<'de> Deserialize<'de> for Key {
    fn deserialize<D: Deserializer<'de>>(d: D) -> Result<Self, D::Error> {
        let v = Vec::<f64>::deserialize(d)?;
        if v.len() < 2 || v.len() > 16 {
            return Err(D::Error::custom("not a keyframe"));
        }
        let f = |i: usize| v.get(i).copied().unwrap_or(0.0) as f32;
        let e = match f(2) as u8 {
            0 => Ease::Even,
            2 => Ease::Hold,
            3 => Ease::Curve([f(3).clamp(0.0, 1.0), f(4).clamp(-3.0, 4.0), f(5).clamp(0.0, 1.0), f(6).clamp(-3.0, 4.0)]),
            4 => Ease::Bounce,
            5 => Ease::Spring,
            _ => Ease::Smooth,
        };
        Ok(Key(v[0] as i32, v[1] as f32, e))
    }
}

pub fn at(keys: &[Key], t: i32) -> Option<f32> {
    let first = keys.first()?;
    if t <= first.0 {
        return Some(first.1);
    }
    let i = keys.partition_point(|k| k.0 <= t);
    let a = keys[i - 1];
    let Some(b) = keys.get(i) else { return Some(a.1) };
    Some(a.1 + (b.1 - a.1) * a.2.at((t - a.0) as f32 / (b.0 - a.0).max(1) as f32))
}

#[derive(Clone, Copy, PartialEq, Eq, Debug, Default, Hash)]
pub struct Ink(pub u8, pub u8, pub u8, pub u8);

impl Ink {
    pub const WHITE: Ink = Ink::rgb(0xffffff);
    pub const CLEAR: Ink = Ink(0, 0, 0, 0);
    pub const fn rgb(v: u32) -> Self {
        Ink((v >> 16) as u8, (v >> 8) as u8, v as u8, 255)
    }
    pub fn hex(self) -> String {
        format!("#{:02X}{:02X}{:02X}{:02X}", self.3, self.0, self.1, self.2)
    }
    pub fn parse(s: &str) -> Option<Self> {
        let h = s.strip_prefix('#')?;
        let v = u32::from_str_radix(h, 16).ok()?;
        Some(match h.len() {
            6 => Ink::rgb(v),
            8 => Ink((v >> 16) as u8, (v >> 8) as u8, v as u8, (v >> 24) as u8),
            _ => return None,
        })
    }
    pub fn mix(self, b: Ink, f: f32) -> Ink {
        let m = |a: u8, b: u8| (a as f32 + (b as f32 - a as f32) * f).round().clamp(0.0, 255.0) as u8;
        Ink(m(self.0, b.0), m(self.1, b.1), m(self.2, b.2), m(self.3, b.3))
    }
    pub fn part(self, i: usize) -> f32 {
        [self.0, self.1, self.2, self.3][i] as f32
    }
    pub fn set_part(&mut self, i: usize, v: f32) {
        *[&mut self.0, &mut self.1, &mut self.2, &mut self.3][i] = v.round().clamp(0.0, 255.0) as u8;
    }
    /// How bright it looks, 0..1.
    pub fn light(self) -> f32 {
        (self.0 as f32 * 0.3 + self.1 as f32 * 0.59 + self.2 as f32 * 0.11) / 255.0
    }
}
impl Serialize for Ink {
    fn serialize<S: Serializer>(&self, s: S) -> Result<S::Ok, S::Error> {
        s.serialize_str(&self.hex())
    }
}
impl<'de> Deserialize<'de> for Ink {
    fn deserialize<D: Deserializer<'de>>(d: D) -> Result<Self, D::Error> {
        let s = Cow::<str>::deserialize(d)?;
        Ink::parse(&s).ok_or_else(|| D::Error::custom("not a colour"))
    }
}

fn plain<T: Default + PartialEq>(v: &T) -> bool {
    *v == T::default()
}
fn is_one(v: &f32) -> bool {
    *v == 1.0
}
fn is_half(v: &f32) -> bool {
    *v == 0.5
}
fn is_yes(v: &bool) -> bool {
    *v
}

/// One line of the brush, or an area filled with colour.
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize, Default)]
#[serde(default)]
pub struct Stroke {
    pub c: Ink,
    pub w: f32,
    /// rubs out
    #[serde(skip_serializing_if = "plain")]
    pub e: bool,
    /// kind of brush: "" pen, pencil, marker, air, ink, pixel, chalk; area = filled
    #[serde(skip_serializing_if = "String::is_empty")]
    pub b: String,
    /// x, y, x, y … in page units
    pub p: Vec<f32>,
    /// for an area: where each further ring begins (number of the point)
    #[serde(skip_serializing_if = "Vec::is_empty")]
    pub rings: Vec<u32>,
}

/// One drawing of a film drawn by hand: shown from `t` until the next one.
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize, Default)]
#[serde(default)]
pub struct Cel {
    pub t: i32,
    pub strokes: Vec<Stroke>,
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
    /// light it gives off by itself
    #[serde(skip_serializing_if = "Option::is_none")]
    pub e: Option<Ink>,
    /// picture in assets/ that lies on it
    #[serde(skip_serializing_if = "Option::is_none")]
    pub t: Option<String>,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Part {
    pub on: bool,
    pub tx: f32,
    pub ty: f32,
    pub tz: f32,
    pub rx: f32,
    pub ry: f32,
    pub rz: f32,
    pub s: f32,
}
impl Default for Part {
    fn default() -> Self {
        Part { on: true, tx: 0.0, ty: 0.0, tz: 0.0, rx: 0.0, ry: 0.0, rz: 0.0, s: 1.0 }
    }
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Model {
    pub src: String,
    /// which pose plays; -1 = none
    pub clip: i32,
    pub speed: f32,
    pub yaw: f32,
    pub pitch: f32,
    pub dist: f32,
    pub fov: f32,
    pub lyaw: f32,
    pub lpitch: f32,
    pub lpower: f32,
    pub amb: f32,
    /// where the camera looks, in hundredths of the model's size beside its middle
    #[serde(skip_serializing_if = "plain")]
    pub ex: f32,
    #[serde(skip_serializing_if = "plain")]
    pub ey: f32,
    /// colour of the light
    #[serde(skip_serializing_if = "Option::is_none")]
    pub lc: Option<Ink>,
    /// how dark the shadow on the ground is, 0..1
    #[serde(skip_serializing_if = "plain")]
    pub shade: f32,
    #[serde(skip_serializing_if = "BTreeMap::is_empty")]
    pub mats: BTreeMap<String, Paint>,
    #[serde(skip_serializing_if = "BTreeMap::is_empty")]
    pub parts: BTreeMap<String, Part>,
    /// shape keys: name and how much, 0..1
    #[serde(skip_serializing_if = "BTreeMap::is_empty")]
    pub shapes: BTreeMap<String, f32>,
}
impl Default for Model {
    fn default() -> Self {
        Model {
            src: String::new(),
            clip: 0,
            speed: 1.0,
            yaw: -35.0,
            pitch: 14.0,
            dist: 1.0,
            fov: 32.0,
            lyaw: -40.0,
            lpitch: 50.0,
            lpower: 1.0,
            amb: 1.0,
            ex: 0.0,
            ey: 0.0,
            lc: None,
            shade: 0.0,
            mats: BTreeMap::new(),
            parts: BTreeMap::new(),
            shapes: BTreeMap::new(),
        }
    }
}

/// A soft copy of the layer behind it.
#[derive(Clone, Copy, Debug, PartialEq, Serialize, Deserialize, Default)]
#[serde(default)]
pub struct Shadow {
    pub x: f32,
    pub y: f32,
    pub b: f32,
    pub c: Ink,
}

/// A value that follows something alive: `src` gives 0..1, which is spread from `a` to `b`.
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize, Default)]
#[serde(default)]
pub struct Bind {
    pub src: String,
    pub a: f32,
    pub b: f32,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Layer {
    pub id: u32,
    pub name: String,
    /// image, shape, text, draw, model, clip, lottie, svg, scene, month, dots (of a year, month, week or day) or moon
    #[serde(rename = "type")]
    pub kind: String,
    #[serde(skip_serializing_if = "is_yes")]
    pub on: bool,
    /// cannot be moved by accident
    #[serde(skip_serializing_if = "plain")]
    pub lock: bool,
    /// layers with the same number move together; 0 = alone
    #[serde(skip_serializing_if = "plain")]
    pub band: u32,
    pub x: f32,
    pub y: f32,
    #[serde(skip_serializing_if = "is_one")]
    pub sx: f32,
    #[serde(skip_serializing_if = "is_one")]
    pub sy: f32,
    #[serde(skip_serializing_if = "plain")]
    pub r: f32,
    #[serde(skip_serializing_if = "is_one")]
    pub o: f32,
    pub w: f32,
    pub h: f32,
    /// the point of the box that lies at x, y and that it turns around
    #[serde(skip_serializing_if = "is_half")]
    pub ax: f32,
    #[serde(skip_serializing_if = "is_half")]
    pub ay: f32,
    /// how it is mixed with what lies behind: "" normal, multiply, screen …
    #[serde(skip_serializing_if = "String::is_empty")]
    pub blend: String,
    /// only to be seen where the layer below is
    #[serde(skip_serializing_if = "plain")]
    pub mask: bool,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub shadow: Option<Shadow>,
    #[serde(skip_serializing_if = "plain")]
    pub blur: f32,
    #[serde(skip_serializing_if = "String::is_empty")]
    pub src: String,
    /// which part of the picture fills the box: middle x, y (0..1) and how much closer than needed
    #[serde(skip_serializing_if = "Option::is_none")]
    pub crop: Option<[f32; 3]>,
    /// pictures of a moving image: file and how long it shows (ms)
    #[serde(skip_serializing_if = "Vec::is_empty")]
    pub frames: Vec<(String, i32)>,
    /// for clips: how long the file is, and which part of it plays (ms)
    #[serde(skip_serializing_if = "plain")]
    pub len: i32,
    #[serde(skip_serializing_if = "plain")]
    pub from: i32,
    #[serde(skip_serializing_if = "plain")]
    pub to: i32,
    #[serde(skip_serializing_if = "is_one")]
    pub speed: f32,
    /// rect, oval, star, poly, heart, drop, line, ring, path, glyph (`d` = its name); for a scene its name
    #[serde(skip_serializing_if = "String::is_empty")]
    pub shape: String,
    /// for a path: the outline as in SVG, 0..1 across the box; for a scene the weather
    #[serde(skip_serializing_if = "String::is_empty")]
    pub d: String,
    /// for a path: what lies inside is told by the way the outline winds, not by how often it is crossed
    #[serde(skip_serializing_if = "plain")]
    pub wind: bool,
    #[serde(skip_serializing_if = "plain")]
    pub sides: u8,
    /// for stars and rings: the inner size, 0..1
    #[serde(skip_serializing_if = "plain")]
    pub inner: f32,
    #[serde(skip_serializing_if = "plain")]
    pub fill: Ink,
    /// a second colour makes a fade
    #[serde(skip_serializing_if = "plain")]
    pub fill2: Ink,
    /// direction of the fade in degrees; "round" = from the middle outwards
    #[serde(skip_serializing_if = "plain")]
    pub ga: f32,
    #[serde(skip_serializing_if = "plain")]
    pub round_fade: bool,
    #[serde(skip_serializing_if = "plain")]
    pub line: Ink,
    #[serde(skip_serializing_if = "plain")]
    pub lw: f32,
    #[serde(skip_serializing_if = "Vec::is_empty")]
    pub dash: Vec<f32>,
    /// the part of the outline that is drawn, 0..1
    #[serde(skip_serializing_if = "plain")]
    pub t0: f32,
    #[serde(skip_serializing_if = "is_one")]
    pub t1: f32,
    #[serde(skip_serializing_if = "plain")]
    pub round: f32,
    #[serde(skip_serializing_if = "String::is_empty")]
    pub text: String,
    #[serde(skip_serializing_if = "plain")]
    pub size: f32,
    pub weight: u16,
    /// "" = Anuphan, otherwise the name of one of our own or of the user's fonts
    #[serde(skip_serializing_if = "String::is_empty")]
    pub font: String,
    /// "" middle, left or right
    #[serde(skip_serializing_if = "String::is_empty")]
    pub align: String,
    /// more room between letters (hundredths of the size) and between lines (1 = as the font wants)
    #[serde(skip_serializing_if = "plain")]
    pub space: f32,
    #[serde(skip_serializing_if = "is_one")]
    pub lead: f32,
    /// "" the box follows the words; cut = one line in the box, lines = as many as fit
    #[serde(skip_serializing_if = "String::is_empty")]
    pub wrap: String,
    /// words that follow the clock or something else alive: HH:mm, or a sentence with {…} in it
    #[serde(skip_serializing_if = "String::is_empty")]
    pub live: String,
    #[serde(skip_serializing_if = "Vec::is_empty")]
    pub strokes: Vec<Stroke>,
    #[serde(skip_serializing_if = "Vec::is_empty")]
    pub cels: Vec<Cel>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub model: Option<Model>,
    /// what a tap on it does in a widget
    #[serde(skip_serializing_if = "String::is_empty")]
    pub tap: String,
    #[serde(skip_serializing_if = "BTreeMap::is_empty")]
    pub bind: BTreeMap<String, Bind>,
    #[serde(skip_serializing_if = "BTreeMap::is_empty")]
    pub keys: BTreeMap<String, Vec<Key>>,
}

impl Default for Layer {
    fn default() -> Self {
        Layer {
            id: 0,
            name: String::new(),
            kind: String::new(),
            on: true,
            lock: false,
            band: 0,
            x: 0.0,
            y: 0.0,
            sx: 1.0,
            sy: 1.0,
            r: 0.0,
            o: 1.0,
            w: 1.0,
            h: 1.0,
            ax: 0.5,
            ay: 0.5,
            blend: String::new(),
            mask: false,
            shadow: None,
            blur: 0.0,
            src: String::new(),
            crop: None,
            frames: vec![],
            len: 0,
            from: 0,
            to: 0,
            speed: 1.0,
            shape: String::new(),
            d: String::new(),
            wind: false,
            sides: 0,
            inner: 0.0,
            fill: Ink::CLEAR,
            fill2: Ink::CLEAR,
            ga: 0.0,
            round_fade: false,
            line: Ink::CLEAR,
            lw: 0.0,
            dash: vec![],
            t0: 0.0,
            t1: 1.0,
            round: 0.0,
            text: String::new(),
            size: 0.0,
            weight: 600,
            font: String::new(),
            align: String::new(),
            space: 0.0,
            lead: 1.0,
            wrap: String::new(),
            live: String::new(),
            strokes: vec![],
            cels: vec![],
            model: None,
            tap: String::new(),
            bind: BTreeMap::new(),
            keys: BTreeMap::new(),
        }
    }
}

/// Where a layer is at one moment.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Place {
    pub x: f32,
    pub y: f32,
    pub sx: f32,
    pub sy: f32,
    pub r: f32,
    pub o: f32,
    pub ax: f32,
    pub ay: f32,
}

/// Values that change how the layer's own picture looks, not only where it is.
pub const LOOKS: [&str; 17] = ["w", "h", "round", "lw", "size", "t0", "t1", "blur", "inner", "cr", "cg", "cb", "ca", "lr", "lg", "lb", "la"];

fn part_of<'a>(p: &'a mut Part, f: &str) -> Option<&'a mut f32> {
    Some(match f {
        "tx" => &mut p.tx,
        "ty" => &mut p.ty,
        "tz" => &mut p.tz,
        "rx" => &mut p.rx,
        "ry" => &mut p.ry,
        "rz" => &mut p.rz,
        "s" => &mut p.s,
        _ => return None,
    })
}

impl Layer {
    pub fn new(id: u32, kind: &str, name: &str, x: f32, y: f32, w: f32, h: f32) -> Self {
        Layer { id, name: name.into(), kind: kind.into(), x, y, w, h, ..Default::default() }
    }

    fn slot(&mut self, prop: &str) -> Option<&mut f32> {
        Some(match prop {
            "x" => &mut self.x,
            "y" => &mut self.y,
            "sx" => &mut self.sx,
            "sy" => &mut self.sy,
            "r" => &mut self.r,
            "o" => &mut self.o,
            "w" => &mut self.w,
            "h" => &mut self.h,
            "round" => &mut self.round,
            "lw" => &mut self.lw,
            "size" => &mut self.size,
            "t0" => &mut self.t0,
            "t1" => &mut self.t1,
            "blur" => &mut self.blur,
            "inner" => &mut self.inner,
            _ => {
                let m = self.model.as_mut()?;
                match prop {
                    "yaw" => &mut m.yaw,
                    "pitch" => &mut m.pitch,
                    "dist" => &mut m.dist,
                    "fov" => &mut m.fov,
                    "lyaw" => &mut m.lyaw,
                    "lpitch" => &mut m.lpitch,
                    "lpower" => &mut m.lpower,
                    "amb" => &mut m.amb,
                    "ex" => &mut m.ex,
                    "ey" => &mut m.ey,
                    "shade" => &mut m.shade,
                    _ => {
                        if let Some(n) = prop.strip_prefix("s:") {
                            return Some(m.shapes.entry(n.into()).or_default());
                        }
                        let (name, f) = prop.strip_prefix("p:")?.rsplit_once(':')?;
                        return part_of(m.parts.entry(name.into()).or_default(), f);
                    }
                }
            }
        })
    }

    /// The value without keyframes.
    pub fn base(&self, prop: &str) -> f32 {
        if let Some((f, i)) = colour_part(prop) {
            return if f { self.fill.part(i) } else { self.line.part(i) };
        }
        match prop {
            "x" => self.x,
            "y" => self.y,
            "sx" => self.sx,
            "sy" => self.sy,
            "r" => self.r,
            "o" => self.o,
            "w" => self.w,
            "h" => self.h,
            "round" => self.round,
            "lw" => self.lw,
            "size" => self.size,
            "t0" => self.t0,
            "t1" => self.t1,
            "blur" => self.blur,
            "inner" => self.inner,
            _ => {
                let Some(m) = &self.model else { return 0.0 };
                match prop {
                    "yaw" => m.yaw,
                    "pitch" => m.pitch,
                    "dist" => m.dist,
                    "fov" => m.fov,
                    "lyaw" => m.lyaw,
                    "lpitch" => m.lpitch,
                    "lpower" => m.lpower,
                    "amb" => m.amb,
                    "ex" => m.ex,
                    "ey" => m.ey,
                    "shade" => m.shade,
                    _ => {
                        if let Some(n) = prop.strip_prefix("s:") {
                            return m.shapes.get(n).copied().unwrap_or(0.0);
                        }
                        let Some((name, f)) = prop.strip_prefix("p:").and_then(|s| s.rsplit_once(':')) else { return 0.0 };
                        let mut p = m.parts.get(name).cloned().unwrap_or_default();
                        part_of(&mut p, f).map_or(0.0, |v| *v)
                    }
                }
            }
        }
    }

    pub fn set_base(&mut self, prop: &str, v: f32) {
        if let Some((f, i)) = colour_part(prop) {
            if f { self.fill.set_part(i, v) } else { self.line.set_part(i, v) }
        } else if let Some(s) = self.slot(prop) {
            *s = v;
        }
    }

    pub fn val(&self, prop: &str, t: i32) -> f32 {
        self.keys.get(prop).and_then(|k| at(k, t)).unwrap_or_else(|| self.base(prop))
    }

    pub fn place(&self, t: i32) -> Place {
        let v = |p: &str, b: f32| if self.keys.is_empty() { b } else { self.keys.get(p).and_then(|k| at(k, t)).unwrap_or(b) };
        Place { x: v("x", self.x), y: v("y", self.y), sx: v("sx", self.sx), sy: v("sy", self.sy), r: v("r", self.r), o: v("o", self.o), ax: self.ax, ay: self.ay }
    }

    /// The layer with everything that changes its own picture as it is at `t`.
    pub fn look(&self, t: i32) -> Cow<'_, Layer> {
        if self.keys.is_empty() || !LOOKS.iter().any(|p| self.keys.contains_key(*p)) {
            return Cow::Borrowed(self);
        }
        let mut l = self.clone();
        for p in LOOKS {
            if let Some(v) = self.keys.get(p).and_then(|k| at(k, t)) {
                l.set_base(p, v);
            }
        }
        Cow::Owned(l)
    }

    /// Which drawing of a hand-drawn film shows at `t`.
    pub fn cel(&self, t: i32) -> usize {
        let all = self.film_ms();
        let t = if all > 0 { t.rem_euclid(all) } else { t };
        self.cels.partition_point(|c| c.t <= t).saturating_sub(1)
    }
    /// How long each of the hand-drawn pictures shows.
    pub fn beat(&self) -> i32 {
        self.cels.windows(2).map(|c| c[1].t - c[0].t).min().unwrap_or(150).max(20)
    }
    /// After how many ms a hand-drawn film begins again; 0 for a single picture.
    pub fn film_ms(&self) -> i32 {
        if self.cels.len() < 2 { 0 } else { self.cels.last().unwrap().t + self.beat() }
    }

    pub fn ink(&self, fill: bool, t: i32) -> Ink {
        let mut c = if fill { self.fill } else { self.line };
        for (i, p) in (if fill { ["cr", "cg", "cb", "ca"] } else { ["lr", "lg", "lb", "la"] }).into_iter().enumerate() {
            if let Some(v) = self.keys.get(p).and_then(|k| at(k, t)) {
                c.set_part(i, v);
            }
        }
        c
    }
    pub fn set_ink(&mut self, fill: bool, t: i32, c: Ink, animate: bool) {
        for (i, p) in (if fill { ["cr", "cg", "cb", "ca"] } else { ["lr", "lg", "lb", "la"] }).into_iter().enumerate() {
            if animate {
                self.set(p, t, c.part(i), true);
            } else if self.keys.contains_key(p) {
                // the colour of this moment becomes the one of the nearest keyframe
                if let Some(k) = self.keys.get_mut(p).and_then(|k| k.iter_mut().min_by_key(|k| (k.0 - t).abs())) {
                    k.1 = c.part(i);
                }
            } else {
                self.set_base(p, c.part(i));
            }
        }
    }

    /// Changes a value. While animating a keyframe is made at `t`; otherwise the whole movement shifts along.
    pub fn set(&mut self, prop: &str, t: i32, v: f32, animate: bool) {
        if animate {
            if !self.keys.contains_key(prop) && t > 0 {
                let b = self.base(prop);
                self.keys.insert(prop.into(), vec![Key(0, b, Ease::Smooth)]);
            }
            self.key(prop, t, v);
        } else if let Some(k) = self.keys.get_mut(prop) {
            let d = v - at(k, t).unwrap_or(v);
            for q in k.iter_mut() {
                q.1 += d;
            }
            // where it rests goes along, for the day the keyframes are taken away
            self.set_base(prop, self.base(prop) + d);
        } else {
            self.set_base(prop, v);
        }
    }

    pub fn key(&mut self, prop: &str, t: i32, v: f32) {
        let k = self.keys.entry(prop.into()).or_default();
        match k.binary_search_by_key(&t, |q| q.0) {
            Ok(i) => k[i].1 = v,
            Err(i) => {
                let e = if i > 0 { k[i - 1].2 } else { Ease::Smooth };
                k.insert(i, Key(t, v, e));
            }
        }
    }

    /// Every moment that has a keyframe or a drawing of its own, in order.
    pub fn moments(&self) -> Vec<i32> {
        let mut v: Vec<i32> = self.keys.values().flatten().map(|k| k.0).chain(self.cels.iter().map(|c| c.t)).collect();
        v.sort_unstable();
        v.dedup();
        v
    }

    pub fn drop_moment(&mut self, t: i32) {
        let gone: Vec<(String, f32)> = self.keys.iter().filter(|(_, k)| k.len() == 1 && k[0].0 == t).map(|(p, k)| (p.clone(), k[0].1)).collect();
        for (p, v) in gone {
            self.keys.remove(&p);
            self.set_base(&p, v);
        }
        for k in self.keys.values_mut() {
            k.retain(|q| q.0 != t);
        }
        if self.cels.len() > 1 {
            self.cels.retain(|c| c.t != t);
        }
    }

    pub fn move_moment(&mut self, from: i32, to: i32) {
        if from == to {
            return;
        }
        for k in self.keys.values_mut() {
            if let Ok(i) = k.binary_search_by_key(&from, |q| q.0) {
                let mut q = k.remove(i);
                q.0 = to;
                match k.binary_search_by_key(&to, |q| q.0) {
                    Ok(j) => k[j] = q,
                    Err(j) => k.insert(j, q),
                }
            }
        }
        for c in &mut self.cels {
            if c.t == from {
                c.t = to;
            }
        }
        self.cels.sort_by_key(|c| c.t);
    }

    pub fn ease_at(&self, t: i32) -> Ease {
        self.keys.values().flatten().find(|k| k.0 == t).map_or(Ease::Smooth, |k| k.2)
    }
    pub fn set_ease(&mut self, t: i32, e: Ease) {
        for q in self.keys.values_mut().flatten() {
            if q.0 == t {
                q.2 = e;
            }
        }
    }

    /// Something in it goes on by itself while the project plays.
    pub fn moves(&self) -> bool {
        self.on
            && (self.keys.values().any(|k| k.len() > 1)
                || self.frames.len() > 1
                || self.cels.len() > 1
                || matches!(self.kind.as_str(), "clip" | "lottie" | "scene") && self.speed != 0.0
                || self.model.as_ref().is_some_and(|m| m.clip >= 0 && m.speed != 0.0))
    }
    /// It shows something that changes with the world outside.
    pub fn lives(&self) -> bool {
        self.on && (!self.live.is_empty() || !self.bind.is_empty() || matches!(self.kind.as_str(), "month" | "scene" | "dots" | "moon") || self.src.starts_with("live:"))
    }

    /// Moves the point that it turns and grows around to `ax`, `ay` of its box. As it is at `t`, nothing moves on the page.
    pub fn recentre(&mut self, ax: f32, ay: f32, t: i32) {
        let q = self.place(t);
        let (dx, dy) = ((ax - q.ax) * self.val("w", t) * q.sx, (ay - q.ay) * self.val("h", t) * q.sy);
        let (s, c) = q.r.to_radians().sin_cos();
        self.shift(dx * c - dy * s, dx * s + dy * c);
        (self.ax, self.ay) = (ax, ay);
    }
    /// The whole way of the layer moves by so much.
    pub fn shift(&mut self, dx: f32, dy: f32) {
        for (p, d) in [("x", dx), ("y", dy)] {
            self.set_base(p, self.base(p) + d);
            self.keys.get_mut(p).into_iter().flatten().for_each(|k| k.1 += d);
        }
    }
    /// The box of a drawing becomes this part of it, in its own units. Nothing moves on the page.
    pub fn rebox(&mut self, l: f32, t: f32, r: f32, b: f32) {
        (self.ax, self.ay) = ((self.ax * self.w - l) / (r - l), (self.ay * self.h - t) / (b - t));
        (self.w, self.h) = (r - l, b - t);
        for s in self.strokes.iter_mut().chain(self.cels.iter_mut().flat_map(|c| &mut c.strokes)) {
            for q in s.p.as_chunks_mut::<2>().0 {
                q[0] -= l;
                q[1] -= t;
            }
        }
    }
    /// The strokes that show at `t`.
    pub fn sheet(&mut self, t: i32) -> &mut Vec<Stroke> {
        let n = self.cel(t);
        if self.cels.is_empty() { &mut self.strokes } else { &mut self.cels[n].strokes }
    }
    /// Puts `new` where the part `b` (left, top, right, bottom, 0..1) of this layer is, so that it goes along the same way.
    pub fn piece(&self, new: Layer, b: [f32; 4]) -> Layer {
        let (w, h) = ((b[2] - b[0]).max(1e-5), (b[3] - b[1]).max(1e-5));
        let keys = self.keys.iter().filter(|(p, _)| matches!(p.as_str(), "x" | "y" | "sx" | "sy" | "r" | "o")).map(|(p, k)| (p.clone(), k.clone())).collect();
        Layer {
            x: self.x,
            y: self.y,
            sx: self.sx,
            sy: self.sy,
            r: self.r,
            o: self.o * new.o,
            w: self.w * w,
            h: self.h * h,
            ax: (self.ax - b[0]) / w,
            ay: (self.ay - b[1]) / h,
            band: self.band,
            tap: self.tap.clone(),
            keys,
            ..new
        }
    }

    /// After how many ms a moving picture begins again.
    pub fn round_ms(&self) -> Option<i32> {
        let ms = match self.kind.as_str() {
            "lottie" | "clip" if self.speed > 0.0 => (self.len as f32 / self.speed) as i32,
            "draw" => self.film_ms(),
            _ => self.frames.iter().map(|f| f.1.max(10)).sum(),
        };
        (ms > 0).then_some(ms)
    }
    /// Which picture of a moving image shows at `t` (it keeps its own rhythm).
    pub fn frame(&self, t: i64) -> usize {
        let all: i64 = self.frames.iter().map(|f| f.1.max(10) as i64).sum();
        if all == 0 {
            return 0;
        }
        let mut left = t.rem_euclid(all);
        for (i, f) in self.frames.iter().enumerate() {
            left -= f.1.max(10) as i64;
            if left < 0 {
                return i;
            }
        }
        0
    }

    /// Which part of a picture of this size is to be seen in the box: left, top, right, bottom, 0..1.
    pub fn cut(&self, w: f32, h: f32) -> [f32; 4] {
        let Some([x, y, z]) = self.crop else { return [0.0, 0.0, 1.0, 1.0] };
        let k = (self.w / w).max(self.h / h) * z.max(1.0);
        let (pw, ph) = ((self.w / k / w).min(1.0), (self.h / k / h).min(1.0));
        let (l, t) = ((x - pw / 2.0).clamp(0.0, 1.0 - pw), (y - ph / 2.0).clamp(0.0, 1.0 - ph));
        [l, t, l + pw, t + ph]
    }
}

/// Colours are moved part by part: cr cg cb ca for the filling, lr lg lb la for the line.
fn colour_part(p: &str) -> Option<(bool, usize)> {
    let b = p.as_bytes();
    if b.len() != 2 || !matches!(b[0], b'c' | b'l') {
        return None;
    }
    let i = match b[1] {
        b'r' => 0,
        b'g' => 1,
        b'b' => 2,
        b'a' => 3,
        _ => return None,
    };
    Some((b[0] == b'c', i))
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Doc {
    pub v: u32,
    pub name: String,
    /// paper, widget or icon
    pub kind: String,
    pub w: f32,
    pub h: f32,
    #[serde(default)]
    pub dur: i32,
    /// loop, swing (there and back) or once
    #[serde(rename = "loop", default)]
    pub looping: String,
    /// one or two colours; clear = see-through
    pub bg: Vec<Ink>,
    /// what a tap beside every layer does in a widget
    #[serde(default, skip_serializing_if = "String::is_empty")]
    pub tap: String,
    /// where it comes from: "shot" = a picture or clip of the user's, "set" = made with an icon set, otherwise ""
    #[serde(default, skip_serializing_if = "String::is_empty")]
    pub from: String,
    /// what a ready-made widget was made from, see [crate::ready::Made]; gone once it was changed by hand
    #[serde(default, skip_serializing_if = "String::is_empty")]
    pub made: String,
    /// The names of folders of layers; a layer tells the number of the one it lies in ("band").
    #[serde(default, skip_serializing_if = "BTreeMap::is_empty")]
    pub bands: BTreeMap<u32, String>,
    #[serde(default)]
    pub layers: Vec<Layer>,
}

impl Doc {
    pub fn new(name: &str, kind: &str, w: f32, h: f32) -> Self {
        Doc {
            v: 2,
            name: name.into(),
            kind: kind.into(),
            w,
            h,
            dur: 4000,
            looping: "loop".into(),
            bg: vec![Ink::WHITE],
            tap: String::new(),
            from: String::new(),
            made: String::new(),
            bands: BTreeMap::new(),
            layers: vec![],
        }
    }
    /// Files come from anywhere: whatever could not be drawn is put right here.
    pub fn parse(s: &str) -> Result<Self, String> {
        let mut d: Doc = serde_json::from_str(s).map_err(|e| e.to_string())?;
        if d.v > 2 {
            return Err("made by a newer version".into());
        }
        if !(d.w >= 1.0 && d.h >= 1.0 && d.w <= 20_000.0 && d.h <= 20_000.0) || d.layers.len() > 2000 {
            return Err("not a page".into());
        }
        d.v = 2;
        d.dur = d.dur.clamp(200, 600_000);
        let mut seen = std::collections::HashSet::new();
        let mut next = d.next_id();
        for l in &mut d.layers {
            if !seen.insert(l.id) {
                l.id = next;
                seen.insert(next);
                next += 1;
            }
            l.w = l.w.clamp(0.5, 40_000.0);
            l.h = l.h.clamp(0.5, 40_000.0);
            for k in l.keys.values_mut() {
                k.sort_by_key(|q| q.0);
                k.dedup_by_key(|q| q.0);
            }
            l.keys.retain(|_, k| !k.is_empty());
            l.cels.sort_by_key(|c| c.t);
        }
        d.bands.retain(|b, _| d.layers.iter().any(|l| l.band == *b));
        Ok(d)
    }
    pub fn text(&self) -> String {
        serde_json::to_string(self).unwrap_or_default()
    }
    pub fn next_id(&self) -> u32 {
        self.layers.iter().map(|l| l.id).max().unwrap_or(0).saturating_add(1)
    }
    /// A folder of its own for some layers.
    pub fn new_band(&mut self, name: &str) -> u32 {
        let n = self.bands.keys().copied().chain(self.layers.iter().map(|l| l.band)).max().unwrap_or(0) + 1;
        self.bands.insert(n, name.chars().take(40).collect());
        n
    }
    pub fn moves(&self) -> bool {
        self.layers.iter().any(Layer::moves)
    }
    /// How long a picture of it stands at most, in ms: 0 = it always moves, None = it stands still.
    pub fn pace(&self) -> Option<i64> {
        let own = |l: &Layer| match l.kind.as_str() {
            "scene" => 100,
            // these have no more pictures in a second than that
            "image" | "lottie" | "draw" if l.keys.values().all(|k| k.len() < 2) => 33,
            _ => 0,
        };
        self.layers.iter().filter(|l| l.moves()).map(own).min()
    }
    /// The drawn scene in it, if there is one.
    pub fn scene(&self) -> Option<&Layer> {
        self.layers.iter().find(|l| l.on && l.kind == "scene")
    }
    pub fn lives(&self) -> bool {
        self.layers.iter().any(Layer::lives)
    }
    /// Every file in assets/ that it needs.
    pub fn files(&self) -> Vec<&str> {
        let mut v = vec![];
        for l in &self.layers {
            v.push(l.src.as_str());
            v.extend(l.frames.iter().map(|f| f.0.as_str()));
            if let Some(m) = &l.model {
                v.push(&m.src);
                v.extend(m.mats.values().filter_map(|p| p.t.as_deref()));
            }
        }
        v.retain(|s| !s.is_empty() && !s.contains(':'));
        v
    }

    /// The moment on the timeline after `ms` of playing.
    pub fn wrap(&self, ms: i64) -> i32 {
        let d = self.dur.max(1) as i64;
        (match self.looping.as_str() {
            "once" => ms.clamp(0, d),
            "swing" => {
                let m = ms.rem_euclid(d * 2);
                if m > d { d * 2 - m } else { m }
            }
            _ => ms.rem_euclid(d),
        }) as i32
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The numbers both prototypes agreed on.
    #[test]
    fn same_answers_as_ever() {
        let v: serde_json::Value = serde_json::from_str(include_str!("../../scenes/check-time.json")).unwrap();
        let d = Doc::parse(&v["doc"].to_string()).unwrap();
        for c in v["wrap"].as_array().unwrap() {
            let mut d = d.clone();
            d.looping = c[0].as_str().unwrap().into();
            assert_eq!(d.wrap(c[1].as_i64().unwrap()), c[2].as_i64().unwrap() as i32, "{c}");
        }
        for c in v["values"].as_array().unwrap() {
            let l = &d.layers[c[0].as_u64().unwrap() as usize];
            let got = l.val(c[1].as_str().unwrap(), c[2].as_i64().unwrap() as i32);
            assert!((got - c[3].as_f64().unwrap() as f32).abs() < 1e-3, "{c} gave {got}");
        }
        for c in v["frames"].as_array().unwrap() {
            assert_eq!(d.layers[c[0].as_u64().unwrap() as usize].frame(c[1].as_i64().unwrap()), c[2].as_u64().unwrap() as usize, "{c}");
        }
        assert_eq!(Doc::parse(&d.text()).unwrap(), d);
    }

    #[test]
    fn keys_follow_the_hand() {
        let mut l = Layer::new(1, "shape", "a", 100.0, 50.0, 10.0, 10.0);
        l.set("x", 0, 110.0, false);
        assert_eq!(l.x, 110.0);
        l.set("x", 1000, 210.0, true); // the start is kept by itself
        assert_eq!((l.val("x", 0), l.val("x", 1000), l.val("x", 500)), (110.0, 210.0, 160.0));
        l.set("x", 1000, 220.0, false); // not animating: everything shifts
        assert_eq!((l.val("x", 0), l.val("x", 1000)), (120.0, 220.0));
        l.move_moment(1000, 500);
        assert_eq!(l.moments(), [0, 500]);
        l.drop_moment(0);
        l.drop_moment(500);
        assert!(l.keys.is_empty());
        assert_eq!(l.x, 220.0);
    }

    #[test]
    fn turns_around_another_point() {
        let mut l = Layer::new(1, "shape", "arm", 100.0, 100.0, 40.0, 20.0);
        (l.r, l.sx) = (90.0, 2.0);
        // the right end of a bar that stands on its head lies 40 below the middle
        l.recentre(1.0, 0.5, 0);
        assert!((l.x - 100.0).abs() < 1e-3 && (l.y - 140.0).abs() < 1e-3 && l.ax == 1.0, "{} {}", l.x, l.y);
        l.set("x", 1000, 200.0, true);
        l.recentre(0.5, 0.5, 0);
        assert!((l.y - 100.0).abs() < 1e-3 && (l.val("x", 1000) - 200.0).abs() < 1e-3);
        // a part keeps its place on the way of the whole
        let p = l.piece(Layer::new(0, "svg", "hand", 0.0, 0.0, 1.0, 1.0), [0.5, 0.0, 1.0, 0.5]);
        assert_eq!((p.w, p.h, p.ax, p.ay, p.val("x", 1000), p.r), (20.0, 10.0, 0.0, 1.0, 200.0, 90.0));
    }

    #[test]
    fn curves_and_colours() {
        for e in [Ease::Even, Ease::Smooth, Ease::START, Ease::END, Ease::OVER, Ease::Bounce, Ease::Spring] {
            assert!(e.at(0.0).abs() < 1e-3 && (e.at(1.0) - 1.0).abs() < 1e-3, "{e:?} {} {}", e.at(0.0), e.at(1.0));
        }
        assert!(Ease::START.at(0.3) < 0.2 && Ease::END.at(0.3) > 0.4 && Ease::OVER.at(0.8) > 1.0);
        let mut l = Layer::new(1, "shape", "a", 0.0, 0.0, 10.0, 10.0);
        l.fill = Ink::rgb(0x000000);
        l.set_ink(true, 1000, Ink::rgb(0xffffff), true);
        assert_eq!(l.look(500).fill, Ink::rgb(0x808080));
        l.set_ease(0, Ease::Curve([0.1, 0.2, 0.3, 0.4]));
        l.model = Some(Model::default());
        l.set("s:Smile", 500, 1.0, true);
        l.set("p:Arm.L:rx", 0, 30.0, false);
        let mut d = Doc::new("a", "paper", 10.0, 10.0);
        d.layers.push(l);
        assert_eq!(Doc::parse(&d.text()).unwrap(), d);
        assert!((d.layers[0].val("s:Smile", 250) - 0.5).abs() < 1e-3 && d.layers[0].val("p:Arm.L:rx", 9) == 30.0);
    }

    #[test]
    fn cuts_pictures() {
        let mut l = Layer::new(1, "image", "a", 0.0, 0.0, 1080.0, 2340.0);
        assert_eq!(l.cut(4000.0, 3000.0), [0.0, 0.0, 1.0, 1.0]);
        l.crop = Some([0.5, 0.5, 1.0]);
        let c = l.cut(4000.0, 3000.0); // full height, the middle of the width
        assert!(c[1] == 0.0 && c[3] == 1.0 && ((c[2] - c[0]) * 4000.0 / 3000.0 - 1080.0 / 2340.0).abs() < 1e-4 && (c[0] + c[2] - 1.0).abs() < 1e-4);
        l.crop = Some([0.0, 0.0, 2.0]);
        let c = l.cut(4000.0, 3000.0);
        assert!(c[0] == 0.0 && c[1] == 0.0 && (c[3] - 0.5).abs() < 1e-4);
    }
}
