//! Plays Lottie files: moving drawings made of outlines, as After Effects, Figma, Canva and many others write them.
//! One picture is drawn at a time, at the size it is shown.

use crate::{
    doc::{Ease, Ink},
    fonts::{self, Type},
    raster::{self, Pic},
    zip,
};
use serde_json::Value;
use std::{
    collections::HashMap,
    fs::File,
    path::{Path, PathBuf},
    sync::{Arc, Mutex},
};
use tiny_skia::{self as sk, PathBuilder, Point, Transform};

const BAD: &str = "bad_file";
const MOST_BYTES: u64 = 40 << 20;
/// Drawings inside drawings, groups inside groups.
const DEEP: usize = 12;

// ------------------------------------------------------------------------------------------------ what is in the file

/// One moment of a value: time, value, the value it goes to if the file says so, and how it goes there.
#[derive(Clone)]
struct K<T> {
    t: f32,
    v: T,
    to: Option<T>,
    ease: Vec<[f32; 4]>,
    hold: bool,
    /// handles of the way through the plane
    bend: Option<[f32; 4]>,
}
#[derive(Clone)]
enum Prop<T> {
    Still(T),
    Keys(Vec<K<T>>, Round),
}
/// The one piece of code that very many files carry: before the first or after the last moment it all begins again.
/// How it does that (c round, p there and back, o on from where it was), and how long one round takes.
#[derive(Clone, Copy, Default)]
struct Round {
    before: Option<(char, f32)>,
    after: Option<(char, f32)>,
}
type Nums = Prop<Vec<f32>>;

/// An outline: point, handle before and handle after it (both as seen from the point).
#[derive(Clone, Default, PartialEq, Debug)]
struct Bez {
    v: Vec<[f32; 6]>,
    closed: bool,
}

struct Trans {
    a: Nums,
    p: Nums,
    /// x and y that move on their own
    apart: Option<(Nums, Nums)>,
    s: Nums,
    r: Nums,
    o: Nums,
    sk: Nums,
    sa: Nums,
}

struct Fade {
    round: bool,
    s: Nums,
    e: Nums,
    h: Nums,
    a: Nums,
    n: usize,
    k: Nums,
}
enum Colour {
    One(Nums),
    Fade(Box<Fade>),
}

struct Line {
    w: Nums,
    cap: sk::LineCap,
    join: sk::LineJoin,
    miter: f32,
    dash: Vec<(char, Nums)>,
}

enum Item {
    Group(Vec<Item>, Box<Trans>),
    Rect { p: Nums, s: Nums, r: Nums, back: bool },
    Oval { p: Nums, s: Nums, back: bool },
    Star { flat: bool, p: Nums, n: Nums, r: Nums, or: Nums, os: Nums, ir: Nums, is: Nums, back: bool },
    Path { k: Prop<Bez>, back: bool },
    Fill { c: Colour, o: Nums, wind: bool },
    Line { c: Colour, o: Nums, l: Box<Line> },
    Trim { s: Nums, e: Nums, o: Nums },
    Repeat { n: Nums, from: Nums, tr: Box<Trans>, so: Nums, eo: Nums, above: bool },
    Round(Nums),
}

struct Mask {
    how: char,
    not: bool,
    k: Prop<Bez>,
    o: Nums,
}

enum What {
    Comp { id: String, w: f32, h: f32, at: Option<Nums> },
    Solid(f32, f32, Ink),
    Image(String),
    Shapes(Vec<Item>),
    Text(Box<Words>),
    Nothing,
}
struct Words {
    moments: Vec<(f32, Say)>,
    ways: Vec<Way>,
    /// where each letter turns and grows around, in hundredths of its own size
    mid: Nums,
}
/// Letters that change one after the other: which of them, how strongly, and what becomes different.
struct Way {
    from: Nums,
    to: Nums,
    shift: Nums,
    much: Nums,
    soft: [Nums; 2],
    smooth: Nums,
    form: u8,
    /// counted in letters, not in hundredths
    count: bool,
    /// 1 letters, 2 letters without spaces, 3 words, 4 lines
    by: usize,
    a: Option<Nums>,
    p: Option<Nums>,
    s: Option<Nums>,
    r: Option<Nums>,
    o: Option<Nums>,
    space: Option<Nums>,
    fill: Option<Nums>,
}
#[derive(Clone)]
struct Say {
    text: String,
    size: f32,
    font: String,
    weight: u16,
    align: &'static str,
    space: f32,
    step: f32,
    up: f32,
    fill: Option<Ink>,
    line: Option<(Ink, f32)>,
}

struct L {
    name: String,
    ind: i64,
    parent: Option<i64>,
    ip: f32,
    op: f32,
    st: f32,
    sr: f32,
    tr: Trans,
    blend: u8,
    /// 1 alpha, 2 not alpha, 3 light, 4 not light
    veil: u8,
    veil_by: Option<i64>,
    is_veil: bool,
    masks: Vec<Mask>,
    on: bool,
    what: What,
}

struct Photo {
    w: f32,
    h: f32,
    pic: Option<sk::Pixmap>,
}
struct Glyph {
    wide: f32,
    items: Vec<Item>,
}

pub struct Film {
    pub w: f32,
    pub h: f32,
    /// first and last picture, pictures in a second
    pub from: f32,
    pub to: f32,
    pub rate: f32,
    /// some of it moves by code, and that part stands still here
    pub code: bool,
    layers: Vec<L>,
    comps: HashMap<String, Vec<L>>,
    photos: HashMap<String, Photo>,
    letters: HashMap<(char, String), Glyph>,
}

// ------------------------------------------------------------------------------------------------ reading

fn num(v: &Value) -> Option<f32> {
    match v {
        Value::Array(a) => a.first().and_then(num),
        _ => v.as_f64().map(|v| v as f32).filter(|v| v.is_finite()),
    }
}
fn nums(v: &Value) -> Option<Vec<f32>> {
    match v {
        Value::Array(a) => a.iter().map(|v| v.as_f64().map(|v| v as f32).filter(|v| v.is_finite())).collect(),
        _ => num(v).map(|v| vec![v]),
    }
}
fn yes(v: &Value) -> bool {
    v.as_bool().unwrap_or(false) || v.as_f64().unwrap_or(0.0) != 0.0
}

fn ease(k: &Value) -> Vec<[f32; 4]> {
    let axis = |side: &str, axis: &str| nums(&k[side][axis]).unwrap_or_default();
    let (ox, oy, ix, iy) = (axis("o", "x"), axis("o", "y"), axis("i", "x"), axis("i", "y"));
    if ox.is_empty() || ix.is_empty() {
        return vec![];
    }
    let at = |v: &[f32], i: usize, other: f32| v.get(i).or(v.last()).copied().unwrap_or(other);
    (0..ox.len().max(ix.len()).max(oy.len()).max(iy.len()).min(4))
        .map(|i| [at(&ox, i, 0.0).clamp(0.0, 1.0), at(&oy, i, 0.0).clamp(-10.0, 10.0), at(&ix, i, 1.0).clamp(0.0, 1.0), at(&iy, i, 1.0).clamp(-10.0, 10.0)])
        .collect()
}

fn prop<T: Clone>(v: &Value, read: impl Fn(&Value) -> Option<T>) -> Option<Prop<T>> {
    let k = v.get("k").unwrap_or(v);
    let moments = k.as_array().filter(|a| a.first().is_some_and(|f| f.is_object() && f.get("t").is_some()));
    let Some(m) = moments else { return read(k).map(Prop::Still) };
    let mut out: Vec<K<T>> = Vec::with_capacity(m.len());
    for q in m {
        // the last moment of older files has no value of its own
        let v = match q.get("s").and_then(&read) {
            Some(v) => v,
            None => out.last().and_then(|l| l.to.clone())?,
        };
        let (to, ti) = (nums(&q["to"]).unwrap_or_default(), nums(&q["ti"]).unwrap_or_default());
        let bend = (to.len() >= 2 && ti.len() >= 2 && to[..2].iter().chain(&ti[..2]).any(|v| v.abs() > 1e-4)).then(|| [to[0], to[1], ti[0], ti[1]]);
        out.push(K { t: num(&q["t"]).unwrap_or(0.0), v, to: q.get("e").and_then(&read), ease: ease(q), hold: yes(&q["h"]), bend });
    }
    out.sort_by(|a, b| a.t.total_cmp(&b.t));
    let round = v.get("x").and_then(Value::as_str).and_then(rounds).unwrap_or_default();
    let n = out.len() - 1;
    // the number says how many of the last (or first) steps are repeated
    let long = |many: usize, last: bool| {
        let m = if many == 0 || many > n { n } else { many };
        if last { out[n].t - out[n - m].t } else { out[m].t - out[0].t }
    };
    let long = |r: Option<(char, usize)>, last: bool| r.map(|(how, m)| (how, long(m, last))).filter(|r| r.1 > 0.0);
    let round = Round { before: long(round.0, false), after: long(round.1, true) };
    Some(Prop::Keys(out, round))
}
type Again = Option<(char, usize)>;
/// Reads `loopIn` and `loopOut`, when the code is nothing else than that.
fn rounds(code: &str) -> Option<(Again, Again)> {
    let mut c: String = code.chars().filter(|c| !c.is_whitespace()).collect();
    c = c.replace("var$bm_rt;", "").replace("$bm_rt=", "").replace('"', "'");
    let c = c.trim_end_matches(';');
    let one = |name: &str| -> Option<(char, usize)> {
        let a = c.strip_prefix(name)?.strip_prefix('(')?.strip_suffix(')')?;
        let mut a = a.split(',');
        let how = match a.next()?.trim_matches('\'') {
            "" | "cycle" => 'c',
            "pingpong" => 'p',
            "offset" => 'o',
            _ => return None,
        };
        Some((how, a.next().and_then(|n| n.parse().ok()).unwrap_or(0)))
    };
    let r = (one("loopIn"), one("loopOut"));
    (r != (None, None)).then_some(r)
}
/// Some of it moves by code that cannot be run here.
fn coded(v: &Value) -> bool {
    match v {
        Value::Object(o) => {
            o.get("x").and_then(Value::as_str).is_some_and(|c| o.contains_key("k") && rounds(c).is_none()) || o.iter().any(|(k, v)| k != "ef" && coded(v))
        }
        Value::Array(a) => a.iter().any(coded),
        _ => false,
    }
}
fn value(v: &Value, other: &[f32]) -> Nums {
    if v.is_null() { Prop::Still(other.to_vec()) } else { prop(v, nums).unwrap_or(Prop::Still(other.to_vec())) }
}
fn bez(v: &Value) -> Option<Bez> {
    let v = if let Value::Array(a) = v { a.first()? } else { v };
    let list = |k: &str| v.get(k)?.as_array();
    let (p, i, o) = (list("v")?, list("i")?, list("o")?);
    let two = |v: Option<&Value>| v.and_then(nums).filter(|v| v.len() >= 2).map_or([0.0, 0.0], |v| [v[0], v[1]]);
    let v2 = p.iter().enumerate().map(|(n, q)| {
        let (q, i, o) = (two(Some(q)), two(i.get(n)), two(o.get(n)));
        [q[0], q[1], i[0], i[1], o[0], o[1]]
    });
    Some(Bez { v: v2.collect(), closed: yes(&v["c"]) })
}

impl Round {
    /// The same moment inside the rounds that are written down, and how many rounds lie between.
    fn find<T>(&self, k: &[K<T>], t: f32) -> (f32, f32) {
        let (Some(a), Some(b)) = (k.first().map(|k| k.t), k.last().map(|k| k.t)) else { return (t, 0.0) };
        let (how, long, from) = match (self.before, self.after) {
            (_, Some((how, long))) if t > b => (how, long, b - long),
            (Some((how, long)), _) if t < a => (how, long, a),
            _ => return (t, 0.0),
        };
        let n = ((t - from) / long).floor();
        let d = (t - from) - n * long;
        match how {
            'p' if n.rem_euclid(2.0) == 1.0 => (from + long - d, 0.0),
            'o' => (from + d, n),
            _ => (from + d, 0.0),
        }
    }
}
impl<T> Prop<T> {
    /// The two moments around `t` and how far it is between them.
    fn around(k: &[K<T>], t: f32) -> (usize, Option<usize>, f32) {
        let n = k.partition_point(|q| q.t <= t);
        if n == 0 {
            return (0, None, 0.0);
        }
        let a = n - 1;
        if n >= k.len() || k[a].hold {
            return (a, None, 0.0);
        }
        (a, Some(n), ((t - k[a].t) / (k[n].t - k[a].t).max(1e-6)).clamp(0.0, 1.0))
    }
}
impl Nums {
    fn at(&self, t: f32) -> Vec<f32> {
        let (k, r) = match self {
            Prop::Still(v) => return v.clone(),
            Prop::Keys(k, r) => (k, r),
        };
        let (t, n) = r.find(k, t);
        let mut v = Self::among(k, t);
        if n != 0.0
            && let Some((_, long)) = r.after.or(r.before)
        {
            let end = k[k.len() - 1].t;
            let (a, b) = if r.after.is_some() { (Self::among(k, end - long), Self::among(k, end)) } else { (Self::among(k, k[0].t), Self::among(k, k[0].t + long)) };
            v.iter_mut().zip(a.iter().zip(&b)).for_each(|(v, (a, b))| *v += (b - a) * n);
        }
        v
    }
    fn among(k: &[K<Vec<f32>>], t: f32) -> Vec<f32> {
        let (a, b, f) = Self::around(k, t);
        let (Some(a), b) = (k.get(a), b.map(|b| &k[b])) else { return vec![] };
        let Some(b) = b else { return a.v.clone() };
        let end = a.to.as_ref().unwrap_or(&b.v);
        let go = |i: usize| a.ease.get(i).or(a.ease.last()).map_or(f, |e| Ease::Curve(*e).at(f));
        if let Some(h) = a.bend
            && a.v.len() >= 2
            && end.len() >= 2
        {
            let [x, y] = along([a.v[0], a.v[1]], h, [end[0], end[1]], go(0));
            return vec![x, y];
        }
        a.v.iter().enumerate().map(|(i, v)| v + (end.get(i).copied().unwrap_or(*v) - v) * go(i)).collect()
    }
    fn n(&self, t: f32) -> f32 {
        match self {
            Prop::Still(v) => v.first().copied().unwrap_or(0.0),
            _ => self.at(t).first().copied().unwrap_or(0.0),
        }
    }
    fn xy(&self, t: f32) -> (f32, f32) {
        let v = self.at(t);
        let x = v.first().copied().unwrap_or(0.0);
        (x, v.get(1).copied().unwrap_or(x))
    }
    fn moves(&self) -> bool {
        matches!(self, Prop::Keys(k, _) if k.len() > 1)
    }
}
impl Prop<Bez> {
    fn at(&self, t: f32) -> Bez {
        let (k, r) = match self {
            Prop::Still(v) => return v.clone(),
            Prop::Keys(k, r) => (k, r),
        };
        let (a, b, f) = Self::around(k, r.find(k, t).0);
        let Some(a) = k.get(a) else { return Bez::default() };
        let Some(end) = b.map(|b| a.to.as_ref().unwrap_or(&k[b].v)).filter(|e| e.v.len() == a.v.v.len()) else { return a.v.clone() };
        let f = a.ease.first().map_or(f, |e| Ease::Curve(*e).at(f));
        Bez { v: a.v.v.iter().zip(&end.v).map(|(a, b)| std::array::from_fn(|i| a[i] + (b[i] - a[i]) * f)).collect(), closed: a.v.closed }
    }
}

/// A place on the bent way from `a` to `b`, by the length of the way.
fn along(a: [f32; 2], h: [f32; 4], b: [f32; 2], f: f32) -> [f32; 2] {
    let at = |s: f32| -> [f32; 2] {
        let r = 1.0 - s;
        std::array::from_fn(|i| r * r * r * a[i] + 3.0 * r * r * s * (a[i] + h[i]) + 3.0 * r * s * s * (b[i] + h[i + 2]) + s * s * s * b[i])
    };
    if !(0.0..=1.0).contains(&f) {
        // it swings over: straight on
        return std::array::from_fn(|i| a[i] + (b[i] - a[i]) * f);
    }
    const N: usize = 32;
    let p: Vec<[f32; 2]> = (0..=N).map(|i| at(i as f32 / N as f32)).collect();
    let far = |i: usize| (p[i + 1][0] - p[i][0]).hypot(p[i + 1][1] - p[i][1]);
    let mut left = (0..N).map(far).sum::<f32>() * f;
    for i in 0..N {
        let d = far(i);
        if left <= d {
            let k = if d > 0.0 { left / d } else { 0.0 };
            return std::array::from_fn(|j| p[i][j] + (p[i + 1][j] - p[i][j]) * k);
        }
        left -= d;
    }
    b
}

fn trans(v: &Value) -> Trans {
    let p = &v["p"];
    let apart = yes(&p["s"]).then(|| (value(&p["x"], &[0.0]), value(&p["y"], &[0.0])));
    let r = if v["r"].is_null() { &v["rz"] } else { &v["r"] };
    Trans {
        a: value(&v["a"], &[0.0, 0.0]),
        p: if apart.is_some() { Prop::Still(vec![0.0, 0.0]) } else { value(p, &[0.0, 0.0]) },
        apart,
        s: value(&v["s"], &[100.0, 100.0]),
        r: value(r, &[0.0]),
        o: value(&v["o"], &[100.0]),
        sk: value(&v["sk"], &[0.0]),
        sa: value(&v["sa"], &[0.0]),
    }
}
impl Trans {
    fn at(&self, t: f32) -> Transform {
        let (ax, ay) = self.a.xy(t);
        let (x, y) = self.apart.as_ref().map_or_else(|| self.p.xy(t), |(x, y)| (x.n(t), y.n(t)));
        let (sx, sy) = self.s.xy(t);
        let mut m = Transform::from_translate(x, y).pre_concat(Transform::from_rotate(self.r.n(t)));
        let k = self.sk.n(t);
        if k != 0.0 {
            let a = self.sa.n(t);
            let lean = Transform::from_row(1.0, 0.0, (-k).to_radians().tan(), 1.0, 0.0, 0.0);
            m = m.pre_concat(Transform::from_rotate(-a)).pre_concat(lean).pre_concat(Transform::from_rotate(a));
        }
        m.pre_scale(sx / 100.0, sy / 100.0).pre_translate(-ax, -ay)
    }
    fn seen(&self, t: f32) -> f32 {
        (self.o.n(t) / 100.0).clamp(0.0, 1.0)
    }
}

fn coloured(v: &Value) -> Colour {
    if v["g"].is_object() {
        let g = &v["g"];
        return Colour::Fade(Box::new(Fade {
            round: num(&v["t"]) == Some(2.0),
            s: value(&v["s"], &[0.0, 0.0]),
            e: value(&v["e"], &[0.0, 0.0]),
            h: value(&v["h"], &[0.0]),
            a: value(&v["a"], &[0.0]),
            n: num(&g["p"]).unwrap_or(0.0).clamp(0.0, 64.0) as usize,
            k: value(&g["k"], &[]),
        }));
    }
    Colour::One(value(&v["c"], &[0.0, 0.0, 0.0]))
}

fn items(v: &Value, deep: usize) -> Vec<Item> {
    let Some(a) = v.as_array().filter(|_| deep < DEEP * 2) else { return vec![] };
    a.iter().filter(|v| !yes(&v["hd"])).filter_map(|v| item(v, deep)).collect()
}
fn item(v: &Value, deep: usize) -> Option<Item> {
    let back = num(&v["d"]) == Some(3.0);
    let p = |k: &str, other: &[f32]| value(&v[k], other);
    Some(match v["ty"].as_str()? {
        "gr" => {
            let tr = v["it"].as_array().and_then(|a| a.iter().find(|i| i["ty"] == "tr")).unwrap_or(&Value::Null);
            Item::Group(items(&v["it"], deep + 1), Box::new(trans(tr)))
        }
        "rc" => Item::Rect { p: p("p", &[0.0, 0.0]), s: p("s", &[0.0, 0.0]), r: p("r", &[0.0]), back },
        "el" => Item::Oval { p: p("p", &[0.0, 0.0]), s: p("s", &[0.0, 0.0]), back },
        "sr" => Item::Star {
            flat: num(&v["sy"]) == Some(2.0),
            p: p("p", &[0.0, 0.0]),
            n: p("pt", &[5.0]),
            r: p("r", &[0.0]),
            or: p("or", &[0.0]),
            os: p("os", &[0.0]),
            ir: p("ir", &[0.0]),
            is: p("is", &[0.0]),
            back,
        },
        "sh" => Item::Path { k: prop(&v["ks"], bez)?, back },
        "fl" | "gf" => Item::Fill { c: coloured(v), o: p("o", &[100.0]), wind: num(&v["r"]) != Some(2.0) },
        "st" | "gs" => {
            let cap = match num(&v["lc"]).unwrap_or(2.0) as i32 {
                1 => sk::LineCap::Butt,
                3 => sk::LineCap::Square,
                _ => sk::LineCap::Round,
            };
            let join = match num(&v["lj"]).unwrap_or(2.0) as i32 {
                1 => sk::LineJoin::Miter,
                3 => sk::LineJoin::Bevel,
                _ => sk::LineJoin::Round,
            };
            let dash = v["d"].as_array().into_iter().flatten().filter_map(|d| Some((d["n"].as_str()?.chars().next()?, value(&d["v"], &[0.0])))).take(12).collect();
            let l = Line { w: p("w", &[1.0]), cap, join, miter: num(&v["ml"]).unwrap_or(4.0), dash };
            Item::Line { c: coloured(v), o: p("o", &[100.0]), l: Box::new(l) }
        }
        "tm" => Item::Trim { s: p("s", &[0.0]), e: p("e", &[100.0]), o: p("o", &[0.0]) },
        "rp" => Item::Repeat {
            n: p("c", &[1.0]),
            from: p("o", &[0.0]),
            tr: Box::new(trans(&v["tr"])),
            so: value(&v["tr"]["so"], &[100.0]),
            eo: value(&v["tr"]["eo"], &[100.0]),
            above: num(&v["m"]) == Some(1.0),
        },
        "rd" => Item::Round(p("r", &[0.0])),
        _ => return None,
    })
}

fn ink(v: &[f32], o: f32) -> Ink {
    // very old files count to 255
    let k = if v.iter().take(3).any(|v| *v > 1.0) { 1.0 } else { 255.0 };
    let c = |i: usize| (v.get(i).copied().unwrap_or(0.0) * k).round().clamp(0.0, 255.0) as u8;
    Ink(c(0), c(1), c(2), (o * 255.0).round().clamp(0.0, 255.0) as u8)
}

fn layers(v: &Value) -> Vec<L> {
    v.as_array().into_iter().flatten().take(2000).map(layer).collect()
}
fn layer(v: &Value) -> L {
    let n = |k: &str, other: f32| num(&v[k]).unwrap_or(other);
    let what = match n("ty", -1.0) as i32 {
        0 => What::Comp { id: v["refId"].as_str().unwrap_or("").into(), w: n("w", 0.0), h: n("h", 0.0), at: v["tm"].is_object().then(|| value(&v["tm"], &[0.0])) },
        1 => What::Solid(n("sw", 0.0), n("sh", 0.0), v["sc"].as_str().and_then(Ink::parse).unwrap_or(Ink::rgb(0))),
        2 => What::Image(v["refId"].as_str().unwrap_or("").into()),
        4 => What::Shapes(items(&v["shapes"], 0)),
        5 => {
            let list = v["t"]["d"]["k"].as_array().into_iter().flatten();
            What::Text(Box::new(Words {
                moments: list.filter_map(|k| Some((num(&k["t"]).unwrap_or(0.0), say(&k["s"])?))).collect(),
                ways: v["t"]["a"].as_array().into_iter().flatten().take(20).map(way).collect(),
                mid: value(&v["t"]["m"]["a"], &[0.0, 0.0]),
            }))
        }
        _ => What::Nothing,
    };
    let masks = v["masksProperties"].as_array().into_iter().flatten().filter_map(|m| {
        let how = m["mode"].as_str()?.chars().next()?;
        (how != 'n').then_some(())?;
        Some(Mask { how, not: yes(&m["inv"]), k: prop(&m["pt"], bez)?, o: value(&m["o"], &[100.0]) })
    });
    L {
        name: v["nm"].as_str().unwrap_or("").chars().take(40).collect(),
        ind: v["ind"].as_i64().unwrap_or(-1),
        parent: v["parent"].as_i64(),
        ip: n("ip", 0.0),
        op: n("op", f32::MAX),
        st: n("st", 0.0),
        sr: n("sr", 1.0).max(0.001),
        tr: trans(&v["ks"]),
        blend: n("bm", 0.0) as u8,
        veil: n("tt", 0.0) as u8,
        veil_by: v["tp"].as_i64(),
        is_veil: yes(&v["td"]),
        masks: masks.collect(),
        on: !yes(&v["hd"]),
        what,
    }
}
fn way(v: &Value) -> Way {
    let (s, a) = (&v["s"], &v["a"]);
    let p = |k: &str, other: f32| value(&s[k], &[other]);
    let q = |k: &str| (!a[k].is_null()).then(|| value(&a[k], &[0.0]));
    Way {
        from: p("s", 0.0),
        to: p("e", if num(&s["r"]) == Some(2.0) { 1e6 } else { 100.0 }),
        shift: p("o", 0.0),
        much: p("a", 100.0),
        soft: [p("ne", 0.0), p("xe", 0.0)],
        smooth: p("sm", 100.0),
        form: num(&s["sh"]).unwrap_or(1.0) as u8,
        count: num(&s["r"]) == Some(2.0),
        by: num(&s["b"]).unwrap_or(1.0).clamp(1.0, 4.0) as usize - 1,
        a: q("a"),
        p: q("p"),
        s: q("s"),
        r: q("r"),
        o: q("o"),
        space: q("t"),
        fill: q("fc"),
    }
}
impl Way {
    fn moves(&self) -> bool {
        let looks = [&self.a, &self.p, &self.s, &self.r, &self.o, &self.space, &self.fill];
        [&self.from, &self.to, &self.shift, &self.much].iter().any(|p| p.moves()) || looks.iter().any(|p| p.as_ref().is_some_and(Nums::moves))
    }
    /// How much of the change letter `i` of `all` has at `t`.
    fn at(&self, i: usize, all: usize, t: f32) -> f32 {
        let k = if self.count { 1.0 } else { all as f32 / 100.0 };
        let o = self.shift.n(t) * k;
        let (mut s, mut e) = (self.from.n(t) * k + o, self.to.n(t) * k + o);
        if s > e {
            (s, e) = (e, s);
        }
        let (i, long) = (i as f32, e - s);
        let ramp = if long == 0.0 { (i >= e) as u8 as f32 } else { ((0.5 + i - s) / long).clamp(0.0, 1.0) };
        let on = (i + 0.5 - s).clamp(0.0, long);
        let m = match self.form {
            2 => ramp,
            3 => 1.0 - ramp,
            4..=6 if long == 0.0 => 0.0,
            4 => 1.0 - (ramp * 2.0 - 1.0).abs(),
            5 => (1.0 - (on / long * 2.0 - 1.0).powi(2)).max(0.0).sqrt(),
            6 => (1.0 + (std::f32::consts::PI * (1.0 + 2.0 * on / long)).cos()) / 2.0,
            _ if i < s.floor() => 0.0,
            _ if i < s => (e.min(1.0) - (s - i)).clamp(0.0, 1.0),
            _ => (e - i).clamp(0.0, 1.0),
        };
        let [low, high] = [self.soft[0].n(t) / 100.0, self.soft[1].n(t) / 100.0];
        let curve = [low.max(0.0), (-low).max(0.0), 1.0 - high.max(0.0), 1.0 + high.min(0.0)];
        let mut m = if curve == [0.0, 0.0, 1.0, 1.0] { m } else { Ease::Curve(curve).at(m) };
        let smooth = self.smooth.n(t) / 100.0;
        if smooth != 1.0 {
            // from one letter to the next all at once
            m = ((m - 0.5) / smooth.max(1e-6) + 0.5).clamp(0.0, 1.0);
        }
        m * self.much.n(t) / 100.0
    }
}
fn say(s: &Value) -> Option<Say> {
    let font = s["f"].as_str().unwrap_or("");
    let thick = |k: &[&str]| k.iter().any(|k| font.to_ascii_lowercase().contains(k));
    let weight = if thick(&["black", "heavy", "extrabold"]) {
        800
    } else if thick(&["semibold", "demi"]) {
        600
    } else if thick(&["bold"]) {
        700
    } else if thick(&["medium"]) {
        500
    } else {
        400
    };
    let size = num(&s["s"]).unwrap_or(20.0).clamp(1.0, 4000.0);
    let colour = |k: &str| nums(&s[k]).filter(|c| c.len() >= 3).map(|c| ink(&c, 1.0));
    Some(Say {
        text: s["t"].as_str()?.replace(['\r', '\u{3}'], "\n"),
        size,
        font: font.into(),
        weight,
        align: match num(&s["j"]).unwrap_or(0.0) as i32 {
            1 => "right",
            2 => "",
            _ => "left",
        },
        space: num(&s["tr"]).unwrap_or(0.0) / 1000.0 * size,
        step: num(&s["lh"]).unwrap_or(size * 1.2),
        up: num(&s["ls"]).unwrap_or(0.0),
        fill: colour("fc"),
        line: colour("sc").map(|c| (c, num(&s["sw"]).unwrap_or(0.0))).filter(|l| l.1 > 0.0),
    })
}

fn base64(s: &str) -> Vec<u8> {
    let mut out = Vec::with_capacity(s.len() / 4 * 3);
    let (mut a, mut n) = (0u32, 0);
    for c in s.bytes() {
        let v = match c {
            b'A'..=b'Z' => c - b'A',
            b'a'..=b'z' => c - b'a' + 26,
            b'0'..=b'9' => c - b'0' + 52,
            b'+' | b'-' => 62,
            b'/' | b'_' => 63,
            _ => continue,
        };
        a = a << 6 | v as u32;
        n += 6;
        if n >= 8 {
            n -= 8;
            out.push((a >> n) as u8);
        }
    }
    out
}

/// It looks like such a file: has layers and times.
pub fn is_one(v: &Value) -> bool {
    v["layers"].is_array() && v["w"].is_number() && v["h"].is_number() && (v["fr"].is_number() || v["op"].is_number())
}

impl Film {
    pub fn parse(v: &Value, mut file: impl FnMut(&str) -> Option<Vec<u8>>) -> Result<Film, String> {
        if !is_one(v) {
            return Err(BAD.into());
        }
        let n = |k: &str, other: f32| num(&v[k]).unwrap_or(other);
        let (w, h) = (n("w", 0.0), n("h", 0.0));
        if w < 1.0 || h < 1.0 || w > 20_000.0 || h > 20_000.0 {
            return Err(BAD.into());
        }
        let from = n("ip", 0.0);
        let mut f = Film {
            w,
            h,
            from,
            to: n("op", 0.0).max(from + 1.0),
            rate: n("fr", 30.0).clamp(1.0, 240.0),
            code: coded(&v["layers"]) || coded(&v["assets"]),
            layers: layers(&v["layers"]),
            comps: HashMap::new(),
            photos: HashMap::new(),
            letters: HashMap::new(),
        };
        if f.layers.is_empty() {
            return Err("empty".into());
        }
        for a in v["assets"].as_array().into_iter().flatten().take(2000) {
            let Some(id) = a["id"].as_str() else { continue };
            if a["layers"].is_array() {
                f.comps.insert(id.into(), layers(&a["layers"]));
            } else if let Some(p) = a["p"].as_str() {
                let bytes = match p.strip_prefix("data:").and_then(|p| p.split_once(',')) {
                    Some((_, b)) => Some(base64(b)),
                    None => file(p),
                };
                let pic = bytes.and_then(|b| Pic::from_file(&b).ok()).map(|p| p.shrink(2048, 2048));
                let pic = pic.and_then(|p| sk::Pixmap::from_vec(p.px, sk::IntSize::from_wh(p.w, p.h)?));
                f.photos.insert(id.into(), Photo { w: num(&a["w"]).unwrap_or(1.0), h: num(&a["h"]).unwrap_or(1.0), pic });
            }
        }
        for c in v["chars"].as_array().into_iter().flatten().take(4000) {
            let (Some(ch), Some(font)) = (c["ch"].as_str().and_then(|c| c.chars().next()), c["fFamily"].as_str()) else { continue };
            let g = Glyph { wide: num(&c["w"]).unwrap_or(0.0), items: items(&c["data"]["shapes"], 0) };
            f.letters.insert((ch, format!("{font} {}", c["style"].as_str().unwrap_or(""))), g);
        }
        // the names that the layers use for a font, and the family behind them
        if !f.letters.is_empty() {
            let of = |l: &Value| Some((l["fName"].as_str()?.to_string(), format!("{} {}", l["fFamily"].as_str()?, l["fStyle"].as_str().unwrap_or(""))));
            let names: HashMap<String, String> = v["fonts"]["list"].as_array().into_iter().flatten().filter_map(of).collect();
            for l in f.layers.iter_mut().chain(f.comps.values_mut().flatten()) {
                if let What::Text(w) = &mut l.what {
                    for (_, s) in &mut w.moments {
                        if let Some(n) = names.get(&s.font) {
                            s.font = n.clone();
                        }
                    }
                }
            }
        }
        Ok(f)
    }

    /// Reads a file, also the packed kind.
    pub fn read(path: &Path) -> Result<Film, String> {
        let mut f = File::open(path).map_err(|e| e.to_string())?;
        if f.metadata().map_err(|e| e.to_string())?.len() > MOST_BYTES {
            return Err("too_big".into());
        }
        let b = std::fs::read(path).map_err(|e| e.to_string())?;
        if !b.starts_with(b"PK") {
            return Film::parse(&serde_json::from_slice(b.strip_prefix(b"\xEF\xBB\xBF").unwrap_or(&b)).map_err(|_| BAD)?, |_| None);
        }
        let all = zip::list(&mut f)?;
        let mut left = 200u64 << 20;
        let mut get = |e: &zip::Entry| {
            let mut v = vec![];
            zip::unpack(&mut f, e, &mut v, &mut left).ok().map(|_| v)
        };
        let main = all.iter().find(|e| e.name.ends_with(".json") && (e.name.starts_with("a/") || e.name.starts_with("animations/"))).ok_or(BAD)?;
        let v = serde_json::from_slice(&get(main).ok_or(BAD)?).map_err(|_| BAD)?;
        Film::parse(&v, |name| {
            let name = name.rsplit('/').next()?;
            get(all.iter().find(|e| e.name.rsplit('/').next() == Some(name))?)
        })
    }

    pub fn ms(&self) -> i32 {
        ((self.to - self.from) / self.rate * 1000.0).round().clamp(1.0, 3_600_000.0) as i32
    }
    /// Which picture shows after so many milliseconds; it goes round and round.
    pub fn at(&self, ms: i64) -> f32 {
        let all = (self.to - self.from) as f64;
        self.from + ((ms as f64 / 1000.0 * self.rate as f64).rem_euclid(all)) as f32
    }

    /// Its layers with the number they are drawn by, from the back to the front.
    pub fn parts(&self) -> Vec<(usize, &str)> {
        self.layers.iter().enumerate().rev().filter(|(_, l)| l.on && !l.is_veil && !matches!(l.what, What::Nothing)).map(|(i, l)| (i, l.name.as_str())).collect()
    }

    /// One picture. `cut` is the part of the page that fills it: left, top, right, bottom, 0..1. `only`: just this layer.
    pub fn draw(&self, frame: f32, w: u32, h: u32, cut: [f32; 4], only: Option<usize>) -> Option<Pic> {
        let mut m = sk::Pixmap::new(w, h)?;
        let (kx, ky) = (w as f32 / ((cut[2] - cut[0]).max(1e-4) * self.w), h as f32 / ((cut[3] - cut[1]).max(1e-4) * self.h));
        let t = Transform::from_scale(kx, ky).pre_translate(-cut[0] * self.w, -cut[1] * self.h);
        self.comp(&self.layers, frame, t, &mut m, None, only, 0);
        Some(Pic { w, h, px: m.take() })
    }

    /// Where a layer is to be seen at any time: left, top, right, bottom, 0..1 of the page.
    pub fn reach(&self, only: usize) -> Option<[f32; 4]> {
        let k = 160.0 / self.w.max(self.h);
        let (w, h) = (((self.w * k).ceil() as u32).max(4), ((self.h * k).ceil() as u32).max(4));
        let mut b: Option<[u32; 4]> = None;
        for i in 0..16 {
            let p = self.draw(self.from + (self.to - self.from) * i as f32 / 16.0, w, h, [0.0, 0.0, 1.0, 1.0], Some(only))?;
            for (n, _) in p.px.as_chunks::<4>().0.iter().enumerate().filter(|(_, q)| q[3] > 0) {
                let (x, y) = (n as u32 % w, n as u32 / w);
                let q = b.get_or_insert([x, y, x + 1, y + 1]);
                *q = [q[0].min(x), q[1].min(y), q[2].max(x + 1), q[3].max(y + 1)];
            }
        }
        // a little more, as only some of the pictures were looked at
        b.map(|b| {
            let (gx, gy) = (0.03 * w as f32 + 1.0, 0.03 * h as f32 + 1.0);
            [
                ((b[0] as f32 - gx) / w as f32).max(0.0),
                ((b[1] as f32 - gy) / h as f32).max(0.0),
                ((b[2] as f32 + gx) / w as f32).min(1.0),
                ((b[3] as f32 + gy) / h as f32).min(1.0),
            ]
        })
    }

    // ------------------------------------------------------------------------------------------------ drawing

    #[allow(clippy::too_many_arguments)]
    fn comp(&self, all: &[L], t: f32, m: Transform, to: &mut sk::Pixmap, clip: Option<&sk::Mask>, only: Option<usize>, deep: usize) {
        for (i, l) in all.iter().enumerate().rev() {
            if only.is_some_and(|o| o != i) || !l.on || l.is_veil || t < l.ip || t >= l.op {
                continue;
            }
            self.layer(all, i, t, m, to, clip, deep);
        }
    }

    /// Where a layer stands, together with the ones it hangs on.
    fn stand(all: &[L], l: &L, t: f32) -> Transform {
        let mut m = l.tr.at(t);
        let (mut up, mut n) = (l.parent, 0);
        while let Some(p) = up.and_then(|p| all.iter().find(|q| q.ind == p)) {
            m = p.tr.at(t).pre_concat(m);
            (up, n) = (p.parent, n + 1);
            if n > 60 {
                break;
            }
        }
        m
    }

    #[allow(clippy::too_many_arguments)]
    fn layer(&self, all: &[L], i: usize, t: f32, m: Transform, to: &mut sk::Pixmap, clip: Option<&sk::Mask>, deep: usize) {
        let l = &all[i];
        let o = l.tr.seen(t);
        if o <= 0.0 {
            return;
        }
        let at = m.pre_concat(Film::stand(all, l, t));
        let many = match &l.what {
            What::Comp { .. } => true,
            What::Shapes(s) => {
                s.len() > 1
                    || s.iter()
                        .any(|s| matches!(s, Item::Group(i, _) if i.iter().filter(|i| matches!(i, Item::Group(..) | Item::Fill { .. } | Item::Line { .. })).count() > 1))
            }
            _ => false,
        };
        if l.masks.is_empty() && l.veil == 0 && l.blend == 0 && (o >= 0.999 || !many) {
            self.face(l, t, at, to, clip, o, deep);
            return;
        }
        let Some(mut own) = sk::Pixmap::new(to.width(), to.height()) else { return };
        self.face(l, t, at, &mut own, None, 1.0, deep);
        if !l.masks.is_empty() {
            own.apply_mask(&mask(&l.masks, t, at, to.width(), to.height()));
        }
        if l.veil > 0 {
            let by = l.veil_by.and_then(|p| all.iter().position(|q| q.ind == p)).or(i.checked_sub(1));
            let veil = by.and_then(|b| {
                let q = &all[b];
                let mut v = sk::Pixmap::new(to.width(), to.height())?;
                if t >= q.ip && t < q.op {
                    self.face(q, t, m.pre_concat(Film::stand(all, q, t)), &mut v, None, q.tr.seen(t), deep);
                    if !q.masks.is_empty() {
                        v.apply_mask(&mask(&q.masks, t, m.pre_concat(Film::stand(all, q, t)), to.width(), to.height()));
                    }
                }
                let mut k = sk::Mask::from_pixmap(v.as_ref(), if l.veil >= 3 { sk::MaskType::Luminance } else { sk::MaskType::Alpha });
                if l.veil % 2 == 0 {
                    k.invert();
                }
                Some(k)
            });
            if let Some(k) = veil {
                own.apply_mask(&k);
            }
        }
        let p = sk::PixmapPaint { opacity: o, blend_mode: blend(l.blend), quality: sk::FilterQuality::Nearest };
        to.draw_pixmap(0, 0, own.as_ref(), &p, Transform::identity(), clip);
    }

    /// What the layer itself shows.
    #[allow(clippy::too_many_arguments)]
    fn face(&self, l: &L, t: f32, m: Transform, to: &mut sk::Pixmap, clip: Option<&sk::Mask>, o: f32, deep: usize) {
        match &l.what {
            What::Comp { id, w, h, at } => {
                let Some(c) = self.comps.get(id).filter(|_| deep < DEEP) else { return };
                let t = at.as_ref().map_or((t - l.st) / l.sr, |a| a.n(t) * self.rate);
                let Some(frame) = sk::Rect::from_xywh(0.0, 0.0, w.max(0.01), h.max(0.01)) else { return };
                let (tw, th) = (to.width() as f32, to.height() as f32);
                let whole =
                    m.is_scale_translate() && frame.transform(m).is_some_and(|r| r.left() <= 0.5 && r.top() <= 0.5 && r.right() >= tw - 0.5 && r.bottom() >= th - 0.5);
                if whole {
                    self.comp(c, t, m, to, clip, None, deep + 1);
                    return;
                }
                let p = PathBuilder::from_rect(frame);
                let Some(k) = clip.cloned().map_or_else(
                    || {
                        let mut k = sk::Mask::new(to.width(), to.height())?;
                        k.fill_path(&p, sk::FillRule::Winding, true, m);
                        Some(k)
                    },
                    |mut k| {
                        k.intersect_path(&p, sk::FillRule::Winding, true, m);
                        Some(k)
                    },
                ) else {
                    return;
                };
                self.comp(c, t, m, to, Some(&k), None, deep + 1);
            }
            What::Solid(w, h, c) => {
                if let Some(r) = sk::Rect::from_xywh(0.0, 0.0, w.max(0.01), h.max(0.01)) {
                    to.fill_path(&PathBuilder::from_rect(r), &raster::paint(faint(*c, o)), sk::FillRule::Winding, m, clip);
                }
            }
            What::Image(id) => {
                let Some(Photo { w, h, pic: Some(p) }) = self.photos.get(id) else { return };
                let t = m.pre_scale(w / p.width() as f32, h / p.height() as f32);
                to.draw_pixmap(0, 0, p.as_ref(), &sk::PixmapPaint { opacity: o, quality: sk::FilterQuality::Bilinear, ..Default::default() }, t, clip);
            }
            What::Shapes(s) => {
                let mut cmds = vec![];
                draw(s, t, &[], &mut cmds, 0);
                for c in cmds.iter().rev() {
                    c.paint(to, m, o, clip);
                }
            }
            What::Text(w) => self.words(w, t, m, to, clip, o),
            What::Nothing => {}
        }
    }

    fn words(&self, w: &Words, t: f32, m: Transform, to: &mut sk::Pixmap, clip: Option<&sk::Mask>, o: f32) {
        let n = w.moments.partition_point(|q| q.0 <= t).max(1) - 1;
        let Some((_, s)) = w.moments.get(n) else { return };
        let ty = Type { font: "", weight: s.weight, size: s.size, space: s.space / s.size * 100.0, lead: 1.0, align: s.align };
        let own = s.text.chars().any(|c| self.letters.contains_key(&(c, s.font.clone())));
        if !own && w.ways.is_empty() {
            for (row, line) in s.text.split('\n').enumerate() {
                // our letters hang from the top of their line, these stand on their foot
                if let (Some(p), ..) = fonts::letters(line, &ty) {
                    self.letter(&p, s, s.fill, m.pre_translate(0.0, row as f32 * s.step - s.up - fonts::foot(&ty)), to, clip, o, 1.0);
                }
            }
            return;
        }
        // letter by letter: its outline, its size, how wide it is, and its number among letters, words and lines
        let left = Type { align: "left", ..ty };
        let foot = fonts::foot(&left);
        let mut n = [0usize; 4];
        let mut rows = vec![];
        for line in s.text.split('\n') {
            let mut row = vec![];
            let mut c = line.char_indices().peekable();
            while let Some((from, ch)) = c.next() {
                let (p, k, wide) = if let Some(g) = self.letters.get(&(ch, s.font.clone())) {
                    // the file brings the outlines of its letters along; all of one letter in one go, so that its holes stay open
                    let mut b = PathBuilder::new();
                    draw(&g.items, t, &[], &mut vec![], 0).iter().for_each(|p| b.push_path(p));
                    (b.finish(), s.size / 100.0, g.wide * s.size / 100.0 + s.space)
                } else {
                    // marks above and below stay with their letter
                    while c.peek().is_some_and(|q| matches!(q.1, '\u{300}'..='\u{36f}' | '\u{e31}' | '\u{e34}'..='\u{e3a}' | '\u{e47}'..='\u{e4e}')) {
                        c.next();
                    }
                    let one = &line[from..c.peek().map_or(line.len(), |q| q.0)];
                    (fonts::letters(one, &left).0.and_then(|p| p.transform(Transform::from_translate(0.0, -foot))), 1.0, fonts::advance(one, &left) + s.space)
                };
                row.push((p, k, wide, n));
                n[0] += 1;
                n[1] += (ch != ' ') as usize;
                n[2] += (ch == ' ') as usize;
            }
            n[2] += 1;
            n[3] += 1;
            rows.push(row);
        }
        for (i, row) in rows.iter().enumerate() {
            let much: Vec<Vec<f32>> = row.iter().map(|l| w.ways.iter().map(|q| q.at(l.3[q.by], n[q.by], t)).collect()).collect();
            let wider = |k: &[f32]| w.ways.iter().zip(k).filter_map(|(q, k)| Some(q.space.as_ref()?.n(t) * k)).sum::<f32>();
            let wide: f32 = row.iter().zip(&much).map(|(l, k)| l.2 + wider(k)).sum();
            let mut x = match s.align {
                "left" => 0.0,
                "right" => -wide,
                _ => -wide / 2.0,
            };
            for ((p, k, long, _), much) in row.iter().zip(&much) {
                let (mx, my) = w.mid.xy(t);
                let (mx, my) = (mx * long * 0.005, my * s.size * 0.00857);
                let (mut tr, mut much_o, mut fill) = (m.pre_translate(x + long / 2.0 + mx, i as f32 * s.step - s.up + my), 1.0, s.fill);
                let on = |f: fn(&Way) -> &Option<Nums>| w.ways.iter().zip(much).filter_map(move |(q, k)| Some((f(q).as_ref()?, *k)));
                for (p, k) in on(|q| &q.p) {
                    let (x, y) = p.xy(t);
                    tr = tr.pre_translate(x * k, y * k);
                }
                for (r, k) in on(|q| &q.r) {
                    tr = tr.pre_rotate(r.n(t) * k);
                }
                for (z, k) in on(|q| &q.s) {
                    let (x, y) = z.xy(t);
                    tr = tr.pre_scale(1.0 + (x / 100.0 - 1.0) * k, 1.0 + (y / 100.0 - 1.0) * k);
                }
                for (a, k) in on(|q| &q.a) {
                    let (x, y) = a.xy(t);
                    tr = tr.pre_translate(-x * k, -y * k);
                }
                for (q, k) in on(|q| &q.o) {
                    much_o += (q.n(t) / 100.0 * k - much_o) * k;
                }
                for (c, k) in on(|q| &q.fill) {
                    fill = fill.map(|f| f.mix(ink(&c.at(t), 1.0), k));
                }
                if let Some(p) = p
                    && much_o > 0.002
                    && tr.sx * tr.sy - tr.kx * tr.ky != 0.0
                {
                    self.letter(p, s, fill, tr.pre_translate(-long / 2.0 - mx, -my).pre_scale(*k, *k), to, clip, o * much_o.min(1.0), *k);
                }
                x += long + wider(much);
            }
        }
    }
    #[allow(clippy::too_many_arguments)]
    fn letter(&self, p: &sk::Path, s: &Say, fill: Option<Ink>, m: Transform, to: &mut sk::Pixmap, clip: Option<&sk::Mask>, o: f32, k: f32) {
        if let Some(c) = fill {
            to.fill_path(p, &raster::paint(faint(c, o)), sk::FillRule::Winding, m, clip);
        }
        if let Some((c, w)) = s.line {
            to.stroke_path(p, &raster::paint(faint(c, o)), &sk::Stroke { width: w / k, line_join: sk::LineJoin::Round, ..Default::default() }, m, clip);
        }
    }

    /// It moves at all.
    pub fn moves(&self) -> bool {
        fn some(i: &[Item]) -> bool {
            let tr = |t: &Trans| [&t.a, &t.p, &t.s, &t.r, &t.o, &t.sk].iter().any(|p| p.moves()) || t.apart.as_ref().is_some_and(|(x, y)| x.moves() || y.moves());
            let c = |c: &Colour| match c {
                Colour::One(p) => p.moves(),
                Colour::Fade(f) => [&f.s, &f.e, &f.k, &f.h, &f.a].iter().any(|p| p.moves()),
            };
            i.iter().any(|i| match i {
                Item::Group(i, t) => tr(t) || some(i),
                Item::Rect { p, s, r, .. } => p.moves() || s.moves() || r.moves(),
                Item::Oval { p, s, .. } => p.moves() || s.moves(),
                Item::Star { p, n, r, or, os, ir, is, .. } => [p, n, r, or, os, ir, is].iter().any(|p| p.moves()),
                Item::Path { k, .. } => matches!(k, Prop::Keys(k, _) if k.len() > 1),
                Item::Fill { c: q, o, .. } => c(q) || o.moves(),
                Item::Line { c: q, o, l } => c(q) || o.moves() || l.w.moves() || l.dash.iter().any(|d| d.1.moves()),
                Item::Trim { s, e, o } => s.moves() || e.moves() || o.moves(),
                Item::Repeat { n, from, tr: q, so, eo, .. } => n.moves() || from.moves() || so.moves() || eo.moves() || tr(q),
                Item::Round(r) => r.moves(),
            })
        }
        self.layers.iter().chain(self.comps.values().flatten()).any(|l| {
            let t = &l.tr;
            [&t.a, &t.p, &t.s, &t.r, &t.o, &t.sk].iter().any(|p| p.moves())
                || t.apart.as_ref().is_some_and(|(x, y)| x.moves() || y.moves())
                || (l.ip > self.from && l.ip < self.to)
                || l.op < self.to
                || matches!(&l.what, What::Shapes(s) if some(s))
                || matches!(&l.what, What::Text(w) if w.moments.len() > 1 || w.ways.iter().any(Way::moves))
                || l.masks.iter().any(|m| matches!(&m.k, Prop::Keys(k, _) if k.len() > 1) || m.o.moves())
        })
    }
}

fn faint(c: Ink, o: f32) -> Ink {
    Ink(c.0, c.1, c.2, (c.3 as f32 * o).round() as u8)
}

fn blend(n: u8) -> sk::BlendMode {
    use sk::BlendMode::*;
    [SourceOver, Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn, HardLight, SoftLight, Difference, Exclusion, Hue, Saturation, Color, Luminosity, Plus]
        .get(n as usize)
        .copied()
        .unwrap_or(SourceOver)
}

fn mask(all: &[Mask], t: f32, m: Transform, w: u32, h: u32) -> sk::Mask {
    let mut out = sk::Mask::new(w, h).expect("a picture of this size is there already");
    if matches!(all[0].how, 's' | 'i') {
        out.data_mut().fill(255);
    }
    for q in all {
        let mut one = sk::Mask::new(w, h).expect("a picture of this size is there already");
        if let Some(p) = path(&q.k.at(t), false) {
            one.fill_path(&p, sk::FillRule::Winding, true, m);
        }
        let k = (q.o.n(t) / 100.0).clamp(0.0, 1.0);
        for (d, c) in out.data_mut().iter_mut().zip(one.data()) {
            let c = if q.not { 255 - c } else { *c } as f32 / 255.0 * k;
            let v = *d as f32 / 255.0;
            let v = match q.how {
                's' => v * (1.0 - c),
                'i' => v * c,
                'l' => v.max(c),
                'd' => v.min(c),
                'f' => (v - c).abs(),
                _ => v + c - v * c,
            };
            *d = (v * 255.0).round() as u8;
        }
    }
    out
}

fn path(b: &Bez, back: bool) -> Option<sk::Path> {
    let n = b.v.len();
    if n == 0 {
        return None;
    }
    let mut o = PathBuilder::new();
    o.move_to(b.v[0][0], b.v[0][1]);
    let mut go = |a: &[f32; 6], z: &[f32; 6], out: usize, into: usize| {
        if a[out..out + 2] == [0.0, 0.0] && z[into..into + 2] == [0.0, 0.0] {
            o.line_to(z[0], z[1]);
        } else {
            o.cubic_to(a[0] + a[out], a[1] + a[out + 1], z[0] + z[into], z[1] + z[into + 1], z[0], z[1]);
        }
    };
    if back {
        let order: Vec<usize> = std::iter::once(0).chain((1..n).rev()).collect();
        for i in 1..n {
            // an open one is walked from its end, which only matters for the part that is drawn of it
            go(&b.v[order[i - 1]], &b.v[order[i]], 2, 4);
        }
        if b.closed && n > 1 {
            go(&b.v[order[n - 1]], &b.v[0], 2, 4);
        }
    } else {
        for i in 1..n {
            go(&b.v[i - 1], &b.v[i], 4, 2);
        }
        if b.closed && n > 1 {
            go(&b.v[n - 1], &b.v[0], 4, 2);
        }
    }
    if b.closed {
        o.close();
    }
    o.finish()
}

/// Takes the corners off an outline.
fn rounded(b: &Bez, r: f32) -> Bez {
    let n = b.v.len();
    if r <= 0.0 || n < 3 {
        return b.clone();
    }
    let sharp = |q: &[f32; 6]| q[2..].iter().all(|v| v.abs() < 1e-3);
    let mut out = Bez { v: Vec::with_capacity(n * 2), closed: b.closed };
    for (i, q) in b.v.iter().enumerate() {
        if !sharp(q) || (!b.closed && (i == 0 || i == n - 1)) {
            out.v.push(*q);
            continue;
        }
        let near = |p: &[f32; 6]| {
            let (dx, dy) = (p[0] - q[0], p[1] - q[1]);
            let d = dx.hypot(dy).max(1e-6);
            let k = (d / 2.0).min(r) / d;
            (dx * k, dy * k)
        };
        let (a, z) = (near(&b.v[(i + n - 1) % n]), near(&b.v[(i + 1) % n]));
        const K: f32 = 0.5519;
        out.v.push([q[0] + a.0, q[1] + a.1, 0.0, 0.0, -a.0 * K, -a.1 * K]);
        out.v.push([q[0] + z.0, q[1] + z.1, -z.0 * K, -z.1 * K, 0.0, 0.0]);
    }
    out
}

/// Something to be painted: an outline and with what. `t` brings it to the place of the group it is in.
#[derive(Clone)]
struct Cmd {
    p: sk::Path,
    t: Transform,
    ink: sk::Shader<'static>,
    o: f32,
    how: How,
}
#[derive(Clone)]
enum How {
    Fill(sk::FillRule),
    Line(sk::Stroke),
}
impl Cmd {
    fn paint(&self, to: &mut sk::Pixmap, m: Transform, o: f32, clip: Option<&sk::Mask>) {
        let mut shader = self.ink.clone();
        shader.apply_opacity((self.o * o).clamp(0.0, 1.0));
        let p = sk::Paint { shader, anti_alias: true, ..Default::default() };
        let t = m.pre_concat(self.t);
        match &self.how {
            How::Fill(r) => to.fill_path(&self.p, &p, *r, t, clip),
            How::Line(s) => to.stroke_path(&self.p, &p, s, t, clip),
        }
    }
}

/// What changes the outlines before they are painted.
#[derive(Clone, Copy)]
enum Change {
    Trim(f32, f32),
    Round(f32),
}

fn trimmed(p: sk::Path, a: f32, b: f32) -> Option<sk::Path> {
    if b - a >= 0.9999 {
        return Some(p);
    }
    let b0 = p.bounds();
    let fine = (b0.width().max(b0.height()) / 1500.0).max(0.005);
    let start = a - a.floor();
    let end = start + (b - a);
    if end <= 1.0 {
        return raster::part(&p, start, end, fine);
    }
    let (x, y) = (raster::part(&p, start, 1.0, fine), raster::part(&p, 0.0, end - 1.0, fine));
    let mut o = PathBuilder::new();
    let one = x.is_some()
        && y.is_some()
        && p.segments().filter(|s| matches!(s, sk::PathSegment::MoveTo(_))).count() == 1
        && p.segments().any(|s| matches!(s, sk::PathSegment::Close));
    if let Some(x) = &x {
        o.push_path(x);
    }
    if let Some(y) = &y {
        // over the seam of a closed outline it goes on as one line
        for s in y.segments() {
            match s {
                sk::PathSegment::MoveTo(q) if !one => o.move_to(q.x, q.y),
                sk::PathSegment::MoveTo(q) | sk::PathSegment::LineTo(q) => o.line_to(q.x, q.y),
                _ => {}
            }
        }
    }
    o.finish()
}

/// Goes through a group from the front to the back. Gives its outlines in its own space; what is to be painted goes to `cmds`, the front first.
fn draw(all: &[Item], t: f32, later: &[Change], cmds: &mut Vec<Cmd>, deep: usize) -> Vec<sk::Path> {
    let mut out: Vec<sk::Path> = vec![];
    if deep > DEEP * 2 {
        return out;
    }
    let first = cmds.len();
    // changes stand below the outlines they change
    let after = |i: usize| -> Vec<Change> {
        let own = all[i + 1..].iter().filter_map(|c| match c {
            Item::Trim { s, e, o } => {
                let (s, e, o) = ((s.n(t) / 100.0).clamp(0.0, 1.0), (e.n(t) / 100.0).clamp(0.0, 1.0), o.n(t) / 360.0);
                Some(Change::Trim(s.min(e) + o, s.max(e) + o))
            }
            Item::Round(r) => Some(Change::Round(r.n(t))),
            _ => None,
        });
        own.chain(later.iter().copied()).collect()
    };
    let change = |mut b: Bez, back: bool, i: usize| -> Option<sk::Path> {
        let c = after(i);
        for c in &c {
            if let Change::Round(r) = c {
                b = rounded(&b, *r);
            }
        }
        let mut p = path(&b, back)?;
        for c in &c {
            if let Change::Trim(a, b) = c {
                p = trimmed(p, *a, *b)?;
            }
        }
        Some(p)
    };
    for (i, item) in all.iter().enumerate() {
        match item {
            Item::Group(inner, tr) => {
                let n = cmds.len();
                let p = draw(inner, t, &after(i), cmds, deep + 1);
                let (m, o) = (tr.at(t), tr.seen(t));
                for c in &mut cmds[n..] {
                    c.t = m.pre_concat(c.t);
                    c.o *= o;
                }
                out.extend(p.into_iter().filter_map(|p| p.transform(m)));
            }
            Item::Rect { p, s, r, back } => {
                let ((x, y), (w, h)) = (p.xy(t), s.xy(t));
                let (w, h) = (w / 2.0, h / 2.0);
                let b = Bez { v: [(w, -h), (w, h), (-w, h), (-w, -h)].map(|(a, b)| [x + a, y + b, 0.0, 0.0, 0.0, 0.0]).to_vec(), closed: true };
                out.extend(change(rounded(&b, r.n(t).min(w.abs()).min(h.abs())), *back, i));
            }
            Item::Oval { p, s, back } => {
                let ((x, y), (w, h)) = (p.xy(t), s.xy(t));
                let (w, h) = (w / 2.0, h / 2.0);
                const K: f32 = 0.5519;
                let v = vec![
                    [x, y - h, -w * K, 0.0, w * K, 0.0],
                    [x + w, y, 0.0, -h * K, 0.0, h * K],
                    [x, y + h, w * K, 0.0, -w * K, 0.0],
                    [x - w, y, 0.0, h * K, 0.0, -h * K],
                ];
                out.extend(change(Bez { v, closed: true }, *back, i));
            }
            Item::Star { flat, p, n, r, or, os, ir, is, back } => {
                let (x, y) = p.xy(t);
                let corners = (n.n(t).floor().clamp(3.0, 400.0)) as usize;
                let n = if *flat { corners } else { corners * 2 };
                let step = std::f32::consts::TAU / n as f32;
                let mut b = Bez { v: Vec::with_capacity(n), closed: true };
                for i in 0..n {
                    let outer = *flat || i % 2 == 0;
                    let (rad, round) = if outer { (or.n(t), os.n(t) / 100.0) } else { (ir.n(t), is.n(t) / 100.0) };
                    let a = -std::f32::consts::FRAC_PI_2 + r.n(t).to_radians() + i as f32 * step;
                    let (s, c) = a.sin_cos();
                    let k = std::f32::consts::TAU * rad / (n as f32 * if *flat { 4.0 } else { 2.0 }) * round;
                    b.v.push([x + rad * c, y + rad * s, s * k, -c * k, -s * k, c * k]);
                }
                out.extend(change(b, *back, i));
            }
            Item::Path { k, back } => out.extend(change(k.at(t), *back, i)),
            Item::Fill { c, o, wind } => {
                if let (Some(p), Some(ink)) = (joined(&out), c.ink(t)) {
                    let rule = if *wind { sk::FillRule::Winding } else { sk::FillRule::EvenOdd };
                    cmds.push(Cmd { p, t: Transform::identity(), ink, o: (o.n(t) / 100.0).clamp(0.0, 1.0), how: How::Fill(rule) });
                }
            }
            Item::Line { c, o, l } => {
                let width = l.w.n(t);
                if width <= 0.0 {
                    continue;
                }
                let mut d: Vec<f32> = l.dash.iter().filter(|d| d.0 != 'o').map(|d| d.1.n(t).max(0.0)).collect();
                if d.len() % 2 == 1 {
                    d.extend(d.clone());
                }
                let shift = l.dash.iter().find(|d| d.0 == 'o').map_or(0.0, |d| d.1.n(t));
                let dash = if d.is_empty() { None } else { sk::StrokeDash::new(d, shift) };
                if let (Some(p), Some(ink)) = (joined(&out), c.ink(t)) {
                    let how = How::Line(sk::Stroke { width, line_cap: l.cap, line_join: l.join, miter_limit: l.miter.max(1.0), dash });
                    cmds.push(Cmd { p, t: Transform::identity(), ink, o: (o.n(t) / 100.0).clamp(0.0, 1.0), how });
                }
            }
            Item::Repeat { n, from, tr, so, eo, above } => {
                let n = n.n(t).round().clamp(0.0, 200.0) as usize;
                let (one, from) = (Trans::step(tr, t), from.n(t));
                let (paths, made) = (std::mem::take(&mut out), cmds.split_off(first));
                let mut rows = vec![];
                for i in 0..n {
                    let k = i as f32 + from;
                    let m = one(k);
                    let f = if n > 1 { i as f32 / (n - 1) as f32 } else { 0.0 };
                    let o = ((so.n(t) + (eo.n(t) - so.n(t)) * f) / 100.0).clamp(0.0, 1.0);
                    rows.push(made.iter().map(|c| Cmd { t: m.pre_concat(c.t), o: c.o * o, ..c.clone() }).collect::<Vec<_>>());
                    out.extend(paths.iter().filter_map(|p| p.clone().transform(m)));
                }
                if *above {
                    rows.reverse();
                }
                cmds.extend(rows.into_iter().flatten());
            }
            Item::Trim { .. } | Item::Round(_) => {}
        }
    }
    out
}

impl Trans {
    /// The `k`th copy of something that is repeated: moved, turned and sized `k` times.
    fn step(&self, t: f32) -> impl Fn(f32) -> Transform {
        let ((ax, ay), (x, y), (sx, sy), r) = (self.a.xy(t), self.apart.as_ref().map_or_else(|| self.p.xy(t), |(x, y)| (x.n(t), y.n(t))), self.s.xy(t), self.r.n(t));
        move |k| {
            let part = |f: f32| {
                let size = |s: f32| (s / 100.0).max(0.0).powf(f);
                Transform::from_translate(x * f + ax, y * f + ay).pre_concat(Transform::from_rotate(r * f)).pre_scale(size(sx), size(sy)).pre_translate(-ax, -ay)
            };
            let (whole, rest) = (k.floor(), k - k.floor());
            let mut m = part(rest);
            for _ in 0..whole.abs().min(400.0) as usize {
                m = if whole > 0.0 { part(1.0) } else { part(1.0).invert().unwrap_or_default() }.pre_concat(m);
            }
            m
        }
    }
}

fn joined(p: &[sk::Path]) -> Option<sk::Path> {
    match p {
        [] => None,
        [one] => Some(one.clone()),
        _ => {
            let mut b = PathBuilder::new();
            p.iter().for_each(|p| b.push_path(p));
            b.finish()
        }
    }
}

impl Colour {
    fn ink(&self, t: f32) -> Option<sk::Shader<'static>> {
        let f = match self {
            Colour::One(c) => {
                let c = ink(&c.at(t), 1.0);
                return Some(sk::Shader::SolidColor(sk::Color::from_rgba8(c.0, c.1, c.2, 255)));
            }
            Colour::Fade(f) => f,
        };
        let v = f.k.at(t);
        let n = f.n.min(v.len() / 4);
        let colours: Vec<[f32; 4]> = v[..n * 4].as_chunks::<4>().0.to_vec();
        let clear: Vec<[f32; 2]> = v[n * 4..].as_chunks::<2>().0.to_vec();
        let mut at: Vec<f32> = colours.iter().map(|c| c[0]).chain(clear.iter().map(|c| c[0])).collect();
        at.sort_by(f32::total_cmp);
        at.dedup();
        let near = |p: f32, n: usize, get: &dyn Fn(usize) -> (f32, [f32; 3])| {
            let i = (0..n).take_while(|i| get(*i).0 <= p).count();
            let (a, b) = (get(i.saturating_sub(1).min(n - 1)), get(i.min(n - 1)));
            let k = if b.0 > a.0 { ((p - a.0) / (b.0 - a.0)).clamp(0.0, 1.0) } else { 0.0 };
            std::array::from_fn::<f32, 3, _>(|j| a.1[j] + (b.1[j] - a.1[j]) * k)
        };
        if colours.is_empty() {
            return None;
        }
        let stops: Vec<_> = at
            .into_iter()
            .filter_map(|p| {
                let c = near(p, colours.len(), &|i| (colours[i][0], [colours[i][1], colours[i][2], colours[i][3]])).map(|v| v.clamp(0.0, 1.0));
                let a = if clear.is_empty() { 1.0 } else { near(p, clear.len(), &|i| (clear[i][0], [clear[i][1]; 3]))[0].clamp(0.0, 1.0) };
                Some(sk::GradientStop::new(p.clamp(0.0, 1.0), sk::Color::from_rgba(c[0], c[1], c[2], a)?))
            })
            .collect();
        let (s, e) = (f.s.xy(t), f.e.xy(t));
        let (a, b) = (Point::from_xy(s.0, s.1), Point::from_xy(e.0, e.1));
        if f.round {
            let r = a.distance(b).max(0.01);
            let (h, turn) = ((f.h.n(t) / 100.0).clamp(-0.99, 0.99), f.a.n(t).to_radians());
            let dir = (e.1 - s.1).atan2(e.0 - s.0) + turn;
            let inner = Point::from_xy(s.0 + dir.cos() * h * r, s.1 + dir.sin() * h * r);
            sk::RadialGradient::new(inner, 0.0, a, r, stops, sk::SpreadMode::Pad, Transform::identity())
        } else {
            sk::LinearGradient::new(a, b, stops, sk::SpreadMode::Pad, Transform::identity())
        }
    }
}

// ------------------------------------------------------------------------------------------------ files that were read

type Kept = Vec<(PathBuf, u64, Arc<Film>)>;
static KEPT: Mutex<Kept> = Mutex::new(vec![]);

/// The film in this file. The last few are kept.
pub fn open(path: &Path) -> Result<Arc<Film>, String> {
    let stamp = crate::store::changed(path);
    if let Some(k) = KEPT.lock().unwrap().iter().find(|k| k.0 == path && k.1 == stamp) {
        return Ok(k.2.clone());
    }
    let f = Arc::new(Film::read(path)?);
    let mut k = KEPT.lock().unwrap();
    k.retain(|k| k.0 != path);
    k.insert(0, (path.into(), stamp, f.clone()));
    k.truncate(4);
    Ok(f)
}

#[cfg(test)]
pub mod tests {
    use super::*;
    use serde_json::json;

    pub fn sample() -> Value {
        json!({"v": "5.7.4", "fr": 25, "ip": 0, "op": 50, "w": 100, "h": 100, "assets": [
            {"id": "dot", "layers": [{"ty": 4, "ip": 0, "op": 100, "st": 0, "ks": {}, "shapes": [
                {"ty": "el", "p": {"k": [10, 10]}, "s": {"k": [20, 20]}}, {"ty": "fl", "c": {"k": [0, 0, 1, 1]}, "o": {"k": 100}}]}]}
        ], "layers": [
            {"ty": 4, "nm": "Bar", "ind": 1, "ip": 0, "op": 50, "ks": {"p": {"a": 1, "k": [{"t": 0, "s": [10, 20], "i": {"x": [1], "y": [1]}, "o": {"x": [0], "y": [0]}}, {"t": 40, "s": [90, 20]}]}},
             "shapes": [{"ty": "gr", "it": [{"ty": "rc", "p": {"k": [0, 0]}, "s": {"k": [10, 20]}, "r": {"k": 0}}, {"ty": "fl", "c": {"k": [1, 0, 0]}, "o": {"k": 100}}, {"ty": "tr", "o": {"k": 50}}]}]},
            {"ty": 0, "nm": "Balls", "ind": 2, "refId": "dot", "w": 15, "h": 100, "ip": 0, "op": 50, "st": 0, "ks": {"p": {"k": [40, 60]}}},
            {"ty": 3, "nm": "Null", "ind": 3, "ks": {}},
            {"ty": 4, "nm": "Late", "ind": 4, "ip": 30, "op": 50, "ks": {"o": {"k": 100}}, "shapes": [
                {"ty": "rc", "p": {"k": [5, 95]}, "s": {"k": [10, 10]}, "r": {"k": 0}}, {"ty": "gf", "o": {"k": 100}, "t": 1, "s": {"k": [0, 0]}, "e": {"k": [10, 0]},
                 "g": {"p": 2, "k": {"k": [0, 0, 1, 0, 1, 0, 0, 1]}}}]},
            {"ty": 1, "nm": "Paper", "ind": 5, "sw": 100, "sh": 100, "sc": "#ffffff", "ip": 0, "op": 50, "ks": {}}
        ]})
    }
    fn at(p: &Pic, x: u32, y: u32) -> [u8; 4] {
        p.px[((y * p.w + x) * 4) as usize..][..4].try_into().unwrap()
    }
    const ALL: [f32; 4] = [0.0, 0.0, 1.0, 1.0];

    /// Pictures of real files for a comparison with another player: SALT_LOTTIE is a folder of them, the pictures go into its folder `ours`.
    #[test]
    fn draws_real_files() {
        let Ok(dir) = std::env::var("SALT_LOTTIE") else { return };
        let dir = Path::new(&dir);
        std::fs::create_dir_all(dir.join("ours")).unwrap();
        for f in std::fs::read_dir(dir).unwrap().flatten().map(|f| f.path()).filter(|f| f.extension().is_some_and(|e| e == "json" || e == "lottie")) {
            let name = f.file_stem().unwrap().to_string_lossy().into_owned();
            let t = std::time::Instant::now();
            let film = match Film::read(&f) {
                Ok(f) => f,
                Err(e) => {
                    println!("{name}: {e}");
                    continue;
                }
            };
            let k = (480.0 / film.w.max(film.h)).min(1.0);
            let (w, h) = ((film.w * k).round() as u32, (film.h * k).round() as u32);
            let read = t.elapsed();
            let t = std::time::Instant::now();
            for n in 0..6 {
                let at = (film.from + (film.to - film.from) * (n as f32 + 0.5) / 6.0).floor();
                let p = film.draw(at, w, h, ALL, None).unwrap();
                std::fs::write(dir.join("ours").join(format!("{name}-{n}.png")), p.png().unwrap()).unwrap();
            }
            println!("{name}: {w} × {h}, {} parts, read {read:?}, six pictures {:?}", film.parts().len(), t.elapsed());
        }
    }

    #[test]
    fn plays() {
        let f = Film::parse(&sample(), |_| None).unwrap();
        assert_eq!((f.ms(), f.moves(), f.at(1000), f.at(2040)), (2000, true, 25.0, 1.0));
        let p = f.draw(0.0, 100, 100, ALL, None).unwrap();
        // half red over white, a blue ball that is cut off by its own page, nothing yet at the bottom
        assert_eq!((at(&p, 10, 20), at(&p, 50, 70), at(&p, 57, 70), at(&p, 5, 95)), ([255, 127, 127, 255], [0, 0, 255, 255], [255; 4], [255; 4]));
        let p = f.draw(20.0, 100, 100, ALL, None).unwrap();
        assert_eq!((at(&p, 50, 20), at(&p, 10, 20)), ([255, 127, 127, 255], [255; 4]));
        let p = f.draw(35.0, 100, 100, ALL, None).unwrap();
        assert!(at(&p, 1, 95)[1] > 200 && at(&p, 8, 95)[2] > 200, "{:?}", at(&p, 1, 95));
        assert_eq!(f.parts().iter().map(|p| p.1).collect::<Vec<_>>(), ["Paper", "Late", "Balls", "Bar"]);
        let b = f.reach(1).unwrap();
        assert!((0.3..=0.4).contains(&b[0]) && (0.55..0.62).contains(&b[2]) && b[1] > 0.5 && b[3] < 0.9, "{b:?}");
        let p = f.draw(0.0, 30, 30, b, Some(1)).unwrap();
        assert!(at(&p, 15, 15) == [0, 0, 255, 255] && at(&p, 0, 0)[3] == 0);
    }

    #[test]
    fn changes_outlines() {
        let shape = |more: Value| {
            let mut v = vec![
                json!({"ty": "sh", "ks": {"k": {"c": true, "v": [[10, 10], [90, 10], [90, 90], [10, 90]], "i": [[0, 0], [0, 0], [0, 0], [0, 0]], "o": [[0, 0], [0, 0], [0, 0], [0, 0]]}}}),
            ];
            v.extend(more.as_array().unwrap().clone());
            let f = json!({"fr": 10, "ip": 0, "op": 10, "w": 100, "h": 100, "layers": [{"ty": 4, "ip": 0, "op": 10, "ks": {}, "shapes": v}]});
            Film::parse(&f, |_| None).unwrap().draw(0.0, 100, 100, ALL, None).unwrap()
        };
        let line = json!({"ty": "st", "c": {"k": [0, 0, 0]}, "o": {"k": 100}, "w": {"k": 6}, "lc": 1});
        // a quarter of the outline, pushed on by half a side
        let p = shape(json!([{"ty": "tm", "s": {"k": 0}, "e": {"k": 25}, "o": {"k": 45}}, line]));
        assert!(at(&p, 30, 10)[3] == 0 && at(&p, 70, 10)[3] == 255 && at(&p, 90, 30)[3] == 255 && at(&p, 90, 70)[3] == 0);
        // over the seam
        let p = shape(json!([{"ty": "tm", "s": {"k": 0}, "e": {"k": 25}, "o": {"k": -45}}, line]));
        assert!(at(&p, 30, 10)[3] == 255 && at(&p, 10, 30)[3] == 255 && at(&p, 70, 10)[3] == 0 && at(&p, 10, 70)[3] == 0);
        let p = shape(json!([{"ty": "rd", "r": {"k": 30}}, {"ty": "fl", "c": {"k": [0, 0, 0]}, "o": {"k": 100}}]));
        assert!(at(&p, 13, 13)[3] == 0 && at(&p, 50, 12)[3] == 255);
        // three small copies side by side, each half as clear as the one before
        let small = json!([{"ty": "gr", "it": [{"ty": "el", "p": {"k": [10, 50]}, "s": {"k": [16, 16]}}, {"ty": "fl", "c": {"k": [0, 1, 0]}, "o": {"k": 100}}, {"ty": "tr"}]},
            {"ty": "rp", "c": {"k": 3}, "o": {"k": 0}, "tr": {"p": {"k": [30, 0]}, "so": {"k": 100}, "eo": {"k": 0}}}]);
        let p = shape(small);
        assert!(at(&p, 10, 50)[3] == 255 && (120..136).contains(&at(&p, 40, 50)[3]) && at(&p, 70, 50)[3] == 0, "{:?} {:?}", at(&p, 40, 50), at(&p, 70, 50));
    }

    #[test]
    fn masks_and_veils() {
        let square = |x: f32, w: f32| json!({"k": {"c": true, "v": [[x, 0], [x + w, 0], [x + w, 100], [x, 100]], "i": [[0, 0], [0, 0], [0, 0], [0, 0]], "o": [[0, 0], [0, 0], [0, 0], [0, 0]]}});
        let solid = |c: &str| json!({"ty": 1, "sw": 100, "sh": 100, "sc": c, "ip": 0, "op": 10, "ks": {}});
        let with = |mut a: Value, b: Value| {
            a.as_object_mut().unwrap().extend(b.as_object().unwrap().clone());
            a
        };
        let film = |l: Vec<Value>| {
            Film::parse(&json!({"fr": 10, "ip": 0, "op": 10, "w": 100, "h": 100, "layers": l}), |_| None).unwrap().draw(0.0, 100, 100, ALL, None).unwrap()
        };
        let m = json!({"masksProperties": [{"mode": "a", "pt": square(0.0, 60.0), "o": {"k": 100}}, {"mode": "s", "pt": square(20.0, 20.0), "o": {"k": 100}}]});
        let p = film(vec![with(solid("#ff0000"), m)]);
        assert_eq!([10, 30, 50, 80].map(|x| at(&p, x, 50)[3]), [255, 0, 255, 0]);
        // the layer above cuts the one below it to its own shape, or to everything beside it
        let half = with(solid("#000000"), json!({"td": 1, "masksProperties": [{"mode": "a", "pt": square(0.0, 50.0), "o": {"k": 100}}]}));
        for (kind, want) in [(1, [255, 0]), (2, [0, 255])] {
            let p = film(vec![half.clone(), with(solid("#00ff00"), json!({"tt": kind}))]);
            assert_eq!([at(&p, 20, 50)[3], at(&p, 80, 50)[3]], want, "{kind}");
        }
    }

    #[test]
    fn begins_again() {
        let p = |code: &str| value(&json!({"a": 1, "k": [{"t": 10, "s": [0]}, {"t": 20, "s": [10]}, {"t": 30, "s": [40]}], "x": code}), &[0.0]);
        let at = |p: &Nums, t: f32| p.n(t).round();
        let c = p("var $bm_rt;\n$bm_rt = loopOut('cycle');");
        assert_eq!((at(&c, 5.0), at(&c, 25.0), at(&c, 30.0), at(&c, 35.0), at(&c, 55.0)), (0.0, 25.0, 40.0, 5.0, 5.0));
        let c = p("loopOut(\"pingpong\", 1)");
        assert_eq!((at(&c, 32.0), at(&c, 38.0), at(&c, 42.0)), (34.0, 16.0, 16.0));
        let c = p("$bm_rt = loopOut('offset');");
        assert_eq!((at(&c, 35.0), at(&c, 55.0)), (45.0, 85.0));
        let c = p("loopIn()");
        assert_eq!((at(&c, 5.0), at(&c, -5.0), at(&c, 40.0)), (25.0, 5.0, 40.0));
        // anything else stands still at what is written down
        let c = p("time * 90");
        assert_eq!((at(&c, 5.0), at(&c, 100.0)), (0.0, 40.0));
        assert!(coded(&json!([{"ks": {"r": {"k": 0, "x": "time * 90"}}}])));
        assert!(!coded(&json!([{"ks": {"r": {"k": 0, "x": "loopOut()"}, "p": {"x": {"k": 1}, "y": {"k": 1}}}, "ef": [{"v": {"k": 1, "x": "value"}}]}])));
    }

    #[test]
    fn small_things() {
        assert_eq!(base64("SGk h\nPz8/"), b"Hi!???");
        assert!(Film::parse(&json!({"layers": []}), |_| None).is_err());
        // a bent way: halfway along it is not halfway across
        let p = along([0.0, 0.0], [0.0, 50.0, 0.0, 50.0], [100.0, 0.0], 0.5);
        assert!((p[0] - 50.0).abs() < 0.5 && p[1] > 30.0, "{p:?}");
        let old = prop(&json!({"a": 1, "k": [{"t": 0, "s": [0], "e": [10]}, {"t": 10, "s": [10], "e": [30], "h": 1}, {"t": 20}]}), nums).unwrap();
        assert_eq!([old.n(5.0), old.n(15.0), old.n(25.0)], [5.0, 10.0, 30.0]);
    }
}
