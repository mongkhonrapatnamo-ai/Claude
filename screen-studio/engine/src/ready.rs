//! Ready-made widgets. Each one is a recipe that makes an ordinary design out of a size, a look and what the user puts in, so the studio can open and change it like any other.

use crate::{
    doc::*,
    fonts::{self, Type},
    live::{self, Facts},
    store, words,
};
use serde_json::{Value, json};

// ------------------------------------------------------------------------------------------------ looks

pub struct Style {
    pub key: &'static str,
    /// one or two colours of the card; none = the words stand on the wallpaper
    card: &'static [u32],
    ink: u32,
    soft: u32,
    /// rings and bars that are not filled yet
    faint: u32,
    accent: u32,
    second: u32,
}
const fn style(key: &'static str, card: &'static [u32], [ink, soft, faint, accent, second]: [u32; 5]) -> Style {
    Style { key, card, ink, soft, faint, accent, second }
}
pub static STYLES: [Style; 8] = [
    style("white", &[0xffffffff], [0xff10151c, 0xff58626f, 0xffe6eaef, 0xff0068b0, 0xffff7657]),
    style("clear", &[], [0xffffffff, 0xe8ffffff, 0x4dffffff, 0xffffffff, 0xffffd2c4]),
    style("mist", &[0xb8ffffff], [0xff10151c, 0xff3b4551, 0x2910151c, 0xff005a99, 0xffe8532f]),
    style("sea", &[0xff1583cf, 0xff063e6d], [0xffffffff, 0xffcbe6f8, 0x40ffffff, 0xffffffff, 0xffffb39e]),
    style("ink", &[0xff10151c], [0xffffffff, 0xffa9b4c0, 0xff2c3540, 0xff5bb8f0, 0xffff8a6e]),
    style("sand", &[0xfffbf4e8], [0xff3a2a1c, 0xff85705b, 0xffebdfcb, 0xffc05a32, 0xff6e8b57]),
    style("rose", &[0xffffe9e4], [0xff4a1f1a, 0xff95625a, 0xfff7cfc6, 0xffd84f33, 0xff8c4a8e]),
    style("mint", &[0xffe6f5ef], [0xff12362b, 0xff557a6e, 0xffc7e4d9, 0xff17896a, 0xffe07a38]),
];
impl Style {
    pub fn accent(&self) -> Ink {
        argb(self.accent)
    }
    /// Colours that stand for it on a button: the card and what is written on it.
    pub fn face(&self) -> ([Ink; 2], Ink) {
        let c = |i: usize| self.card.get(i).or(self.card.first()).map_or(Ink(120, 150, 175, 255), |c| argb(*c));
        ([c(0), c(1)], argb(if self.key == "ink" || self.key == "sea" || self.key == "clear" { self.ink } else { self.accent }))
    }
}
const fn argb(v: u32) -> Ink {
    Ink((v >> 16) as u8, (v >> 8) as u8, v as u8, (v >> 24) as u8)
}

/// How a widget looks.
#[derive(Clone, Debug, PartialEq)]
pub struct Look {
    pub style: usize,
    pub accent: Option<Ink>,
    pub font: String,
    /// corners, 0..1
    pub round: f32,
    pub thai: bool,
}
impl Default for Look {
    fn default() -> Self {
        Look { style: 0, accent: None, font: String::new(), round: 0.5, thai: false }
    }
}

/// What the user puts in.
#[derive(Clone, Debug, PartialEq)]
pub struct Own {
    pub title: String,
    /// year, month, day
    pub date: (i32, i32, i32),
    /// numbers in [PLACES]
    pub places: Vec<usize>,
    /// package and name
    pub apps: Vec<(String, String)>,
    /// file in assets/
    pub photo: String,
    pub scene: &'static str,
    /// a second hand
    pub hand: bool,
    /// 12 instead of 24 hours
    pub twelve: bool,
    /// names under the apps
    pub names: bool,
    /// the apps' own pictures instead of our drawings
    pub real: bool,
    /// on an icon: "" = the drawing that suits the app, "abc" = letters, "own" = its own picture, otherwise the name of a drawing
    pub glyph: String,
}
impl Default for Own {
    fn default() -> Self {
        let now = live::facts().now;
        Own {
            title: String::new(),
            date: (now.y.max(2026) + 1, 1, 1),
            places: vec![0, 1, 2],
            apps: vec![],
            photo: String::new(),
            scene: "town",
            hand: true,
            twelve: false,
            names: true,
            real: false,
            glyph: String::new(),
        }
    }
}

/// What a widget was made from: enough to make it again in another look.
#[derive(Clone, Debug, Default, PartialEq)]
pub struct Made {
    pub key: String,
    pub size: String,
    pub look: Look,
    pub own: Own,
}
impl Made {
    pub fn text(&self) -> String {
        let (l, o) = (&self.look, &self.own);
        json!({
            "key": self.key, "size": self.size,
            "style": STYLES[l.style.min(STYLES.len() - 1)].key, "accent": l.accent, "font": l.font, "round": l.round, "thai": l.thai,
            "title": o.title, "date": o.date, "places": o.places.iter().filter_map(|p| PLACES.get(*p)).map(|p| p.0).collect::<Vec<_>>(), "apps": o.apps,
            "photo": o.photo, "scene": o.scene, "hand": o.hand, "twelve": o.twelve, "names": o.names, "real": o.real, "glyph": o.glyph,
        })
        .to_string()
    }
    /// What is missing or unknown is as usual.
    pub fn read(s: &str) -> Option<Made> {
        let v: Value = serde_json::from_str(s).ok()?;
        let t = |k: &str| v[k].as_str().unwrap_or_default().to_string();
        let is = |k: &str, usual: bool| v[k].as_bool().unwrap_or(usual);
        let u = Own::default();
        let places: Vec<usize> = v["places"].as_array().into_iter().flatten().filter_map(|z| PLACES.iter().position(|p| Some(p.0) == z.as_str())).collect();
        Some(Made {
            key: t("key"),
            size: t("size"),
            look: Look {
                style: STYLES.iter().position(|s| Some(s.key) == v["style"].as_str()).unwrap_or(0),
                accent: serde_json::from_value(v["accent"].clone()).unwrap_or_default(),
                font: t("font"),
                round: v["round"].as_f64().unwrap_or(0.5).clamp(0.0, 1.0) as f32,
                thai: is("thai", false),
            },
            own: Own {
                title: t("title"),
                date: serde_json::from_value(v["date"].clone()).ok().filter(|d: &(i32, i32, i32)| (1..=12).contains(&d.1) && (1..=31).contains(&d.2)).unwrap_or(u.date),
                places: if places.is_empty() { u.places } else { places },
                apps: serde_json::from_value(v["apps"].clone()).unwrap_or_default(),
                photo: t("photo"),
                scene: if v["scene"] == "winter" { "winter" } else { "town" },
                hand: is("hand", true),
                twelve: is("twelve", false),
                names: is("names", true),
                real: is("real", false),
                glyph: t("glyph"),
            },
        })
    }
}

/// Places for the world clock: zone, English, Thai, and minutes ahead of UTC in winter for the first picture.
pub const PLACES: [(&str, &str, &str, i64); 40] = [
    ("Asia/Tokyo", "Tokyo", "โตเกียว", 540),
    ("Europe/London", "London", "ลอนดอน", 0),
    ("America/New_York", "New York", "นิวยอร์ก", -300),
    ("Asia/Bangkok", "Bangkok", "กรุงเทพฯ", 420),
    ("Asia/Seoul", "Seoul", "โซล", 540),
    ("Asia/Shanghai", "Shanghai", "เซี่ยงไฮ้", 480),
    ("Asia/Hong_Kong", "Hong Kong", "ฮ่องกง", 480),
    ("Asia/Taipei", "Taipei", "ไทเป", 480),
    ("Asia/Singapore", "Singapore", "สิงคโปร์", 480),
    ("Asia/Kuala_Lumpur", "Kuala Lumpur", "กัวลาลัมเปอร์", 480),
    ("Asia/Jakarta", "Jakarta", "จาการ์ตา", 420),
    ("Asia/Manila", "Manila", "มะนิลา", 480),
    ("Asia/Ho_Chi_Minh", "Hanoi", "ฮานอย", 420),
    ("Asia/Vientiane", "Vientiane", "เวียงจันทน์", 420),
    ("Asia/Phnom_Penh", "Phnom Penh", "พนมเปญ", 420),
    ("Asia/Yangon", "Yangon", "ย่างกุ้ง", 390),
    ("Asia/Kolkata", "Mumbai", "มุมไบ", 330),
    ("Asia/Kathmandu", "Kathmandu", "กาฐมาณฑุ", 345),
    ("Asia/Dubai", "Dubai", "ดูไบ", 240),
    ("Asia/Riyadh", "Riyadh", "ริยาด", 180),
    ("Asia/Jerusalem", "Jerusalem", "เยรูซาเลม", 120),
    ("Europe/Istanbul", "Istanbul", "อิสตันบูล", 180),
    ("Europe/Moscow", "Moscow", "มอสโก", 180),
    ("Europe/Paris", "Paris", "ปารีส", 60),
    ("Europe/Berlin", "Berlin", "เบอร์ลิน", 60),
    ("Europe/Rome", "Rome", "โรม", 60),
    ("Europe/Madrid", "Madrid", "มาดริด", 60),
    ("Europe/Amsterdam", "Amsterdam", "อัมสเตอร์ดัม", 60),
    ("Europe/Zurich", "Zurich", "ซูริก", 60),
    ("Europe/Stockholm", "Stockholm", "สตอกโฮล์ม", 60),
    ("Africa/Cairo", "Cairo", "ไคโร", 120),
    ("Africa/Johannesburg", "Cape Town", "เคปทาวน์", 120),
    ("America/Los_Angeles", "Los Angeles", "ลอสแอนเจลิส", -480),
    ("America/Chicago", "Chicago", "ชิคาโก", -360),
    ("America/Toronto", "Toronto", "โทรอนโต", -300),
    ("America/Mexico_City", "Mexico City", "เม็กซิโกซิตี", -360),
    ("America/Sao_Paulo", "São Paulo", "เซาเปาลู", -180),
    ("Pacific/Honolulu", "Honolulu", "โฮโนลูลู", -600),
    ("Australia/Sydney", "Sydney", "ซิดนีย์", 660),
    ("Pacific/Auckland", "Auckland", "โอ๊คแลนด์", 780),
];

// ------------------------------------------------------------------------------------------------ the list

pub struct Ready {
    pub key: &'static str,
    pub group: &'static str,
    pub sizes: &'static [&'static str],
    /// what the user can put in: title, date, places, apps (several), app (one), glyph, photo, scene, hand, hours
    pub asks: &'static [&'static str],
    make: fn(&mut B),
}
const fn r(key: &'static str, group: &'static str, sizes: &'static [&'static str], asks: &'static [&'static str], make: fn(&mut B)) -> Ready {
    Ready { key, group, sizes, asks, make }
}
pub const GROUPS: [&str; 6] = ["clock", "date", "phone", "apps", "music", "own"];
pub static ALL: [Ready; 28] = [
    r("time", "clock", &["wide", "small", "bar", "half", "big"], &["hours"], time),
    r("hands", "clock", &["small", "wide", "big", "icon"], &["hand"], hands),
    r("stack", "clock", &["small", "wide", "tall"], &["hours"], stack),
    r("ring", "clock", &["small", "wide", "big"], &["hours"], ring),
    r("said", "clock", &["wide", "small", "big"], &[], said),
    r("rings", "clock", &["small", "wide", "big"], &["hand", "hours"], rings),
    r("world", "clock", &["wide", "bar", "small", "big"], &["places", "hours"], world),
    r("today", "date", &["wide", "bar", "tall"], &["hours"], today),
    r("day", "date", &["small", "half", "icon"], &[], day),
    r("month", "date", &["small", "wide", "big"], &[], month),
    r("plan", "date", &["wide", "small", "bar", "big"], &[], plan),
    r("hello", "date", &["wide", "bar"], &[], hello),
    r("count", "date", &["small", "wide", "bar", "half"], &["title", "date"], count),
    r("year", "date", &["wide", "small", "bar", "big"], &[], year),
    r("bars", "date", &["wide", "small"], &[], bars),
    r("moon", "date", &["small", "wide", "half"], &[], moon),
    r("battery", "phone", &["half", "small", "bar", "icon"], &[], battery),
    r("phone", "phone", &["wide", "bar", "small"], &[], phone),
    r("alarm", "phone", &["half", "small", "bar"], &[], alarm),
    r("tools", "phone", &["bar", "small", "wide"], &[], tools),
    r("search", "phone", &["bar", "half"], &[], search),
    r("shelf", "apps", &["bar", "wide", "small", "tall", "big"], &["apps"], shelf),
    r("icon", "apps", &["icon"], &["app", "glyph"], icon),
    r("music", "music", &["wide", "bar", "small", "big", "half"], &[], music),
    r("note", "own", &["small", "wide", "bar", "big", "tall"], &["title"], note),
    r("photo", "own", &["small", "wide", "big", "tall"], &["photo", "hours"], photo),
    r("scene", "own", &["wide", "small", "big", "tall"], &["scene", "hours"], scene),
    r("solid", "own", &["wide", "small", "big"], &["hours"], solid),
];
pub fn find(key: &str) -> Option<&'static Ready> {
    ALL.iter().find(|r| r.key == key)
}
/// So many apps have room on a shelf of this size.
pub fn places(size: &str) -> usize {
    match size {
        "small" => 4,
        "bar" => 5,
        "wide" => 10,
        "tall" => 8,
        _ => 20,
    }
}

impl Ready {
    /// Only worth having where the home screen lets it go on by itself: hands that stand still tell the wrong time.
    pub fn runs(&self) -> bool {
        matches!(self.key, "hands" | "said" | "rings")
    }
    /// The design: one of its sizes, in this look, with what the user put in.
    pub fn make(&self, size: &str, look: &Look, own: &Own) -> Doc {
        let size = self.sizes.iter().find(|s| **s == size).unwrap_or(&self.sizes[0]);
        let (w, h, kind) = store::size(size, (1080.0, 2340.0));
        let mut d = Doc::new(&words::plain(&format!("r_{}", self.key)), kind, w, h);
        d.bg = vec![Ink::CLEAR];
        d.from = "ready".into();
        let still = Facts { thai: look.thai, ..Facts::still() };
        let mut b = B { d, s: &STYLES[look.style.min(STYLES.len() - 1)], l: look, own, w, h, size, still, over: false };
        (self.make)(&mut b);
        b.done()
    }
}

/// The colours of a design that was made here, so that a file of one of its layers can be made to fit.
struct B<'a> {
    d: Doc,
    s: &'static Style,
    l: &'a Look,
    own: &'a Own,
    w: f32,
    h: f32,
    size: &'static str,
    still: Facts,
    /// it stands on a picture: white words with a shadow
    over: bool,
}

/// Where the capitals of a font stand in a line of the size 1: middle from the line's middle, height, and how high the line is.
fn caps(font: &str, weight: u16) -> (f32, f32, f32) {
    let t = Type { font, weight, size: 100.0, space: 0.0, lead: 1.0, align: "left" };
    let (p, _, h) = fonts::letters("H0", &t);
    let (top, bottom) = p.map_or((20.0, 90.0), |p| (p.bounds().top(), p.bounds().bottom()));
    (((top + bottom) / 2.0 - h / 2.0) / 100.0, (bottom - top) / 100.0, h / 100.0)
}

impl B<'_> {
    fn ink(&self) -> Ink {
        if self.over { Ink::WHITE } else { argb(self.s.ink) }
    }
    fn soft(&self) -> Ink {
        if self.over { Ink(255, 255, 255, 225) } else { argb(self.s.soft) }
    }
    fn faint(&self) -> Ink {
        argb(self.s.faint)
    }
    fn accent(&self) -> Ink {
        if self.over { Ink::WHITE } else { self.l.accent.unwrap_or(argb(self.s.accent)) }
    }
    fn second(&self) -> Ink {
        argb(self.s.second)
    }
    /// The words in the language of the widget.
    fn t<'b>(&self, en: &'b str, th: &'b str) -> &'b str {
        if self.l.thai { th } else { en }
    }
    /// The clock as the user wants it.
    fn clock(&self) -> &'static str {
        if self.own.twelve { "{h:mm}" } else { "{HH:mm}" }
    }

    fn put(&mut self, mut l: Layer) -> &mut Layer {
        l.id = self.d.next_id();
        self.d.layers.push(l);
        self.d.layers.last_mut().unwrap()
    }
    fn shape(&mut self, shape: &str, name: &str, x: f32, y: f32, w: f32, h: f32, fill: Ink) -> &mut Layer {
        let mut l = Layer::new(0, "shape", &words::plain(name), x, y, w, h);
        l.shape = shape.into();
        l.fill = fill;
        self.put(l)
    }
    fn rect(&mut self, name: &str, x: f32, y: f32, w: f32, h: f32, round: f32, fill: Ink) -> &mut Layer {
        let l = self.shape("rect", name, x, y, w, h, fill);
        l.round = round.min(w / 2.0).min(h / 2.0);
        l
    }
    /// How round the corners are of something this large.
    fn round(&self, side: f32) -> f32 {
        (self.l.round * 180.0).min(side / 2.0)
    }
    /// The card behind everything.
    fn card(&mut self) {
        let Some(a) = self.s.card.first() else { return };
        let b = self.s.card.get(1);
        let (w, h, r) = (self.w, self.h, self.round(self.w.min(self.h)));
        if self.d.kind == "icon" {
            let l = self.rect("l_card", w / 2.0, h / 2.0, 196.0, 196.0, 196.0 * (0.12 + self.l.round * 0.36), argb(*a));
            l.fill2 = b.map_or(Ink::CLEAR, |b| argb(*b));
            return;
        }
        let l = self.rect("l_card", w / 2.0, h / 2.0, w, h, r, argb(*a));
        l.fill2 = b.map_or(Ink::CLEAR, |b| argb(*b));
    }

    /// Words in one or more lines. `y` is the middle of their capitals, `cap` how high those are; what is wider than `wide` gets smaller.
    #[allow(clippy::too_many_arguments)]
    fn say(&mut self, name: &str, said: &str, x: f32, y: f32, cap: f32, wide: f32, align: &str, weight: u16, ink: Ink) -> &mut Layer {
        let font = self.l.font.clone();
        let (off, high, line) = caps(&font, weight);
        let t = Type { font: &font, weight, size: 100.0, space: 0.0, lead: 1.0, align: "left" };
        let alive = said.contains('{');
        let most = if alive { live::widest(said, &t, &self.still) } else { said.to_string() };
        let size = (cap / high).min(wide / (fonts::width(&most, &t) / 100.0).max(0.01));
        let mut l = self.words(name, said, x, wide, align);
        l.size = (size * 10.0).round() / 10.0;
        l.weight = weight;
        l.fill = ink;
        l.h = line * l.size * most.split('\n').count() as f32;
        l.y = y - off * l.size;
        self.put(l)
    }
    fn words(&self, name: &str, said: &str, x: f32, wide: f32, align: &str) -> Layer {
        let left = match align {
            "left" => x,
            "right" => x - wide,
            _ => x - wide / 2.0,
        };
        let mut l = Layer::new(0, "text", &words::plain(name), left + wide / 2.0, 0.0, wide, 10.0);
        l.align = align.into();
        l.font = self.l.font.clone();
        if said.contains('{') {
            l.live = said.into();
            l.text = live::words(said, &self.still);
        } else {
            l.text = said.into();
        }
        l
    }
    /// Words of unknown length: always this large, and cut where the room ends.
    #[allow(clippy::too_many_arguments)]
    fn cut(&mut self, name: &str, said: &str, x: f32, y: f32, cap: f32, wide: f32, align: &str, weight: u16, ink: Ink) -> &mut Layer {
        let (off, high, line) = caps(&self.l.font, weight);
        let mut l = self.words(name, said, x, wide, align);
        l.size = (cap / high * 10.0).round() / 10.0;
        l.weight = weight;
        l.fill = ink;
        l.wrap = "cut".into();
        l.h = line * l.size;
        l.y = y - off * l.size;
        self.put(l)
    }
    /// As many lines as fit into the box between `top` and `top + high`.
    #[allow(clippy::too_many_arguments)]
    fn lines(&mut self, name: &str, said: &str, x: f32, top: f32, wide: f32, high: f32, cap: f32, align: &str, weight: u16, ink: Ink) -> &mut Layer {
        let (_, c, _) = caps(&self.l.font, weight);
        let mut l = self.words(name, said, x, wide, align);
        l.size = (cap / c * 10.0).round() / 10.0;
        l.weight = weight;
        l.fill = ink;
        l.wrap = "lines".into();
        l.h = high;
        l.y = top + high / 2.0;
        self.put(l)
    }
    /// One of the line drawings, `size` wide.
    fn glyph(&mut self, g: &str, x: f32, y: f32, size: f32, ink: Ink) -> &mut Layer {
        let l = self.shape("glyph", "l_icon", x, y, size, size, Ink::CLEAR);
        l.d = g.into();
        l.line = ink;
        l.lw = size * 0.078;
        l
    }
    /// A ring that fills up with something alive.
    #[allow(clippy::too_many_arguments)]
    fn circle(&mut self, x: f32, y: f32, d: f32, lw: f32, src: &str, ink: Ink) -> &mut Layer {
        let track = self.faint();
        let l = self.shape("ring", "l_ring", x, y, d, d, ink);
        l.line = track;
        l.lw = lw;
        l.bind.insert("t1".into(), Bind { src: src.into(), a: 0.0, b: 1.0 });
        l
    }
    /// A bar that fills up with something alive.
    #[allow(clippy::too_many_arguments)]
    fn bar(&mut self, left: f32, y: f32, w: f32, h: f32, src: &str, ink: Ink) {
        let track = self.faint();
        self.rect("l_bar", left + w / 2.0, y, w, h, h / 2.0, track);
        let l = self.rect("l_bar", left, y, w, h, h / 2.0, ink);
        l.ax = 0.0;
        l.bind.insert("w".into(), Bind { src: src.into(), a: h, b: w });
    }
    /// A thin line between two things.
    fn line(&mut self, x: f32, y: f32, w: f32, h: f32) {
        let c = self.faint();
        self.rect("l_line", x, y, w, h, 2.0, c);
    }
    /// The face of a clock with its hands.
    fn dial(&mut self, x: f32, y: f32, d: f32) {
        let (ink, soft, accent) = (self.ink(), self.soft(), self.accent());
        let ticks = |every: i32, from: f32| {
            (0..60).filter(|i| i % 5 == 0 || every == 1).filter(|i| every == 5 || i % 5 != 0).fold(String::new(), |s, i| {
                let (a, b) = (i as f32 * 6.0).to_radians().sin_cos();
                let from = if every == 5 && i % 15 == 0 { from - 0.03 } else { from };
                s + &format!("M{:.4} {:.4}L{:.4} {:.4}", 0.5 + a * from, 0.5 - b * from, 0.5 + a * 0.48, 0.5 - b * 0.48)
            })
        };
        if d > 600.0 {
            let l = self.shape("path", "l_marks", x, y, d, d, Ink::CLEAR);
            l.d = ticks(1, 0.465);
            l.line = Ink(soft.0, soft.1, soft.2, soft.3 / 2);
            l.lw = d * 0.007;
        }
        let l = self.shape("path", "l_marks", x, y, d, d, Ink::CLEAR);
        l.d = ticks(5, if d < 250.0 { 0.42 } else { 0.44 });
        l.line = soft;
        l.lw = d * if d < 250.0 { 0.03 } else { 0.018 };
        let hand = |b: &mut Self, name: &str, src: &str, wide: f32, long: f32, tail: f32, c: Ink| {
            let (w, h) = (d * wide, d * long);
            let l = b.rect(name, x, y, w, h, w / 2.0, c);
            l.ay = 1.0 - tail;
            l.bind.insert("r".into(), Bind { src: src.into(), a: 0.0, b: 360.0 });
        };
        let k = if d < 250.0 { 1.6 } else { 1.0 };
        hand(self, "l_hour", "hour", 0.042 * k, 0.29, 0.14, ink);
        hand(self, "l_minute", "minute", 0.03 * k, 0.43, 0.1, ink);
        if self.own.hand && d > 250.0 {
            hand(self, "l_second", "second", 0.011, 0.52, 0.18, accent);
        }
        self.shape("oval", "l_dot", x, y, d * 0.055 * k, d * 0.055 * k, accent);
    }

    /// Without a card everything gets a soft shadow, so that it can be read on any wallpaper.
    fn done(mut self) -> Doc {
        if self.s.card.is_empty() || self.over {
            for l in self.d.layers.iter_mut().filter(|l| l.kind == "text" || (!self.over && matches!(l.shape.as_str(), "glyph" | "path" | "ring" | "rect" | "oval"))) {
                l.shadow = Some(Shadow { x: 0.0, y: 2.0, b: 12.0, c: Ink(6, 20, 34, 120) });
            }
        }
        self.d
    }
}

// ------------------------------------------------------------------------------------------------ clocks

const M: f32 = 62.0;

fn time(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let c = b.clock();
    let (day, date) = (b.t("{EEEE}", "{th:EEEE}"), b.t("{d MMMM}", "{th:d MMMM}"));
    match b.size {
        "wide" => {
            b.say("l_time", c, M, 205.0, 200.0, 886.0, "left", 600, ink);
            b.say("l_day", day, M, 390.0, 42.0, 886.0, "left", 600, accent);
            b.say("l_date", date, M, 466.0, 36.0, 886.0, "left", 500, soft);
        }
        "small" => {
            b.say("l_time", c, M, 190.0, 130.0, 376.0, "left", 600, ink);
            b.say("l_day", day, M, 374.0, 40.0, 376.0, "left", 600, accent);
            b.say("l_date", date, M, 446.0, 34.0, 376.0, "left", 500, soft);
        }
        "bar" => {
            b.say("l_time", c, M, 135.0, 120.0, 440.0, "left", 600, ink);
            b.say("l_day", day, 948.0, 98.0, 40.0, 400.0, "right", 600, accent);
            b.say("l_date", date, 948.0, 174.0, 36.0, 400.0, "right", 500, soft);
        }
        "half" => {
            b.say("l_time", c, 250.0, 108.0, 94.0, 400.0, "", 600, ink);
            b.say("l_date", b.t("{EEE d MMM}", "{th:EEE d MMM}"), 250.0, 206.0, 30.0, 400.0, "", 500, soft);
        }
        _ => {
            b.say("l_time", c, 505.0, 260.0, 220.0, 880.0, "", 600, ink);
            b.say("l_date", b.t("{EEEE d MMMM}", "{th:EEEEที่ d MMMM}"), 505.0, 470.0, 42.0, 880.0, "", 500, accent);
            grid(b, 505.0, 790.0, 800.0, 500.0);
        }
    }
}

fn stack(b: &mut B) {
    let (ink, accent, soft) = (b.ink(), b.accent(), b.soft());
    let h = if b.own.twelve { "{hh}" } else { "{HH}" };
    match b.size {
        "wide" => {
            // two tiles side by side
            let (c, r) = (b.s.card.first().map(|c| argb(*c)), b.round(490.0));
            for x in [250.0, 760.0] {
                if let Some(c) = c {
                    let two = b.s.card.get(1).map_or(Ink::CLEAR, |c| argb(*c));
                    b.rect("l_card", x, 275.0, 490.0, 540.0, r, c).fill2 = two;
                }
            }
            b.say("l_hour", h, 250.0, 275.0, 250.0, 420.0, "", 600, ink);
            b.say("l_minute", "{mm}", 760.0, 275.0, 250.0, 420.0, "", 600, accent);
        }
        "small" => {
            b.card();
            b.say("l_hour", h, 250.0, 160.0, 164.0, 380.0, "", 700, ink);
            b.say("l_minute", "{mm}", 250.0, 388.0, 164.0, 380.0, "", 700, accent);
        }
        _ => {
            b.card();
            b.say("l_hour", h, 250.0, 240.0, 230.0, 390.0, "", 700, ink);
            b.say("l_minute", "{mm}", 250.0, 560.0, 230.0, 390.0, "", 700, accent);
            b.line(250.0, 772.0, 90.0, 6.0);
            b.say("l_day", b.t("{EEEE}", "{th:EEEE}"), 250.0, 868.0, 40.0, 390.0, "", 600, ink);
            b.say("l_date", b.t("{d MMMM}", "{th:d MMMM}"), 250.0, 950.0, 36.0, 390.0, "", 500, soft);
        }
    }
}

fn hands(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    match b.size {
        "small" => b.dial(250.0, 275.0, 420.0),
        "icon" => b.dial(125.0, 137.5, 168.0),
        "wide" => {
            b.dial(275.0, 275.0, 420.0);
            b.say("l_day", b.t("{EEEE}", "{th:EEEE}"), 548.0, 180.0, 48.0, 400.0, "left", 600, accent);
            b.say("l_time", b.clock(), 548.0, 290.0, 80.0, 400.0, "left", 600, ink);
            b.say("l_date", b.t("{d MMMM}", "{th:d MMMM}"), 548.0, 392.0, 36.0, 400.0, "left", 500, soft);
        }
        _ => {
            b.dial(505.0, 510.0, 850.0);
            b.say("l_date", b.t("{EEEE d MMMM}", "{th:EEEEที่ d MMMM}"), 505.0, 1025.0, 36.0, 860.0, "", 500, soft);
        }
    }
}

fn said(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let (first, h, m) = if b.l.thai { ("ตอนนี้", "{th:W}นาฬิกา", "{th:N}") } else { ("it is", "{W}", "{N}") };
    let (top, step, cap) = match b.size {
        "wide" => (112.0, 158.0, 84.0),
        "small" => (118.0, 152.0, 62.0),
        _ => (250.0, 270.0, 124.0),
    };
    let wide = b.w - M * 2.0;
    b.say("l_words", first, M, top, cap * 0.62, wide, "left", 500, soft);
    b.say("l_hour", h, M, top + step, cap, wide, "left", 700, ink);
    b.say("l_minute", m, M, top + step * 2.0, cap, wide, "left", 700, accent);
}

fn ring(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let gone = b.t("{%day}% of today", "ผ่านไป {%day}%");
    match b.size {
        "small" => {
            b.circle(250.0, 275.0, 410.0, 34.0, "day", accent);
            b.say("l_time", b.clock(), 250.0, 262.0, 74.0, 270.0, "", 600, ink);
            b.say("l_date", b.t("{EEE d}", "{th:EEE d}"), 250.0, 352.0, 28.0, 220.0, "", 500, soft);
        }
        "wide" => {
            b.circle(275.0, 275.0, 410.0, 34.0, "day", accent);
            b.say("l_time", b.clock(), 275.0, 275.0, 76.0, 280.0, "", 600, ink);
            b.say("l_day", b.t("{EEEE}", "{th:EEEE}"), 548.0, 176.0, 50.0, 400.0, "left", 600, ink);
            b.say("l_date", b.t("{d MMMM}", "{th:d MMMM}"), 548.0, 262.0, 36.0, 400.0, "left", 500, soft);
            b.say("l_part", gone, 548.0, 380.0, 34.0, 400.0, "left", 500, accent);
        }
        _ => {
            b.circle(505.0, 500.0, 800.0, 62.0, "day", accent);
            b.say("l_time", b.clock(), 505.0, 460.0, 150.0, 560.0, "", 600, ink);
            b.say("l_date", b.t("{EEEE d MMMM}", "{th:EEEEที่ d MMMM}"), 505.0, 640.0, 38.0, 540.0, "", 500, soft);
            b.say("l_part", gone, 505.0, 1012.0, 38.0, 800.0, "", 500, accent);
        }
    }
}

fn rings(b: &mut B) {
    b.card();
    let (ink, soft, accent, second) = (b.ink(), b.soft(), b.accent(), b.second());
    let (x, y, d) = match b.size {
        "small" => (250.0, 275.0, 420.0),
        "wide" => (275.0, 275.0, 420.0),
        _ => (505.0, 555.0, 860.0),
    };
    let lw = d * 0.09;
    b.circle(x, y, d, lw, "hour", ink);
    b.circle(x, y, d * 0.74, lw, "minute", accent);
    if b.own.hand {
        b.circle(x, y, d * 0.48, lw, "second", second);
    } else {
        b.shape("oval", "l_dot", x, y, d * 0.12, d * 0.12, accent);
    }
    if b.size == "wide" {
        b.say("l_time", b.clock(), 560.0, 230.0, 92.0, 388.0, "left", 600, ink);
        b.say("l_date", b.t("{EEE d MMMM}", "{th:EEE d MMMM}"), 560.0, 352.0, 34.0, 388.0, "left", 500, soft);
    }
}

fn world(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let n = if b.size == "small" { 2 } else { 3 };
    let all: Vec<_> = b.own.places.iter().filter_map(|p| PLACES.get(*p)).take(n).collect();
    let n = all.len().max(1) as f32;
    for (i, (zone, en, th, _)) in all.into_iter().enumerate() {
        let name = b.t(en, th).to_string();
        let clock = format!("{{{}@{zone}}}", if b.own.twelve { "h:mm" } else { "HH:mm" });
        let gap = format!("{{{}gap:{zone}}}", if b.l.thai { "th:" } else { "en:" });
        match b.size {
            "wide" | "bar" => {
                let step = 930.0 / n;
                let x = 40.0 + step * (i as f32 + 0.5);
                let (y, cap) = if b.size == "wide" { ([140.0, 278.0, 412.0], [34.0, 82.0, 28.0]) } else { ([62.0, 138.0, 212.0], [28.0, 60.0, 24.0]) };
                if i > 0 {
                    b.line(40.0 + step * i as f32, b.h / 2.0, 3.0, b.h * 0.56);
                }
                b.say("l_place", &name, x, y[0], cap[0], step - 40.0, "", 600, accent);
                b.say("l_time", &clock, x, y[1], cap[1], step - 50.0, "", 600, ink);
                b.say("l_gap", &gap, x, y[2], cap[2], step - 50.0, "", 500, soft);
            }
            "small" => {
                let y = if n > 1.0 { 160.0 + 230.0 * i as f32 } else { 275.0 };
                if i > 0 {
                    b.line(250.0, 275.0, 376.0, 3.0);
                }
                b.say("l_place", &name, M, y - 52.0, 32.0, 376.0, "left", 600, accent);
                b.say("l_time", &clock, M, y + 38.0, 72.0, 376.0, "left", 600, ink);
            }
            _ => {
                let step = 960.0 / n;
                let y = 75.0 + step * (i as f32 + 0.5);
                if i > 0 {
                    b.line(505.0, 75.0 + step * i as f32, 860.0, 3.0);
                }
                b.say("l_place", &name, 80.0, y - 34.0, 50.0, 420.0, "left", 600, accent);
                b.say("l_gap", &gap, 80.0, y + 52.0, 32.0, 420.0, "left", 500, soft);
                b.say("l_time", &clock, 930.0, y, 104.0, 420.0, "right", 600, ink);
            }
        }
    }
    b.d.tap = "alarms".into();
}

// ------------------------------------------------------------------------------------------------ days

/// The days of this month.
fn grid(b: &mut B, x: f32, y: f32, w: f32, h: f32) {
    let (ink, accent) = (b.ink(), b.accent());
    let mut l = Layer::new(0, "month", &words::plain("l_month"), x, y, w, h);
    l.fill = ink;
    l.line = accent;
    l.weight = 500;
    l.font = b.l.font.clone();
    l.live = if b.l.thai { "th".into() } else { String::new() };
    b.put(l);
}

fn today(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let rows = [
        ("alarm", b.t("{en:alarm}", "{th:alarm}"), "alarms"),
        ("battery", "{battery}%", "battery"),
        ("calendar", b.t("{en:event1.short}", "{th:event1.short}"), "calendar"),
    ];
    match b.size {
        "wide" => {
            b.say("l_time", b.clock(), M, 190.0, 150.0, 500.0, "left", 600, ink);
            b.say("l_day", b.t("{EEEE}", "{th:EEEE}"), M, 356.0, 42.0, 500.0, "left", 600, accent);
            b.say("l_date", b.t("{d MMMM}", "{th:d MMMM}"), M, 432.0, 36.0, 500.0, "left", 500, soft);
            b.line(606.0, 275.0, 3.0, 380.0);
            for (i, (g, s, tap)) in rows.into_iter().enumerate() {
                let y = 135.0 + 140.0 * i as f32;
                b.glyph(g, 680.0, y, 64.0, accent).tap = tap.into();
                b.cut("l_words", s, 736.0, y, 34.0, 226.0, "left", 600, ink).tap = tap.into();
            }
        }
        "bar" => {
            b.say("l_time", b.clock(), M, 135.0, 104.0, 350.0, "left", 600, ink);
            b.line(462.0, 135.0, 3.0, 150.0);
            b.say("l_day", b.t("{EEE d MMM}", "{th:EEE d MMM}"), 510.0, 92.0, 36.0, 430.0, "left", 600, accent);
            b.glyph("alarm", 532.0, 180.0, 50.0, soft).tap = "alarms".into();
            b.say("l_alarm", "{en:alarm}", 572.0, 180.0, 30.0, 170.0, "left", 600, ink).tap = "alarms".into();
            b.glyph("battery", 780.0, 180.0, 54.0, soft).tap = "battery".into();
            b.say("l_battery", "{battery}%", 822.0, 180.0, 30.0, 130.0, "left", 600, ink).tap = "battery".into();
        }
        _ => {
            b.say("l_time", b.clock(), 250.0, 190.0, 116.0, 390.0, "", 600, ink);
            b.say("l_day", b.t("{EEEE}", "{th:EEEE}"), 250.0, 350.0, 42.0, 390.0, "", 600, accent);
            b.say("l_date", b.t("{d MMMM}", "{th:d MMMM}"), 250.0, 428.0, 36.0, 390.0, "", 500, soft);
            b.line(250.0, 525.0, 376.0, 3.0);
            for (i, (g, s, tap)) in rows.into_iter().enumerate() {
                let y = 640.0 + 160.0 * i as f32;
                b.glyph(g, 104.0, y, 72.0, accent).tap = tap.into();
                b.cut("l_words", s, 170.0, y, 36.0, 276.0, "left", 600, ink).tap = tap.into();
            }
        }
    }
    b.d.tap = "alarms".into();
}

fn hello(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let hi = b.t("{en:greeting}", "{th:greeting}");
    let date = b.t("{EEEE d MMMM}", "{th:EEEEที่ d MMMM}");
    if b.size == "bar" {
        b.say("l_words", hi, M, 98.0, 60.0, 886.0, "left", 600, ink);
        b.say("l_date", date, M, 190.0, 36.0, 886.0, "left", 500, accent);
    } else {
        b.say("l_words", hi, M, 140.0, 78.0, 886.0, "left", 600, ink);
        b.say("l_date", date, M, 256.0, 40.0, 886.0, "left", 500, accent);
        b.line(505.0, 345.0, 886.0, 3.0);
        b.glyph("alarm", 92.0, 436.0, 62.0, soft).tap = "alarms".into();
        b.say("l_alarm", b.t("{en:alarm}", "{th:alarm}"), 142.0, 436.0, 34.0, 300.0, "left", 600, ink).tap = "alarms".into();
        b.glyph("battery", 560.0, 436.0, 66.0, soft).tap = "battery".into();
        b.say("l_battery", "{battery}%", 612.0, 436.0, 34.0, 300.0, "left", 600, ink).tap = "battery".into();
    }
    b.d.tap = "calendar".into();
}

fn day(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    match b.size {
        "small" => {
            b.say("l_day", b.t("{EEEE}", "{th:EEEE}"), 250.0, 98.0, 40.0, 376.0, "", 600, accent);
            b.say("l_date", "{d}", 250.0, 278.0, 200.0, 376.0, "", 600, ink);
            b.say("l_month", b.t("{MMMM}", "{th:MMMM}"), 250.0, 456.0, 36.0, 376.0, "", 500, soft);
        }
        "half" => {
            b.say("l_date", "{d}", 60.0, 135.0, 128.0, 180.0, "left", 600, ink);
            b.say("l_day", b.t("{EEEE}", "{th:EEEE}"), 258.0, 98.0, 38.0, 200.0, "left", 600, accent);
            b.say("l_month", b.t("{MMMM}", "{th:MMMM}"), 258.0, 176.0, 32.0, 200.0, "left", 500, soft);
        }
        _ => {
            b.say("l_day", b.t("{EEE}", "{th:EEE}"), 125.0, 82.0, 22.0, 120.0, "", 600, accent);
            b.say("l_date", "{d}", 125.0, 152.0, 74.0, 150.0, "", 600, ink);
        }
    }
    b.d.tap = "calendar".into();
}

fn month(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    match b.size {
        "small" => {
            b.say("l_month", b.t("{MMMM}", "{th:MMMM}"), 78.0, 84.0, 34.0, 344.0, "left", 600, accent);
            grid(b, 250.0, 318.0, 404.0, 390.0);
        }
        "wide" => {
            b.say("l_day", b.t("{EEEE}", "{th:EEEE}"), M, 116.0, 40.0, 340.0, "left", 600, accent);
            b.say("l_date", "{d}", M, 278.0, 170.0, 340.0, "left", 600, ink);
            b.say("l_month", b.t("{MMMM}", "{th:MMMM}"), M, 440.0, 36.0, 340.0, "left", 500, soft);
            grid(b, 696.0, 278.0, 520.0, 440.0);
        }
        _ => {
            b.say("l_month", b.t("{MMMM}", "{th:MMMM}"), 96.0, 130.0, 60.0, 560.0, "left", 600, accent);
            b.say("l_year", b.t("{yyyy}", "{th:BBBB}"), 914.0, 130.0, 60.0, 240.0, "right", 500, soft);
            grid(b, 505.0, 630.0, 870.0, 800.0);
        }
    }
    b.d.tap = "calendar".into();
}

/// One of the next events: its colour, its name and when it is.
#[allow(clippy::too_many_arguments)]
fn event(b: &mut B, n: usize, x: f32, y: f32, wide: f32, cap: f32) {
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let p = if b.l.thai { "th:" } else { "en:" };
    let l = b.rect("l_mark", x + 6.0, y, 12.0, cap * 3.0, 6.0, accent);
    l.bind.insert("fill".into(), Bind { src: format!("event{n}"), a: if ink.light() > 0.6 { 0.45 } else { 0.0 }, b: 1.0 });
    l.bind.insert("o".into(), Bind { src: format!("event{n}"), a: 0.0, b: 1.0 });
    let x = x + 40.0;
    b.cut("l_title", &format!("{{{p}event{n}}}"), x, y - cap * 0.92, cap, wide - 40.0, "left", 600, ink);
    b.cut("l_when", &format!("{{{p}event{n}.when}}"), x, y + cap * 0.98, cap * 0.8, wide - 40.0, "left", 500, soft);
}

fn plan(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let day = b.t("{EEEE}", "{th:EEEE}");
    match b.size {
        "wide" => {
            b.say("l_day", day, M, 116.0, 36.0, 270.0, "left", 600, accent);
            b.say("l_date", "{d}", M, 276.0, 150.0, 270.0, "left", 600, ink);
            b.say("l_month", b.t("{MMMM}", "{th:MMMM}"), M, 434.0, 34.0, 270.0, "left", 500, soft);
            for i in 0..3 {
                event(b, i + 1, 392.0, 124.0 + 151.0 * i as f32, 560.0, 32.0);
            }
        }
        "small" => {
            b.say("l_words", b.t("Next", "ถัดไป"), M, 92.0, 32.0, 376.0, "left", 600, accent);
            b.lines("l_title", b.t("{en:event1}", "{th:event1}"), M, 142.0, 384.0, 240.0, 44.0, "left", 600, ink);
            b.cut("l_when", b.t("{en:event1.when}", "{th:event1.when}"), M, 452.0, 32.0, 384.0, "left", 500, soft);
        }
        "bar" => event(b, 1, M, 135.0, 886.0, 44.0),
        _ => {
            b.say("l_day", day, 80.0, 124.0, 60.0, 560.0, "left", 600, ink);
            b.say("l_date", b.t("{d MMMM}", "{th:d MMMM}"), 930.0, 124.0, 40.0, 340.0, "right", 500, accent);
            b.line(505.0, 214.0, 860.0, 3.0);
            for i in 0..5 {
                event(b, i + 1, 80.0, 312.0 + 164.0 * i as f32, 850.0, 38.0);
            }
        }
    }
    b.d.tap = "calendar".into();
}

fn count(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let title = if b.own.title.trim().is_empty() { b.t("New Year", "ปีใหม่").to_string() } else { b.own.title.trim().replace(['{', '}'], "") };
    let (y, m, d) = b.own.date;
    let there = live::Now { y, mo: m, d, ..Default::default() };
    let days = format!("{{days:{y}-{m}-{d}}}");
    let word = format!("{{{}daysword:{y}-{m}-{d}}}", if b.l.thai { "th:" } else { "en:" });
    match b.size {
        "small" => {
            b.cut("l_title", &title, M, 96.0, 38.0, 376.0, "left", 600, ink);
            b.say("l_days", &days, M, 276.0, 180.0, 376.0, "left", 700, accent);
            b.say("l_words", &word, M, 454.0, 34.0, 376.0, "left", 500, soft);
        }
        "wide" => {
            b.cut("l_title", &title, M, 98.0, 46.0, 560.0, "left", 600, ink);
            b.say("l_date", &live::time(b.t("d MMM yyyy", "d MMM BBBB"), &there, b.l.thai), 948.0, 98.0, 34.0, 300.0, "right", 500, soft);
            b.say("l_days", &days, M, 284.0, 200.0, 886.0, "left", 700, accent);
            b.say("l_words", &word, M, 460.0, 38.0, 886.0, "left", 500, soft);
        }
        "bar" => {
            b.cut("l_title", &title, M, 98.0, 48.0, 560.0, "left", 600, ink);
            b.say("l_words", &word, M, 186.0, 34.0, 560.0, "left", 500, soft);
            b.say("l_days", &days, 948.0, 135.0, 126.0, 300.0, "right", 700, accent);
        }
        _ => {
            b.cut("l_title", &title, 52.0, 62.0, 30.0, 396.0, "left", 600, ink);
            b.say("l_days", &days, 52.0, 142.0, 78.0, 396.0, "left", 700, accent);
            b.say("l_words", &word, 52.0, 222.0, 26.0, 396.0, "left", 500, soft);
        }
    }
    b.d.tap = "calendar".into();
}

fn year(b: &mut B) {
    b.card();
    let (ink, soft, accent, faint, second) = (b.ink(), b.soft(), b.accent(), b.faint(), b.second());
    let (y, left) = (b.t("{yyyy}", "{th:BBBB}"), b.t("{en:daysleft}", "{th:daysleft}"));
    let dots = |b: &mut B, x: f32, y: f32, w: f32, h: f32| {
        let mut l = Layer::new(0, "dots", &words::plain("l_dots"), x, y, w, h);
        l.live = "year".into();
        (l.fill, l.fill2, l.line) = (faint, second, accent);
        b.put(l);
    };
    match b.size {
        "wide" => {
            b.say("l_year", y, M, 88.0, 46.0, 300.0, "left", 600, ink);
            b.say("l_words", left, 948.0, 88.0, 34.0, 500.0, "right", 500, soft);
            dots(b, 505.0, 322.0, 886.0, 344.0);
        }
        "small" => {
            b.say("l_year", y, 58.0, 82.0, 38.0, 180.0, "left", 600, ink);
            b.say("l_part", "{%year}%", 442.0, 82.0, 32.0, 180.0, "right", 600, accent);
            dots(b, 250.0, 314.0, 384.0, 372.0);
        }
        "bar" => {
            b.say("l_year", y, M, 90.0, 50.0, 300.0, "left", 600, ink);
            b.say("l_words", left, 948.0, 90.0, 34.0, 500.0, "right", 500, soft);
            b.bar(M, 188.0, 886.0, 40.0, "year", accent);
        }
        _ => {
            b.say("l_year", y, 80.0, 116.0, 70.0, 400.0, "left", 600, ink);
            b.say("l_words", left, 930.0, 116.0, 40.0, 500.0, "right", 500, soft);
            dots(b, 505.0, 630.0, 860.0, 840.0);
        }
    }
    b.d.tap = "calendar".into();
}

fn bars(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let rows = [("day", "Day", "วัน"), ("week", "Week", "สัปดาห์"), ("month", "Month", "เดือน"), ("year", "Year", "ปี")];
    if b.size == "wide" {
        for (i, (src, en, th)) in rows.into_iter().enumerate() {
            let y = 100.0 + 117.0 * i as f32;
            b.say("l_words", b.t(en, th), M, y, 34.0, 180.0, "left", 600, ink);
            b.bar(264.0, y, 530.0, 34.0, src, accent);
            b.say("l_part", &format!("{{%{src}}}%"), 948.0, y, 34.0, 130.0, "right", 500, soft);
        }
    } else {
        for (i, (src, en, th)) in [rows[0], rows[2], rows[3]].into_iter().enumerate() {
            let y = 118.0 + 152.0 * i as f32;
            b.say("l_words", b.t(en, th), M, y - 30.0, 30.0, 200.0, "left", 600, ink);
            b.say("l_part", &format!("{{%{src}}}%"), 438.0, y - 30.0, 30.0, 130.0, "right", 500, soft);
            b.bar(M, y + 30.0, 376.0, 28.0, src, accent);
        }
    }
    b.d.tap = "calendar".into();
}

fn moon(b: &mut B) {
    b.card();
    let (ink, soft, faint) = (b.ink(), b.soft(), b.faint());
    let dark = b.s.key == "white" || b.s.key == "mist" || b.s.card.first().is_some_and(|c| argb(*c).light() > 0.7);
    let light = if dark { Ink::rgb(0xf2b93b) } else { Ink::rgb(0xfff1c9) };
    let ball = |b: &mut B, x: f32, y: f32, d: f32| {
        let mut l = Layer::new(0, "moon", &words::plain("l_moon"), x, y, d, d);
        (l.fill, l.line) = (light, Ink(faint.0, faint.1, faint.2, faint.3.max(70)));
        b.put(l);
    };
    let (name, lit) = (b.t("{en:moon}", "{th:moon}"), b.t("{moonlight}% lit", "สว่าง {moonlight}%"));
    match b.size {
        "small" => {
            ball(b, 250.0, 204.0, 264.0);
            b.say("l_words", name, 250.0, 404.0, 34.0, 390.0, "", 600, ink);
            b.say("l_part", lit, 250.0, 468.0, 28.0, 390.0, "", 500, soft);
        }
        "wide" => {
            ball(b, 272.0, 275.0, 386.0);
            b.say("l_words", name, 530.0, 226.0, 50.0, 420.0, "left", 600, ink);
            b.say("l_part", lit, 530.0, 322.0, 38.0, 420.0, "left", 500, soft);
        }
        _ => {
            ball(b, 134.0, 135.0, 164.0);
            b.lines("l_words", name, 246.0, 48.0, 214.0, 174.0, 34.0, "left", 600, ink);
        }
    }
}

// ------------------------------------------------------------------------------------------------ the phone

fn battery(b: &mut B) {
    b.card();
    let (ink, soft, accent, faint) = (b.ink(), b.soft(), b.accent(), b.faint());
    let word = b.t("Battery", "แบตเตอรี่");
    match b.size {
        "half" => {
            b.say("l_battery", "{battery}%", 52.0, 135.0, 82.0, 230.0, "left", 600, ink);
            // the outline of a battery, filled as far as it is full
            let l = b.rect("l_battery", 376.0, 135.0, 156.0, 92.0, 28.0, Ink::CLEAR);
            (l.line, l.lw) = (soft, 9.0);
            b.rect("l_battery", 466.0, 135.0, 10.0, 34.0, 5.0, soft);
            let l = b.rect("l_bar", 312.0, 135.0, 128.0, 64.0, 16.0, accent);
            l.ax = 0.0;
            l.bind.insert("w".into(), Bind { src: "battery".into(), a: 16.0, b: 128.0 });
        }
        "small" => {
            b.circle(250.0, 236.0, 334.0, 36.0, "battery", accent);
            b.say("l_battery", "{battery}", 250.0, 226.0, 88.0, 210.0, "", 600, ink);
            b.say("l_words", "%", 250.0, 316.0, 28.0, 100.0, "", 500, soft);
            b.say("l_words", word, 250.0, 470.0, 32.0, 390.0, "", 500, soft);
        }
        "bar" => {
            // the card itself fills up
            let r = b.round(270.0);
            if b.s.card.is_empty() {
                b.rect("l_card", 505.0, 135.0, 1010.0, 270.0, r, faint);
            }
            let l = b.rect("l_bar", 0.0, 135.0, 1010.0, 270.0, 0.0, if b.l.accent.is_some() || b.s.key != "sea" { Ink(accent.0, accent.1, accent.2, 64) } else { faint });
            l.ax = 0.0;
            l.mask = true;
            l.bind.insert("w".into(), Bind { src: "battery".into(), a: 0.0, b: 1010.0 });
            b.say("l_battery", "{battery}%", M, 135.0, 104.0, 420.0, "left", 600, ink);
            b.say("l_words", word, 948.0, 100.0, 36.0, 380.0, "right", 600, accent);
            b.say("l_words", b.t("{en:charging}", "{th:charging}"), 948.0, 174.0, 32.0, 380.0, "right", 500, soft);
        }
        _ => {
            b.circle(125.0, 137.5, 154.0, 18.0, "battery", accent);
            b.say("l_battery", "{battery}", 125.0, 137.5, 42.0, 98.0, "", 600, ink);
        }
    }
    b.d.tap = "battery".into();
}

fn phone(b: &mut B) {
    b.card();
    let (ink, soft, accent, second) = (b.ink(), b.soft(), b.accent(), b.second());
    let all = [
        ("battery", "battery", "Battery", "แบต", accent, "battery"),
        ("storage", "disk", "Storage", "ที่เก็บ", second, "storage"),
        ("memory", "chip", "Memory", "แรม", ink, "settings"),
    ];
    for (i, (src, g, en, th, c, tap)) in all.into_iter().enumerate() {
        let (n, word) = (format!("{{{src}}}%"), b.t(en, th).to_string());
        let i = i as f32;
        match b.size {
            "wide" => {
                let x = 190.0 + 315.0 * i;
                b.circle(x, 196.0, 230.0, 26.0, src, c).tap = tap.into();
                b.glyph(g, x, 196.0, 88.0, ink).tap = tap.into();
                b.say("l_part", &n, x, 384.0, 46.0, 260.0, "", 600, ink).tap = tap.into();
                b.say("l_words", &word, x, 462.0, 30.0, 260.0, "", 500, soft).tap = tap.into();
            }
            "bar" => {
                let x = 126.0 + 310.0 * i;
                b.circle(x, 135.0, 144.0, 18.0, src, c).tap = tap.into();
                b.glyph(g, x, 135.0, 58.0, ink).tap = tap.into();
                b.say("l_part", &n, x + 92.0, 135.0, 38.0, 128.0, "left", 600, ink).tap = tap.into();
            }
            _ => {
                let y = 122.0 + 152.0 * i;
                b.glyph(g, 92.0, y, 66.0, soft).tap = tap.into();
                b.say("l_part", &n, 438.0, y - 26.0, 32.0, 260.0, "right", 600, ink).tap = tap.into();
                b.bar(150.0, y + 30.0, 288.0, 22.0, src, c);
            }
        }
    }
    b.d.tap = "settings".into();
}

fn alarm(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let (at, when) = (b.t("{en:alarm}", "{th:alarm}"), b.t("{en:alarmday}", "{th:alarmday}"));
    match b.size {
        "half" => {
            b.glyph("alarm", 116.0, 135.0, 116.0, accent);
            b.say("l_alarm", at, 212.0, 110.0, 60.0, 250.0, "left", 600, ink);
            b.say("l_when", when, 212.0, 194.0, 30.0, 250.0, "left", 500, soft);
        }
        "small" => {
            b.glyph("alarm", 116.0, 130.0, 120.0, accent);
            b.say("l_alarm", at, M, 318.0, 96.0, 376.0, "left", 600, ink);
            b.say("l_when", when, M, 446.0, 36.0, 376.0, "left", 500, soft);
        }
        _ => {
            b.glyph("alarm", 134.0, 135.0, 128.0, accent);
            b.say("l_alarm", at, 246.0, 135.0, 92.0, 400.0, "left", 600, ink);
            b.say("l_when", when, 948.0, 135.0, 38.0, 280.0, "right", 500, soft);
        }
    }
    b.d.tap = "alarms".into();
}

fn tools(b: &mut B) {
    b.card();
    let (ink, faint) = (b.ink(), b.faint());
    let all = [
        ("torch", "torch"),
        ("timer", "timer"),
        ("camera", "camera"),
        ("calculator", "calc"),
        ("alarm", "alarms"),
        ("wifi", "wifi"),
        ("bluetooth", "bluetooth"),
        ("gear", "settings"),
    ];
    let (n, across, d) = match b.size {
        "bar" => (5, 5, 146.0),
        "small" => (4, 2, 168.0),
        _ => (8, 4, 178.0),
    };
    let down = n / across;
    for (i, (g, tap)) in all.into_iter().take(n).enumerate() {
        let x = b.w * ((i % across) as f32 + 0.5) / across as f32;
        let (x, y) = (b.w / 2.0 + (x - b.w / 2.0) * if across == 2 { 0.84 } else { 0.94 }, b.h / 2.0 + ((i / across) as f32 - (down as f32 - 1.0) / 2.0) * (d + 44.0));
        let r = d * (0.12 + b.l.round * 0.76).min(0.5);
        b.rect("l_plate", x, y, d, d, r, faint).tap = tap.into();
        b.glyph(g, x, y, d * 0.5, ink).tap = tap.into();
    }
}

fn search(b: &mut B) {
    let (soft, accent) = (b.soft(), b.accent());
    let (w, h) = (b.w, 170.0);
    let r = (b.l.round * 170.0).min(h / 2.0);
    let fill = b.s.card.first().map_or(b.faint(), |c| argb(*c));
    let two = b.s.card.get(1).map_or(Ink::CLEAR, |c| argb(*c));
    b.rect("l_card", w / 2.0, 135.0, w, h, r, fill).fill2 = two;
    b.glyph("search", 88.0, 135.0, 76.0, accent);
    b.say("l_words", b.t("Search", "ค้นหา"), 152.0, 135.0, 40.0, w - 330.0, "left", 500, soft);
    if b.size == "bar" {
        b.glyph("mic", w - 88.0, 135.0, 72.0, accent).tap = "speak".into();
    }
    b.d.tap = "search".into();
}

// ------------------------------------------------------------------------------------------------ apps

/// What stands for the usual apps as long as nobody has chosen: a part of a package name, English, Thai.
const USUAL: [(&str, &str, &str); 10] = [
    ("dialer", "Phone", "โทร"),
    ("messaging", "Messages", "ข้อความ"),
    ("camera", "Camera", "กล้อง"),
    ("photo", "Photos", "รูปภาพ"),
    ("clock", "Clock", "นาฬิกา"),
    ("maps", "Maps", "แผนที่"),
    ("music", "Music", "เพลง"),
    ("browser", "Internet", "เว็บ"),
    ("calendar", "Calendar", "ปฏิทิน"),
    ("settings", "Settings", "ตั้งค่า"),
];
/// The same apps as they are called on this phone.
pub fn usual(all: &[(String, String)]) -> Vec<(String, String)> {
    let mut out: Vec<(String, String)> = vec![];
    for (p, ..) in USUAL {
        let g = words::glyph_for(p);
        if let Some(a) = all.iter().find(|a| words::glyph_for(&a.0) == g && !out.contains(a)) {
            out.push(a.clone());
        }
    }
    out
}
/// Name of the file with an app's own picture.
pub fn picture_of(pkg: &str) -> String {
    format!("app-{pkg}.png")
}

/// A drawing, two letters or the app's own picture in the middle of a plate that is `d` wide. `how` as in [Own::glyph].
#[allow(clippy::too_many_arguments)]
fn mark(b: &mut B, how: &str, (pkg, label): (&str, &str), x: f32, y: f32, d: f32, ink: Ink, tap: &str) {
    let g = match how {
        "own" => {
            let mut l = Layer::new(0, "image", label, x, y, d * 0.66, d * 0.66);
            l.src = picture_of(pkg);
            l.tap = tap.into();
            b.put(l);
            return;
        }
        "abc" => None,
        "" => words::glyph_for(pkg),
        g => Some(g),
    };
    match g {
        Some(g) => b.glyph(g, x, y, d * 0.55, ink).tap = tap.into(),
        None => {
            let s: String = label.chars().filter(|c| c.is_alphanumeric()).take(2).collect();
            b.say("l_words", &s, x, y, d * 0.3, d * 0.7, "", 600, ink).tap = tap.into()
        }
    }
}

fn shelf(b: &mut B) {
    let (ink, faint) = (b.ink(), b.faint());
    let n = places(b.size);
    let mut apps: Vec<(String, String)> = b.own.apps.iter().take(n).cloned().collect();
    if apps.is_empty() {
        // so that one sees what it will be like
        apps = USUAL.iter().cycle().take(n).map(|(p, en, th)| (p.to_string(), b.t(en, th).to_string())).collect();
    }
    // a few apps share all the room there is
    let n = apps.len();
    let across = match b.size {
        "small" => n.min(2),
        "bar" => n,
        "wide" if n <= 5 => n,
        "wide" => n.div_ceil(2),
        "tall" => 1 + n / 5,
        _ if n <= 4 => n.min(2),
        _ => 3 + n / 10,
    }
    .clamp(1, 5);
    let down = n.div_ceil(across);
    let names = b.own.names && b.size != "small";
    let (cw, ch) = (b.w / across as f32, b.h / down as f32);
    let d = (cw - 24.0).min(ch - if names { 74.0 } else { 24.0 }).min(if n == 1 { 280.0 } else { 172.0 });
    let r = d * (0.12 + b.l.round * 0.76).min(0.5);
    let plate = b.s.card.first().map_or(faint, |c| argb(*c));
    let two = b.s.card.get(1).map_or(Ink::CLEAR, |c| argb(*c));
    let how = if b.own.real { "own" } else { "" };
    for (i, (pkg, label)) in apps.into_iter().enumerate() {
        let left = across - (n - i / across * across).min(across); // places the last row leaves empty
        let x = cw * ((i % across) as f32 + 0.5 + left as f32 / 2.0);
        let y = ch * ((i / across) as f32 + 0.5) - if names { 25.0 } else { 0.0 };
        let tap = format!("app:{pkg}");
        let l = b.rect("l_plate", x, y, d, d, r, plate);
        l.fill2 = two;
        l.name = label.clone();
        l.tap = tap.clone();
        mark(b, how, (&pkg, &label), x, y, d, ink, &tap);
        if names {
            // the names stand on the wallpaper, beside the icons of the phone
            let l = b.cut("l_name", &label, x, y + d / 2.0 + 34.0, 21.0, cw - 8.0, "", 500, Ink::WHITE);
            l.tap = tap;
            l.shadow = Some(Shadow { x: 0.0, y: 2.0, b: 10.0, c: Ink(6, 20, 34, 150) });
        }
    }
}

/// One app. Its name stands under it on the home screen and is not part of the picture.
fn icon(b: &mut B) {
    b.card();
    let c = if matches!(b.s.key, "white" | "mist" | "sand" | "rose" | "mint") { b.accent() } else { b.l.accent.unwrap_or(b.ink()) };
    let (pkg, label) = b.own.apps.first().cloned().unwrap_or((USUAL[2].0.into(), USUAL[2].1.into()));
    let how = b.own.glyph.clone();
    mark(b, &how, (&pkg, &label), 125.0, 137.5, 196.0, c, "");
}

// ------------------------------------------------------------------------------------------------ music

fn music(b: &mut B) {
    b.card();
    let (ink, soft, accent, faint) = (b.ink(), b.soft(), b.accent(), b.faint());
    let title = b.t("{en:song}", "{th:song}");
    let cover = |b: &mut B, x: f32, y: f32, d: f32| {
        let r = d * (0.06 + b.l.round * 0.16);
        b.rect("l_cover", x, y, d, d, r, faint).tap = "music.open".into();
        b.glyph("note", x, y, d * 0.42, soft).tap = "music.open".into();
        let mut l = Layer::new(0, "image", &words::plain("l_cover"), x, y, d, d);
        l.src = "live:cover".into();
        l.crop = Some([0.5, 0.5, 1.0]);
        l.round = r;
        l.tap = "music.open".into();
        b.put(l);
    };
    let keys = |b: &mut B, x: f32, y: f32, d: f32, step: f32, all: bool| {
        if all {
            b.glyph("before", x - step, y, d * 0.8, ink).tap = "music.prev".into();
        }
        b.shape("oval", "l_plate", x, y, d * 1.35, d * 1.35, accent).tap = "music.play".into();
        let on = if accent.light() > 0.6 { Ink::rgb(0x10151c) } else { Ink::WHITE };
        for (g, src) in [("play", "paused"), ("stop", "playing")] {
            let l = b.glyph(g, x + if g == "play" { d * 0.03 } else { 0.0 }, y, d * 0.76, on);
            l.tap = "music.play".into();
            l.bind.insert("o".into(), Bind { src: src.into(), a: 0.0, b: 1.0 });
        }
        b.glyph("after", x + step, y, d * 0.8, ink).tap = "music.next".into();
    };
    match b.size {
        "wide" => {
            cover(b, 275.0, 275.0, 426.0);
            b.cut("l_title", title, 540.0, 118.0, 44.0, 410.0, "left", 600, ink);
            b.cut("l_artist", "{artist}", 540.0, 200.0, 34.0, 410.0, "left", 500, soft);
            b.bar(540.0, 284.0, 410.0, 14.0, "song", accent);
            keys(b, 745.0, 414.0, 92.0, 148.0, true);
        }
        "bar" => {
            cover(b, 142.0, 135.0, 176.0);
            b.cut("l_title", title, 262.0, 96.0, 42.0, 416.0, "left", 600, ink);
            b.cut("l_artist", "{artist}", 262.0, 178.0, 32.0, 416.0, "left", 500, soft);
            keys(b, 780.0, 135.0, 88.0, 132.0, false);
        }
        "small" => {
            cover(b, 128.0, 130.0, 136.0);
            b.cut("l_title", title, M, 254.0, 36.0, 384.0, "left", 600, ink);
            b.cut("l_artist", "{artist}", M, 318.0, 28.0, 384.0, "left", 500, soft);
            keys(b, 250.0, 436.0, 84.0, 138.0, true);
        }
        "half" => keys(b, 250.0, 135.0, 104.0, 152.0, true),
        _ => {
            cover(b, 505.0, 360.0, 580.0);
            b.cut("l_title", title, 505.0, 728.0, 52.0, 860.0, "", 600, ink);
            b.cut("l_artist", "{artist}", 505.0, 808.0, 36.0, 860.0, "", 500, soft);
            b.bar(150.0, 874.0, 710.0, 14.0, "song", accent);
            keys(b, 505.0, 988.0, 104.0, 210.0, true);
        }
    }
    b.d.tap = "music.open".into();
}

// ------------------------------------------------------------------------------------------------ one's own things

fn note(b: &mut B) {
    b.card();
    let (ink, accent) = (b.ink(), b.accent());
    let said = if b.own.title.trim().is_empty() {
        b.t("Write something nice to yourself here", "เขียน\u{200b}อะไรดีๆ ถึง\u{200b}ตัวเอง\u{200b}ตรงนี้").to_string()
    } else {
        b.own.title.trim().replace(['{', '}'], "")
    };
    let (w, h) = (b.w, b.h);
    if b.size == "bar" {
        b.rect("l_mark", 68.0, 135.0, 12.0, 146.0, 6.0, accent);
        b.lines("l_words", &said, 108.0, 45.0, 840.0, 180.0, 46.0, "left", 600, ink);
        return;
    }
    let cap = match b.size {
        "small" => 42.0,
        "wide" => 58.0,
        "tall" => 46.0,
        _ => 80.0,
    };
    let m = if b.size == "big" { 90.0 } else { M };
    b.rect("l_mark", m + 40.0, m + 14.0, 80.0, 12.0, 6.0, accent);
    b.lines("l_words", &said, m, m + 50.0, w - m * 2.0, h - m * 2.0 - 60.0, cap, "left", 600, ink);
}

/// Time and date in white at the bottom of a picture.
fn below(b: &mut B) {
    let c = b.clock();
    let (w, h) = (b.w, b.h);
    let (m, cap) = match b.size {
        "small" => (54.0, 70.0),
        "wide" => (62.0, 96.0),
        "tall" => (54.0, 84.0),
        _ => (80.0, 140.0),
    };
    b.say("l_time", c, m, h - m - cap * 1.1, cap, w - m * 2.0, "left", 600, Ink::WHITE);
    b.say("l_date", b.t("{EEE d MMMM}", "{th:EEE d MMMM}"), m, h - m - cap * 0.16, cap * 0.34, w - m * 2.0, "left", 500, Ink(255, 255, 255, 235));
}
/// Makes the lower part of a picture darker, so that white words can be read.
fn shade(b: &mut B, much: u8) {
    let (w, h) = (b.w, b.h);
    let l = b.rect("l_shade", w / 2.0, h * 0.7, w, h * 0.6, 0.0, Ink(6, 20, 34, 0));
    l.fill2 = Ink(6, 20, 34, much);
    l.mask = true;
}

fn photo(b: &mut B) {
    b.over = true;
    let (w, h, r) = (b.w, b.h, b.round(b.w.min(b.h)));
    if b.own.photo.is_empty() {
        // a drawing holds the place until there is a picture
        let l = b.rect("l_photo", w / 2.0, h / 2.0, w, h, r, Ink::rgb(0x8ec9ea));
        l.fill2 = Ink::rgb(0xe8f5fc);
        let l = b.shape("oval", "l_photo", w * 0.72, h * 0.3, w.min(h) * 0.24, w.min(h) * 0.24, Ink::rgb(0xff7657));
        l.mask = true;
        for (d, c) in [("M0 .55C.2 .3 .35 .35 .5 .5S.8 .7 1 .4V1H0Z", 0x4fa9d8), ("M0 .7C.2 .6 .3 .75 .5 .72S.8 .5 1 .68V1H0Z", 0x0068b0)] {
            let l = b.shape("path", "l_photo", w / 2.0, h * 0.62, w, h * 0.76, Ink::rgb(c));
            l.d = d.into();
            l.mask = true;
        }
    } else {
        let mut l = Layer::new(0, "image", &words::plain("l_photo"), w / 2.0, h / 2.0, w, h);
        l.src = b.own.photo.clone();
        l.crop = Some([0.5, 0.5, 1.0]);
        l.round = r;
        b.put(l);
    }
    shade(b, 170);
    below(b);
}

fn scene(b: &mut B) {
    b.over = true;
    let (w, h, r) = (b.w, b.h, b.round(b.w.min(b.h)));
    let name = if b.own.scene == "winter" { "winter" } else { "town" };
    let mut l = Layer::new(0, "scene", &words::plain("l_scene"), w / 2.0, h / 2.0, w, h);
    l.shape = name.into();
    l.round = r;
    l.speed = 0.0;
    l.crop = Some([0.5, if b.size == "wide" { 0.46 } else { 0.54 }, 1.0]);
    b.put(l);
    shade(b, 120);
    below(b);
}

fn solid(b: &mut B) {
    b.card();
    let (ink, soft, accent) = (b.ink(), b.soft(), b.accent());
    let (x, y, d) = match b.size {
        "wide" => (690.0, 275.0, 560.0),
        "small" => (250.0, 210.0, 440.0),
        _ => (505.0, 420.0, 900.0),
    };
    let mut l = Layer::new(0, "model", "Shark", x, y, d, d);
    l.model = Some(Model { src: "shark.glb".into(), yaw: -32.0, pitch: 14.0, ..Default::default() });
    b.put(l);
    let date = b.t("{EEE d MMM}", "{th:EEE d MMM}");
    match b.size {
        "wide" => {
            b.say("l_time", b.clock(), M, 238.0, 104.0, 360.0, "left", 600, ink);
            b.say("l_date", date, M, 366.0, 36.0, 360.0, "left", 500, accent);
        }
        "small" => {
            b.say("l_time", b.clock(), M, 446.0, 54.0, 210.0, "left", 600, ink);
            b.say("l_date", b.t("{EEE d}", "{th:EEE d}"), 438.0, 450.0, 30.0, 160.0, "right", 500, soft);
        }
        _ => {
            b.say("l_time", b.clock(), 505.0, 868.0, 130.0, 860.0, "", 600, ink);
            b.say("l_date", date, 505.0, 1010.0, 40.0, 860.0, "", 500, accent);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_recipe_can_be_written_down() {
        let own = Own {
            title: "Trip".into(),
            date: (2027, 4, 13),
            places: vec![3, 4],
            apps: vec![("a.b".into(), "App".into())],
            photo: "p.png".into(),
            scene: "winter",
            hand: false,
            twelve: true,
            names: false,
            real: true,
            glyph: "abc".into(),
        };
        let m = Made {
            key: "count".into(),
            size: "bar".into(),
            look: Look { style: 3, accent: Some(Ink::rgb(0xff7657)), font: "Itim".into(), round: 0.25, thai: true },
            own,
        };
        assert_eq!(Made::read(&m.text()), Some(m));
        let m = Made::read("{}").unwrap();
        assert_eq!((m.look, m.own), (Look::default(), Own::default()));
        assert_eq!(Made::read("no"), None);
    }
    #[test]
    fn finds_the_usual_apps() {
        let all = [("com.bank.app", "Bank"), ("com.sec.android.app.camera", "Camera"), ("com.samsung.android.dialer", "Phone"), ("com.android.dialer", "Phone 2")]
            .map(|(a, b)| (a.to_string(), b.to_string()));
        assert_eq!(usual(&all).iter().map(|a| a.1.as_str()).collect::<Vec<_>>(), ["Phone", "Camera"]);
    }

    #[test]
    fn makes_every_widget() {
        for r in &ALL {
            for s in r.sizes {
                for thai in [false, true] {
                    let d = r.make(s, &Look { thai, ..Default::default() }, &Own::default());
                    assert_eq!((d.w, d.h, d.kind.as_str()), store::size(s, (1080.0, 2340.0)), "{} {s}", r.key);
                    assert!(d.layers.len() > 1, "{} {s}", r.key);
                    assert_eq!(Doc::parse(&d.text()).unwrap(), d, "{} {s}", r.key);
                    for l in d.layers.iter().filter(|l| l.kind == "text") {
                        assert!(l.size >= 20.0, "{} {s}: {} is only {} high", r.key, l.name, l.size);
                    }
                }
            }
        }
    }
}
