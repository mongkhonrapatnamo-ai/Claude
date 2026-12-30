//! A harbour town on its hill, seen across the bay from a wooden pier. Everything is painted here, block by block: old shophouses along the water,
//! houses up the slope, a chedi on top, a lighthouse on its cape, limestone islands, boats. It is lit by the hour, and it lives: windows go on and
//! off, the sea moves, smoke rises, the light turns.

use std::f64::consts::PI;

/// Rows below the ground line, the front of the pier.
pub const UNDER: i32 = 32;
/// How high above the ground line the sea ends at the sky.
const HORIZON: i32 = 128;

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Weather {
    Clear,
    Snow,
    Rain,
    Blossom,
}

impl Weather {
    pub fn named(n: &str) -> Option<Weather> {
        Some(match n {
            "clear" => Weather::Clear,
            "snow" => Weather::Snow,
            "rain" => Weather::Rain,
            "blossom" => Weather::Blossom,
            _ => return None,
        })
    }
    /// When nobody has chosen one: snow in December and January, blossoms in March and April, showers of a few hours from May to October, and else a
    /// clear sky. The same for the same hour, however often it is asked.
    pub fn season(year: i32, month: u32, day: u32, hour: u32) -> Weather {
        match month {
            12 | 1 => Weather::Snow,
            3 | 4 => Weather::Blossom,
            5..=10 if hash((month * 31 + day) as i32, (hour / 3) as i32, 120 + year % 100) < 0.3 => Weather::Rain,
            _ => Weather::Clear,
        }
    }
}

/// How old the moon is, 0..1 (0 = new, 0.5 = full), at a moment given in seconds since 1970.
pub fn moon_at(unix: i64) -> f64 {
    let d = (unix - 947_182_440) as f64 / 86_400.0 / 29.530588;
    d - d.floor()
}

// ------------------------------------------------------------------------------------------------ small tools

#[derive(Clone, Copy, PartialEq, Debug)]
struct Rgb(f64, f64, f64);

impl Rgb {
    fn mix(self, b: Rgb, t: f64) -> Rgb {
        Rgb(self.0 + (b.0 - self.0) * t, self.1 + (b.1 - self.1) * t, self.2 + (b.2 - self.2) * t)
    }
}
const fn c(rgb: u32) -> Rgb {
    Rgb((rgb >> 16 & 255) as f64, (rgb >> 8 & 255) as f64, (rgb & 255) as f64)
}
const SNOW_TOP: Rgb = c(0xF1F5FC);
const SNOW_LOW: Rgb = c(0xBCCBE6);
const WOOD: Rgb = c(0x8A6146);
const DARK_WOOD: Rgb = c(0x5C4032);
const STONE: Rgb = c(0xB4AFA4);
const DARK_STONE: Rgb = c(0x7E7C80);
const WHITE: Rgb = c(0xF2EFE6);
const GOLD: Rgb = c(0xE8B84A);
const PANE: Rgb = c(0x5A7488);
const FRAME: Rgb = c(0xEDE6D6);

const BAYER: [i32; 16] = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];
/// -.5 .. .5, in the pattern old screens used to mix two colours.
fn mesh(x: i32, y: i32) -> f64 {
    BAYER[((y & 3) * 4 + (x & 3)) as usize] as f64 / 16.0 - 0.47
}
pub(crate) fn hash(x: i32, y: i32, k: i32) -> f64 {
    let h = x.wrapping_mul(374_761_393).wrapping_add(y.wrapping_mul(668_265_263)).wrapping_add(k.wrapping_mul(1_274_126_177)) as u32;
    let h = (h ^ (h >> 13)).wrapping_mul(1_274_126_177);
    ((h ^ (h >> 16)) & 0xFFFF) as f64 / 65536.0
}
fn soft(u: f64) -> f64 {
    let u = u.clamp(0.0, 1.0);
    u * u * (3.0 - 2.0 * u)
}
fn wave(x: f64, k: i32) -> f64 {
    let i = x.floor() as i32;
    hash(i, k, 0) + (hash(i + 1, k, 0) - hash(i, k, 0)) * soft(x - i as f64)
}
fn round(x: f64) -> i32 {
    x.round_ties_even() as i32
}
fn pack(r: f64, g: f64, b: f64) -> u32 {
    let n = |v: f64| (v as i32).clamp(0, 255) as u32;
    0xFF00_0000 | n(r) << 16 | n(g) << 8 | n(b)
}
fn open(p: u32) -> Rgb {
    c(p & 0xFF_FFFF)
}

/// Dice that always fall the same way for the same seed, so that the town is the same on every phone.
struct Dice {
    a: [i32; 56],
    next: usize,
    other: usize,
}
impl Dice {
    fn new(seed: i32) -> Dice {
        let mut a = [0i32; 56];
        let mut mj = 161_803_398 - seed.abs();
        a[55] = mj;
        let mut mk = 1;
        let mut ii = 0;
        for _ in 1..55 {
            ii += 21;
            if ii >= 55 {
                ii -= 55;
            }
            a[ii] = mk;
            mk = mj - mk;
            if mk < 0 {
                mk += i32::MAX;
            }
            mj = a[ii];
        }
        for _ in 1..5 {
            for i in 1..56 {
                let mut n = i + 30;
                if n >= 55 {
                    n -= 55;
                }
                a[i] = a[i].wrapping_sub(a[1 + n]);
                if a[i] < 0 {
                    a[i] += i32::MAX;
                }
            }
        }
        Dice { a, next: 0, other: 21 }
    }
    /// 0..1
    fn real(&mut self) -> f64 {
        self.next = if self.next + 1 >= 56 { 1 } else { self.next + 1 };
        self.other = if self.other + 1 >= 56 { 1 } else { self.other + 1 };
        let mut v = self.a[self.next].wrapping_sub(self.a[self.other]);
        if v == i32::MAX {
            v -= 1;
        }
        if v < 0 {
            v += i32::MAX;
        }
        self.a[self.next] = v;
        v as f64 * (1.0 / i32::MAX as f64)
    }
    /// 0, 1 .. below n
    fn next(&mut self, n: i32) -> i32 {
        (self.real() * n as f64) as i32
    }
}

// ------------------------------------------------------------------------------------------------ what is painted

#[derive(Clone, Copy, PartialEq, Eq)]
enum Kind {
    Sky,
    Sea,
    Solid,
    Glass,
    Lamp,
}
use Kind::*;

/// Something painted, before any light falls on it: its colour, how much it faces the light, how much air is before it. Panes and lights belong to a
/// group that is lit or dark: 0 whenever it is dark outside, above 0 a window, below 0 a shop.
#[derive(Clone, Copy)]
struct Block {
    own: Rgb,
    face: f32,
    far: u8,
    kind: Kind,
    group: i16,
}
struct Light {
    x: f64,
    y: f64,
    r: f64,
    c: Rgb,
    power: f64,
    group: i16,
}
struct Layer {
    wide: i32,
    high: i32,
    all: Vec<Block>,
    lights: Vec<Light>,
    /// what is to be seen in the light of the hour; 0 = nothing
    lit: Vec<u32>,
}
impl Layer {
    fn new(wide: i32, high: i32) -> Layer {
        let n = (wide * high) as usize;
        Layer { wide, high, all: vec![Block { own: c(0), face: 0.0, far: 0, kind: Sky, group: 0 }; n], lights: vec![], lit: vec![0; n] }
    }
}
struct Boat {
    /// which of the layers it is
    look: usize,
    x: f64,
    h: i32,
    speed: f64,
    phase: f64,
}

/// `round` = the light from everywhere, `key` = that of the sun or the moon, both in per cent of white.
#[derive(Clone, Copy)]
struct DayLight {
    hour: f64,
    top: Rgb,
    mid: Rgb,
    low: Rgb,
    round: Rgb,
    key: Rgb,
    air: Rgb,
    lamps: f64,
    stars: f64,
}
#[allow(clippy::too_many_arguments)]
const fn light(hour: f64, top: [i32; 3], mid: [i32; 3], low: [i32; 3], round: [i32; 3], key: [i32; 3], air: [i32; 3], lamps: f64, stars: f64) -> DayLight {
    const fn f(v: [i32; 3]) -> Rgb {
        Rgb(v[0] as f64, v[1] as f64, v[2] as f64)
    }
    DayLight { hour, top: f(top), mid: f(mid), low: f(low), round: f(round), key: f(key), air: f(air), lamps, stars }
}
const fn night(hour: f64) -> DayLight {
    light(hour, [9, 13, 34], [20, 33, 74], [58, 82, 128], [25, 31, 50], [15, 18, 25], [48, 68, 112], 1.0, 1.0)
}
const DAYS: [DayLight; 11] = [
    night(0.0),
    night(4.6),
    light(5.7, [28, 40, 88], [98, 96, 154], [240, 172, 150], [40, 40, 55], [30, 21, 20], [168, 140, 162], 0.85, 0.35),
    light(6.8, [86, 132, 198], [192, 194, 216], [255, 216, 172], [58, 57, 63], [44, 34, 23], [230, 202, 190], 0.12, 0.0),
    light(9.0, [62, 134, 212], [122, 187, 234], [206, 234, 244], [66, 70, 78], [40, 38, 31], [180, 213, 234], 0.0, 0.0),
    light(15.5, [62, 128, 206], [134, 188, 228], [222, 232, 230], [66, 68, 74], [43, 38, 28], [192, 212, 226], 0.0, 0.0),
    light(17.4, [74, 108, 184], [212, 168, 172], [255, 198, 122], [58, 50, 53], [50, 33, 17], [236, 188, 152], 0.25, 0.0),
    light(18.3, [42, 43, 104], [164, 86, 130], [255, 148, 98], [42, 36, 49], [42, 22, 13], [202, 120, 122], 0.9, 0.15),
    light(19.2, [17, 24, 62], [50, 58, 116], [128, 106, 152], [27, 31, 51], [17, 17, 25], [80, 82, 134], 1.0, 0.7),
    night(20.3),
    night(24.0),
];

fn day_at(hour: f64, weather: Weather) -> DayLight {
    let hour = ((hour % 24.0) + 24.0) % 24.0;
    let mut i = 1;
    while i < DAYS.len() - 1 && DAYS[i].hour < hour {
        i += 1;
    }
    let (a, b) = (DAYS[i - 1], DAYS[i]);
    let d = if b.hour <= a.hour {
        a
    } else {
        let t = (hour - a.hour) / (b.hour - a.hour);
        DayLight {
            hour: a.hour + (b.hour - a.hour) * t,
            top: a.top.mix(b.top, t),
            mid: a.mid.mix(b.mid, t),
            low: a.low.mix(b.low, t),
            round: a.round.mix(b.round, t),
            key: a.key.mix(b.key, t),
            air: a.air.mix(b.air, t),
            lamps: a.lamps + (b.lamps - a.lamps) * t,
            stars: a.stars + (b.stars - a.stars) * t,
        }
    };
    // Clouds take the colour out of the sky, more by day than by night.
    let (grey, dim) = match weather {
        Weather::Rain => (0.62, 0.82),
        Weather::Snow => (0.34, 0.97),
        _ => return d,
    };
    let dull = |c: Rgb, k: f64| {
        let l = (c.0 * 0.3 + c.1 * 0.59 + c.2 * 0.11) * dim;
        c.mix(Rgb(l * 0.96, l, l * 1.08), k)
    };
    let rain = weather == Weather::Rain;
    DayLight {
        top: dull(d.top, grey),
        mid: dull(d.mid, grey),
        low: dull(d.low, grey),
        air: dull(d.air, grey * 0.8),
        key: d.key.mix(Rgb(0.0, 0.0, 0.0), grey * 0.7),
        lamps: (d.lamps + if rain { 0.3 } else { 0.1 }).min(1.0),
        stars: d.stars * if rain { 0.0 } else { 0.55 },
        ..d
    }
}

pub struct Town {
    columns: i32,
    rows: i32,
    /// the row of the ground line
    ground: i32,
    /// what is to be seen now, 0xFFRRGGBB
    pixels: Vec<u32>,
    hour: f64,
    weather: Weather,
    seed: i32,
    coast: i32,
    /// the town, then its boats
    layers: Vec<Layer>,
    /// which one is painted on now
    on: usize,
    chimneys: Vec<(i32, i32)>,
    air: u8,
    group: i16,
    panes: i16,
    dice: Dice,
    day: DayLight,
    beam: (i32, i32),
    boats: Vec<Boat>,
    shore: Vec<i32>,
    sky: Vec<u32>,
    cloud: Vec<u8>,
    cloud_wide: i32,
    tick: i64,
    moon: f64,
    moon_at: (f64, f64, f64),
    sun_at: (f64, f64, f64),
    /// place, brightness, phase
    stars: Vec<(i32, i32, f64, f64)>,
}

impl Town {
    /// `above`: rows above the ground line. The picture is `UNDER` rows higher than that.
    pub fn new(columns: i32, above: i32) -> Town {
        let columns = columns.max(120);
        let ground = above.max(300);
        let rows = ground + UNDER;
        Town {
            columns,
            rows,
            ground,
            pixels: vec![0; (columns * rows) as usize],
            hour: f64::NAN,
            weather: Weather::Clear,
            seed: 7,
            coast: (columns - 152).max((columns as f64 * 0.42) as i32),
            layers: vec![Layer::new(columns, rows)],
            on: 0,
            chimneys: vec![],
            air: 0,
            group: 0,
            panes: 0,
            dice: Dice::new(0),
            day: DAYS[0],
            beam: (0, 0),
            boats: vec![],
            shore: vec![0; columns as usize],
            sky: vec![0; (columns * (ground - HORIZON + 2)) as usize],
            cloud: vec![],
            cloud_wide: 1,
            tick: i64::MIN,
            moon: 0.5,
            moon_at: (0.0, 0.0, 0.0),
            sun_at: (0.0, 0.0, 0.0),
            stars: vec![],
        }
    }
    pub fn size(&self) -> (u32, u32) {
        (self.columns as u32, self.rows as u32)
    }
    /// 0xFFRRGGBB, row by row from the top.
    pub fn pixels(&self) -> &[u32] {
        &self.pixels
    }

    /// Paints the town for an hour of the day (0..24), a weather and the age of the moon. The next [`Town::step`] shows it.
    pub fn set(&mut self, hour: f64, weather: Weather, moon: f64) {
        let again = self.hour.is_nan() || weather != self.weather;
        self.hour = hour;
        self.weather = weather;
        self.moon = moon;
        self.day = day_at(hour, weather);
        if again {
            self.build();
        }
        for l in 0..self.layers.len() {
            self.shine(l);
        }
        self.heaven();
        self.tick = i64::MIN;
    }
    fn snowy(&self) -> bool {
        self.weather == Weather::Snow
    }
    fn up(&self, h: i32) -> i32 {
        self.ground - h
    }

    // -------------------------------------------------------------------------------------------- painting

    fn paint(&mut self, x: i32, y: i32, own: Rgb, face: f64, kind: Kind) {
        let (far, group) = (self.air, self.group);
        let l = &mut self.layers[self.on];
        if x < 0 || y < 0 || x >= l.wide || y >= l.high {
            return;
        }
        l.all[(y * l.wide + x) as usize] = Block { own, face: face as f32, far, kind, group };
    }
    fn put(&mut self, x: i32, y: i32, own: Rgb, face: f64) {
        self.paint(x, y, own, face, Solid);
    }
    /// A box from (x, y) down and to the right; the last column and row are not in it.
    fn fill(&mut self, x: (i32, i32), y: (i32, i32), own: Rgb, face: f64, kind: Kind) {
        for y in y.0..y.1 {
            for x in x.0..x.1 {
                self.paint(x, y, own, face, kind);
            }
        }
    }
    fn cube(&mut self, x0: i32, y0: i32, x1: i32, y1: i32, own: Rgb, face: f64) {
        self.fill((x0, x1), (y0, y1), own, face, Solid);
    }
    fn lamp(&mut self, x: i32, y: i32, own: Rgb, r: f64, power: f64) {
        self.group = 0;
        self.paint(x, y, own, 1.0, Lamp);
        self.glow(x as f64 + 0.5, y as f64 + 0.5, r, own, power);
    }
    fn glow(&mut self, x: f64, y: f64, r: f64, c: Rgb, power: f64) {
        let group = self.group;
        self.layers[self.on].lights.push(Light { x, y, r, c, power, group });
    }
    /// Snow that lies on an edge.
    fn cap(&mut self, x0: i32, x1: i32, y: i32, thick: i32) {
        if !self.snowy() {
            return;
        }
        for x in x0..x1 {
            let up = thick - (x == x0 || x == x1 - 1) as i32 - (hash(x, y, 5) < 0.22) as i32;
            for k in 0..up {
                self.put(x, y - 1 - k, if k == 0 && up > 1 { SNOW_LOW } else { SNOW_TOP }, 1.0);
            }
        }
    }

    fn build(&mut self) {
        self.dice = Dice::new(self.seed);
        self.layers.truncate(1);
        self.on = 0;
        self.layers[0].all.iter_mut().for_each(|b| b.kind = Sky);
        self.layers[0].lights.clear();
        self.chimneys.clear();
        self.boats.clear();
        self.panes = 0;
        self.group = 0;
        self.air = 0;
        self.fill((0, self.columns), (self.up(HORIZON), self.rows), c(0x2E5C78), 1.0, Sea);
        self.air = 196;
        self.island(self.coast - 34, 34, 46, 1);
        self.island(self.coast - 8, 26, 30, 2);
        self.air = 160;
        self.island(78, 22, 58, 3);
        self.island(100, 15, 30, 4);
        self.island(66, 13, 24, 5);
        self.air = 104;
        self.cape();
        self.hill();
        self.air = 0;
        self.pier();
        for x in 0..self.columns {
            let mut y = self.up(56);
            while y > 1 && self.kind(x, y - 1) == Sea {
                y -= 1;
            }
            self.shore[x as usize] = y;
        }
        self.long_tail();
        self.trawler();
        self.on = 0;
    }
    /// What is at a place of the town itself.
    fn kind(&self, x: i32, y: i32) -> Kind {
        self.layers[0].all[(y * self.columns + x) as usize].kind
    }

    /// One of the steep limestone islands of these waters: bare cliffs with streaks, green on top, eaten away at the water.
    fn island(&mut self, cx: i32, half: i32, high: i32, k: i32) {
        let foot = self.up(HORIZON) + 1;
        for x in cx - half..=cx + half {
            let u = (x - cx) as f64 / half as f64;
            let top = high as f64 * (1.0 - u.abs().powf(3.2)).max(0.0).powf(0.55) * (0.72 + 0.28 * wave(x as f64 / 7.0, k)) + 5.0 * wave(x as f64 / 2.6, k + 9) - 2.0;
            let mut h = 0;
            while (h as f64) < top {
                let t = h as f64 / top.max(1.0);
                let streak = hash(x, k, 3) * 0.5 + wave(h as f64 / 9.0 + x as f64 * 0.7, k + 20) * 0.5;
                let green = t > 0.62 + 0.3 * streak || hash(x, h, k) < 0.1 + 0.16 * t;
                if green {
                    self.put(x, foot - h, c(0x4E7A5C).mix(c(0x7BA06A), hash(x / 2, h / 2, k)), 0.7);
                } else {
                    self.put(x, foot - h, c(0x9C978E).mix(c(0xD8D0C0), streak), 0.45 + 0.5 * (if u < 0.0 { 0.8 } else { 0.35 }) + 0.2 * streak);
                }
                h += 1;
            }
            if self.snowy() && top > 6.0 {
                let mut d = 0;
                while (d as f64) < 3.0 + 3.0 * wave(x as f64 / 3.0, k + 40) {
                    self.put(x, foot - top as i32 + d, SNOW_TOP, 0.9);
                    d += 1;
                }
            }
            if u.abs() < 0.9 {
                self.put(x, foot, c(0x55606A), 0.2);
            }
        }
    }

    // -------------------------------------------------------------------------------------------- the cape and its lighthouse

    fn cape(&mut self) {
        let (foot, wide) = (self.up(100), 74);
        let top = |x: i32| 30.0 * (1.0 - (x as f64 / wide as f64).powf(2.6)).max(0.0).powf(0.7) + 4.0 * wave(x as f64 / 5.0, 61);
        for x in 0..wide {
            let t = top(x);
            let mut h = 0;
            while (h as f64) < t {
                let grass = h as f64 > t - 5.0 - 3.0 * hash(x / 2, 7, 0);
                let slab = wave(x as f64 / 4.0 + h as f64 * 0.35, 70 + h / 5);
                if grass {
                    self.put(x, foot - h, c(0x6E9A5E).mix(c(0x94B46C), hash(x, h, 8)), 0.8);
                } else {
                    self.put(x, foot - h, c(0x7A726C).mix(c(0xB6AA9A), slab), 0.35 + 0.5 * slab);
                }
                if self.snowy() && h as f64 > t - 3.0 - 2.0 * hash(x / 3, 9, 0) {
                    self.put(x, foot - h, if h as f64 > t - 2.0 { SNOW_TOP } else { SNOW_LOW }, 1.0);
                }
                h += 1;
            }
        }
        // Rocks in the surf.
        for (x, r) in [(70, 5), (79, 3), (60, 4), (87, 2)] {
            for dy in 0..r {
                for dx in -r..=r {
                    if (dx * dx) as f64 / 1.6 + ((dy * dy) as f64) < (r * r) as f64 {
                        let own = if self.snowy() && dy as f64 > r as f64 - 2.4 { SNOW_TOP } else { c(0x6A6466).mix(c(0x9A928C), hash(x + dx, dy, 0)) };
                        self.put(x + dx, foot - dy + 1, own, 0.4 + 0.1 * dy as f64);
                    }
                }
            }
        }
        for x in 0..wide + 16 {
            if hash(x, 77, 0) < 0.62 {
                self.put(x, foot + 1 + (hash(x, 78, 0) < 0.4) as i32, c(0xD8E8EE), 0.8);
            }
        }
        self.pine(6, foot - 28, 26);
        self.pine(14, foot - 29, 19);
        self.pine(56, foot - 25, 17);
        self.pine(62, foot - 21, 12);
        self.lighthouse(34, foot - top(34) as i32 + 1);
        // The keeper's house.
        self.house(41, foot - top(46) as i32 + 1, 13, 1, c(0xEFE6D2), c(0xB4583F), 3);
    }

    fn lighthouse(&mut self, cx: i32, foot: i32) {
        const HIGH: i32 = 68;
        for h in 0..HIGH {
            let half = 6.4 - 2.6 * h as f64 / HIGH as f64;
            let red = (15..27).contains(&h) || (43..54).contains(&h);
            for x in round(cx as f64 - half)..=round(cx as f64 + half) {
                let u = (x - cx) as f64 / half;
                let own = (if red { c(0xC9473B) } else { WHITE }).mix(DARK_STONE, if hash(x, h, 13) < 0.05 { 0.3 } else { 0.0 });
                self.put(x, foot - h, own, 0.95 - 0.62 * soft((u + 0.35) / 1.3));
            }
        }
        for h in [10, 33, 58] {
            self.paint(cx - 1, foot - h, c(0x3E4A58), 0.5, Glass);
            self.paint(cx - 1, foot - h - 1, c(0x3E4A58), 0.5, Glass);
        }
        self.cube(cx - 1, foot - 6, cx + 2, foot + 1, c(0x6A4A3A), 0.6);
        // The gallery, the room with the light, its roof.
        let top = foot - HIGH;
        self.cube(cx - 6, top - 1, cx + 7, top + 1, DARK_STONE, 0.7);
        for x in (cx - 6..=cx + 6).step_by(2) {
            self.put(x, top - 2, DARK_STONE, 0.7);
        }
        self.cube(cx - 6, top - 3, cx + 7, top - 2, DARK_STONE, 0.9);
        self.fill((cx - 3, cx + 4), (top - 9, top - 1), c(0xF6E7A8), 1.0, Glass);
        for y in top - 9..top - 1 {
            self.put(cx - 4, y, c(0x40444C), 0.6);
            self.put(cx + 4, y, c(0x40444C), 0.5);
        }
        for k in 0..4 {
            self.cube(cx - 4 + k, top - 10 - k, cx + 5 - k, top - 9 - k, c(0xB23E34), 1.0 - k as f64 * 0.05);
        }
        self.put(cx, top - 14, c(0x40444C), 0.8);
        self.put(cx, top - 15, c(0x40444C), 0.8);
        self.cap(cx - 3, cx + 4, top - 11, 3);
        self.cap(cx - 6, cx - 3, top - 3, 1);
        self.cap(cx + 4, cx + 7, top - 3, 1);
        self.beam = (cx, top - 5);
        self.group = 0;
        self.glow(cx as f64 + 0.5, top as f64 - 5.0, 30.0, c(0xFFE9A8), 0.9);
    }

    // -------------------------------------------------------------------------------------------- the hill

    /// How high the ground is behind the water front.
    fn slope(&self, x: i32) -> f64 {
        let u = (x - self.coast) as f64 / (self.columns - self.coast) as f64;
        104.0 + 106.0 * soft(u * 1.55) - 22.0 * soft((u - 0.72) / 0.5) + 5.0 * wave(x as f64 / 11.0, 90)
    }

    fn hill(&mut self) {
        let (quay, coast, columns) = (self.up(92), self.coast, self.columns);
        self.air = 96;
        for x in coast - 3..columns {
            for y in self.up(self.slope(x) as i32)..quay {
                let own = c(0x527E54).mix(c(0x86A862), wave(x as f64 / 3.0 + y as f64 * 0.31, y / 3));
                self.put(x, y, own, 0.45 + 0.4 * hash(x / 2, y / 2, 4));
            }
        }
        // Trees along the ridge, then the temple, then the houses row by row down to the water, nearer ones over those behind.
        let mut peak = coast;
        let best = |t: &Town, x: i32| t.slope(x) - (x - columns + 52).abs() as f64 * 0.25;
        for x in coast..columns {
            if best(self, x) > best(self, peak) {
                peak = x;
            }
        }
        let mut x = coast + 6;
        while x < columns + 6 {
            if (x - peak).abs() > 22 {
                let foot = self.up(self.slope(x.min(columns - 1)) as i32) + 3;
                let (r, pink) = (5 + self.dice.next(4), self.dice.next(5) == 0);
                self.tree(x, foot, r, pink);
            }
            x += 5 + self.dice.next(5);
        }
        self.air = 84;
        self.temple(peak - 25, self.up(self.slope(peak - 14) as i32) + 4);
        self.chedi(peak, self.up(self.slope(peak) as i32) + 5);
        self.tree(peak + 19, self.up(self.slope((columns - 1).min(peak + 19)) as i32) + 6, 9, true);
        const WALLS: [u32; 8] = [0xEFE0C2, 0xDDA08E, 0x9CC0CC, 0xA9CDB2, 0xEBCB7C, 0xEDEAE0, 0xCD8160, 0xB9A8CC];
        const ROOFS: [u32; 6] = [0xB8573D, 0x9C4B39, 0x5E6C86, 0x3E7A7A, 0x7A5442, 0xA44A3C];
        for (row, terrace) in [0.8, 0.56, 0.33, 0.12].into_iter().enumerate() {
            let row = row as i32;
            self.air = (78 - row * 9) as u8;
            let mut x = coast + 10 + (3 - row) * 9 + self.dice.next(6);
            while x < columns - 2 {
                let w = 12 + self.dice.next(9);
                let floors = if self.dice.next(5) < 2 { 2 } else { 1 };
                let foot = self.up((98.0 + (self.slope((x + w / 2).clamp(coast, columns - 1)) - 98.0) * terrace) as i32) + 3;
                // The wall that holds the terrace, with moss and a few loose stones.
                for q in x - 3..x + w + 4 {
                    for y in foot..foot + 5 {
                        if q >= coast + 2 {
                            let own = (if hash(q / 3, y / 2, 31) < 0.5 { STONE } else { c(0x9A948A) }).mix(c(0x6F8A5C), if hash(q / 2, y, 6) < 0.16 { 0.6 } else { 0.0 });
                            self.put(q, y, own, if (y - foot) % 2 == 1 && hash(q, y, 2) < 0.5 { 0.42 } else { 0.66 });
                        }
                    }
                }
                self.cap(x - 3, x + w + 4, foot, 1);
                if self.dice.next(6) == 0 {
                    let (r, pink) = (5 + self.dice.next(3), self.dice.next(3) == 0);
                    self.tree(x + 5, foot + 1, r, pink);
                    x += 12;
                    continue;
                }
                let wall = c(WALLS[self.dice.next(8) as usize]);
                let roof = c(ROOFS[self.dice.next(6) as usize]);
                let k = self.dice.next(1000);
                self.house(x, foot, w, floors, wall, roof, k);
                if self.dice.next(3) == 0 {
                    let (r, pink) = (3 + self.dice.next(3), self.dice.next(4) == 0);
                    self.tree(x + w + 3, foot + 1, r, pink);
                } else if self.dice.next(2) == 0 {
                    self.street_lamp(x + w + 2, foot + 1);
                }
                x += w + 3 + self.dice.next(6);
            }
        }
        self.air = 60;
        self.steps(peak - 6, quay - 34, self.up(self.slope(peak) as i32) + 8);
        self.front(quay);
    }

    /// The stairs that wind up to the temple, with a white rail.
    fn steps(&mut self, x: i32, from: i32, to: i32) {
        let (mut dir, mut at, mut turn) = (-1, x + 5, 0);
        for y in (to + 1..=from).rev() {
            let even = y % 2 == 0;
            self.cube(at - 2, y - 1, at + 3, y, if even { WHITE } else { STONE }, if even { 0.95 } else { 0.55 });
            self.put(if dir < 0 { at + 3 } else { at - 3 }, y - 2, WHITE, 0.9);
            if self.snowy() && even {
                self.cube(at - 2, y - 1, at + 2, y, SNOW_TOP, 1.0);
            }
            turn += 1;
            if turn % 2 == 0 {
                at += dir;
            }
            if turn % 26 == 0 {
                dir = -dir;
                self.street_lamp(at + 4 * dir, y);
            }
        }
    }

    fn tree(&mut self, x: i32, foot: i32, r: i32, pink: bool) {
        let spring = self.weather == Weather::Blossom;
        let (dark, mid, pale) = if spring && (pink || hash(x, foot, 0) < 0.5) {
            (c(0xC46A92), c(0xEE9EBE), c(0xFFD2E0))
        } else if pink {
            (c(0x5E7C44), c(0x8AA658), c(0xB4C774))
        } else {
            (c(0x34604C), c(0x528458), c(0x86AE68))
        };
        self.cube(x, foot - r, x + 2, foot, DARK_WOOD, 0.5);
        let f = r as f64;
        let puffs = [(-f * 0.55, -f * 1.1, f * 0.62), (f * 0.6, -f * 1.15, f * 0.6), (0.0, -f * 1.75, f * 0.7), (-f * 0.15, -f * 1.05, f * 0.72)];
        for dy in -((f * 2.6) as i32)..=0 {
            for dx in -r - 2..=r + 2 {
                let (mut best, mut up, mut side) = (-9.0, 0.0, 0.0);
                for p in puffs {
                    let (ax, ay) = ((dx as f64 - p.0) / p.2, (dy as f64 - p.1) / p.2);
                    let d = ax * ax + ay * ay;
                    if d < 1.0 && 1.0 - d > best {
                        (best, up, side) = (1.0 - d, -ay, -ax);
                    }
                }
                if best < 0.0 || best < 0.16 && hash(x + dx, foot + dy, 3) < 0.45 {
                    continue;
                }
                let light = 0.5 * up + 0.35 * side + (hash(x + dx, foot + dy, 7) - 0.5) * 0.7;
                let own = if self.snowy() && up + (hash(x + dx, foot + dy, 8) - 0.5) * 0.5 > 0.34 {
                    if light > 0.3 { SNOW_TOP } else { SNOW_LOW }
                } else if light > 0.34 {
                    pale
                } else if light > -0.12 {
                    mid
                } else {
                    dark
                };
                self.put(x + dx, foot + dy, own, 0.75 + 0.25 * light);
            }
        }
    }

    fn pine(&mut self, x: i32, foot: i32, high: i32) {
        self.cube(x, foot - 3, x + 1, foot + 1, DARK_WOOD, 0.5);
        let f = x as f64;
        for r in 0..high - 2 {
            let step = (high / 5).max(4);
            let half = (r % step) as f64 * 0.5 + r as f64 * 0.2;
            for q in round(f - half)..=round(f + half) {
                let own = if r % step >= step - 1 && hash(q, r, 0) < 0.5 { c(0x24483E) } else { c(0x2F5C4C).mix(c(0x4E8060), hash(q, r, 2)) };
                self.put(q, foot - high + r, own, if q < x { 0.85 } else { 0.5 });
            }
            if self.snowy() && r % step <= 1 {
                let mut q = round(f - half - 0.4);
                while q as f64 <= f + half * 0.5 {
                    self.put(q, foot - high + r, SNOW_TOP, 1.0);
                    q += 1;
                }
            }
        }
    }

    fn street_lamp(&mut self, x: i32, foot: i32) {
        for h in 0..9 {
            self.put(x, foot - h, c(0x3C4048), 0.6);
        }
        self.put(x - 1, foot - 9, c(0x3C4048), 0.7);
        self.put(x + 1, foot - 9, c(0x3C4048), 0.7);
        self.lamp(x, foot - 9, c(0xFFD88C), 13.0, 0.85);
        self.cap(x - 1, x + 2, foot - 9, 1);
    }

    fn chedi(&mut self, cx: i32, foot: i32) {
        // Three white steps, the bell, its rings, the long point.
        let mut y = foot;
        for (half, high, own) in [(17, 3, WHITE), (14, 3, WHITE), (12, 2, c(0xD9D2C0)), (11, 3, WHITE)] {
            self.cube(cx - half, y - high, cx + half + 1, y, own, 0.85);
            self.cube(cx + half / 3, y - high, cx + half + 1, y, own, 0.55);
            self.cube(cx - half, y - high, cx + half + 1, y - high + 1, WHITE, 1.0);
            self.cap(cx - half, cx + half + 1, y - high, 2);
            y -= high;
        }
        for h in 0..20 {
            let t = h as f64 / 20.0;
            let half = 9.6 * (1.0 - t).powf(0.55) * (1.0 + 0.18 * (0.18 - t).max(0.0) / 0.18);
            for x in round(cx as f64 - half)..=round(cx as f64 + half) {
                let u = (x - cx) as f64 / half.max(1.0);
                let own = (if h == 3 || h == 4 { c(0xC08A2E) } else { GOLD }).mix(c(0xFFF0B8), if u > -0.55 && u < -0.25 { 0.7 } else { 0.0 });
                self.put(x, y - 1 - h, own, 1.0 - 0.6 * soft((u + 0.2) / 1.2));
            }
        }
        y -= 20;
        self.cube(cx - 3, y - 2, cx + 4, y, c(0xC89438), 0.9);
        self.cube(cx - 2, y - 3, cx + 3, y - 2, GOLD, 1.0);
        y -= 3;
        for h in 0..19 {
            let half = if h < 5 { 2 } else { (h < 11) as i32 };
            for x in cx - half..=cx + half {
                self.put(x, y - 1 - h, if h % 2 == 0 { GOLD } else { c(0xB98430) }, if x < cx { 1.0 } else { 0.7 });
            }
        }
        self.put(cx, y - 20, c(0xFFF6D0), 1.0);
        self.put(cx - 1, y - 20, GOLD, 1.0);
        self.put(cx + 1, y - 20, GOLD, 1.0);
        self.put(cx, y - 21, GOLD, 1.0);
        if self.snowy() {
            for x in cx - 3..cx + 3 {
                self.put(x, foot - 34, SNOW_TOP, 1.0);
            }
            for x in cx - 6..cx {
                if hash(x, 1, 4) < 0.7 {
                    self.put(x, foot - 11 - 12 - (x - cx + 6) / 2, SNOW_TOP, 1.0);
                }
            }
        }
        // Lit from below at night.
        self.group = 0;
        let (x, f) = (cx as f64, foot as f64);
        self.glow(x - 15.0, f - 8.0, 34.0, c(0xFFC870), 0.62);
        self.glow(x + 13.0, f - 12.0, 26.0, c(0xFFB85A), 0.4);
        self.glow(x - 3.0, f - 36.0, 24.0, c(0xFFDC92), 0.5);
    }

    /// The hall beside it, with its roof in tiers and the points at their ends.
    fn temple(&mut self, x: i32, foot: i32) {
        self.cube(x + 3, foot - 11, x + 23, foot, WHITE, 0.8);
        for q in (x + 4..x + 22).step_by(4) {
            self.cube(q, foot - 9, q + 2, foot, c(0x8C2F2A), 0.7);
            self.put(q, foot - 9, GOLD, 1.0);
        }
        self.cube(x + 11, foot - 9, x + 15, foot, c(0x7A2A26), 0.6);
        self.fill((x + 12, x + 14), (foot - 8, foot), c(0xFFC870), 1.0, Glass);
        for tier in 0..3 {
            let (y, left, right) = (foot - 11 - tier * 4, x + tier * 4, x + 26 - tier * 4);
            for k in 0..5 {
                for q in left + k..right - k {
                    let own = if k == 0 {
                        GOLD
                    } else if (q + k) % 5 < 1 || k == 1 {
                        c(0x3F7A52)
                    } else {
                        c(0xB4452F)
                    };
                    self.put(q, y - k, own, 1.0 - 0.1 * k as f64);
                }
            }
            for (q, r) in [(left - 1, y - 1), (left - 1, y - 2), (right, y - 1), (right, y - 2)] {
                self.put(q, r, GOLD, 1.0);
            }
            if self.snowy() {
                for k in 2..5 {
                    for q in left + k..right - k {
                        if k > 2 || hash(q, y, 0) < 0.6 {
                            self.put(q, y - k, if k == 2 { SNOW_LOW } else { SNOW_TOP }, 1.0);
                        }
                    }
                }
            }
        }
        self.glow(x as f64 + 13.0, foot as f64 - 2.0, 17.0, c(0xFFC870), 0.8);
    }

    // -------------------------------------------------------------------------------------------- houses

    #[allow(clippy::too_many_arguments)]
    fn window(&mut self, x: i32, y: i32, w: i32, h: i32, shutters: Option<Rgb>, flowers: Option<Rgb>) {
        self.cube(x - 1, y - 1, x + w + 1, y + h + 1, FRAME, 0.9);
        self.panes += 1;
        self.group = self.panes;
        self.glow(x as f64 + w as f64 / 2.0, y as f64 + h as f64 / 2.0, 6.0, c(0xFFC878), 0.3);
        self.fill((x, x + w), (y, y + h), PANE, 0.5, Glass);
        self.group = 0;
        if w > 2 {
            for k in 0..h {
                self.put(x + w / 2, y + k, FRAME, 0.7);
            }
        }
        if let Some(s) = shutters {
            for k in 0..h {
                self.put(x - 2, y + k, s, if k % 2 == 0 { 0.9 } else { 0.6 });
                self.put(x + w + 1, y + k, s, if k % 2 == 0 { 0.8 } else { 0.5 });
            }
        }
        if let Some(f) = flowers {
            for k in -1..=w {
                self.put(x + k, y + h, c(0x4F7E4E), 0.8);
                if hash(x + k, y, 21) < 0.6 {
                    self.put(x + k, y + h - 1, f, 1.0);
                }
            }
        } else {
            self.cap(x - 1, x + w + 1, y + h + 1, 1);
        }
    }

    /// One house of the slope: plaster or planks, a roof of tiles, windows, and what people put on and around it.
    #[allow(clippy::too_many_arguments)]
    fn house(&mut self, x: i32, foot: i32, w: i32, floors: i32, wall: Rgb, roof: Rgb, k: i32) {
        let mut dice = Dice::new(k * 31 + 5);
        let planks = dice.next(3) == 0;
        let gable = w < 17 && dice.next(2) == 0;
        let wall = if planks { WOOD.mix(wall, 0.25) } else { wall };
        let high = floors * 10 + 1;
        let top = foot - high;
        for y in top..foot {
            for q in x..x + w {
                let stain = if hash(q, y / 2, k) < 0.06 {
                    0.22
                } else if y > foot - 3 {
                    0.14
                } else {
                    0.0
                };
                let face = (if planks && (y - top) % 3 == 2 { 0.5 } else { 0.82 }) - (if q > x + w - 3 { 0.28 } else { 0.0 }) - (if y < top + 2 { 0.34 } else { 0.0 });
                self.put(q, y, wall.mix(c(0x6E665E), stain), face);
            }
        }
        // Windows and the door.
        let paint = c([0x3F7F84, 0x4D74A8, 0xA8483C, 0x5C8A56, 0xC98A34][dice.next(5) as usize]);
        let door = x + 2 + dice.next((w - 8).max(1));
        for f in 0..floors {
            let mut q = x + 3;
            while q + 3 < x + w - 1 {
                if !(f == 0 && q + 3 > door - 2 && q < door + 6) {
                    let shutters = (dice.next(3) == 0).then_some(paint);
                    let flowers = (dice.next(4) == 0).then(|| c(if dice.next(2) == 0 { 0xE2566A } else { 0xF0A8C0 }));
                    self.window(q, foot - f * 10 - 8, 3, 4, shutters, flowers);
                }
                q += 6;
            }
        }
        self.cube(door, foot - 7, door + 4, foot, paint.mix(DARK_WOOD, 0.3), 0.7);
        self.put(door + 3, foot - 4, GOLD, 1.0);
        self.cube(door - 1, foot - 8, door + 5, foot - 7, FRAME, 0.9);
        if dice.next(3) == 0 {
            self.lamp(door + 5, foot - 7, c(0xFFCF80), 9.0, 0.7);
        }
        // The roof, two shades of tile a row, over the walls on both sides.
        if gable {
            let (half, cx) = (w / 2 + 2, x + w / 2);
            let rise = half * 3 / 4 + 1;
            for r in 0..=rise {
                let reach = round((half * r) as f64 / rise as f64);
                if r > 1 {
                    for q in cx - reach + 2..cx + reach - 1 {
                        self.put(q, top - rise + r, wall, 0.7);
                    }
                }
                for side in [-1, 1] {
                    for e in 0..2 {
                        self.put(cx + side * (reach - e), top - rise + r, roof, if side < 0 { 1.0 } else { 0.6 });
                        if self.snowy() {
                            self.put(cx + side * (reach - e), top - rise + r - 1 - (e != 0) as i32, SNOW_TOP, if side < 0 { 1.0 } else { 0.8 });
                        }
                    }
                }
            }
            if w > 12 {
                self.panes += 1;
                self.group = self.panes;
                self.paint(cx, top - rise / 2, PANE, 0.5, Glass);
                self.paint(cx, top - rise / 2 + 1, PANE, 0.5, Glass);
                self.group = 0;
            }
        } else {
            let rise = 6 + dice.next(3);
            let lean = 2 + dice.next(3);
            for r in 0..rise {
                let a = x - 2 + (rise - 1 - r) * lean / rise;
                let b = x + w + 2 - (rise - 1 - r) * lean / rise;
                for q in a..b {
                    if self.snowy() && (r < rise - 2 || r == rise - 2 && hash(q, top, 6) < 0.55) {
                        self.put(q, top - rise + r, if r == 0 || hash(q / 2, r, k) > 0.16 { SNOW_TOP } else { SNOW_LOW }, 1.0);
                    } else {
                        let own = if r % 2 == 1 { roof.mix(DARK_WOOD, 0.28) } else { roof };
                        self.put(q, top - rise + r, own, if (q + r / 2 * 2) % 4 == 0 { 0.74 } else { 0.98 });
                    }
                }
            }
            for q in x - 1..x + w + 1 {
                self.put(q, top, c(0x4A3A34), 0.3);
            }
            self.cap(x - 2 + lean, x + w + 2 - lean, top - rise, 1);
        }
        let over = top - if gable { 4 } else { 7 };
        match dice.next(6) {
            0 | 1 => {
                let q = x + w - 5;
                self.cube(q, over - 5, q + 3, over + 2, c(0x9A5A48), 0.7);
                self.cube(q - 1, over - 6, q + 4, over - 5, c(0xB8745C), 0.9);
                self.cap(q - 1, q + 4, over - 6, 2);
                self.chimneys.push((q + 1, over - 8));
            }
            // an aerial
            2 => {
                for h in 0..8 {
                    self.put(x + 4, over - h, c(0x54585E), 0.6);
                }
                self.cube(x + 1, over - 7, x + 8, over - 6, c(0x54585E), 0.7);
                self.cube(x + 2, over - 5, x + 7, over - 4, c(0x54585E), 0.7);
            }
            // the water tank
            3 => {
                self.cube(x + 2, over - 4, x + 7, over + 1, c(0xC8D2D6), 0.8);
                self.cube(x + 5, over - 4, x + 7, over + 1, c(0xC8D2D6), 0.5);
                self.cap(x + 2, x + 7, over - 4, 2);
            }
            // washing on the balcony
            4 if floors > 1 => {
                let y = foot - 10;
                self.cube(x - 1, y, x + w + 1, y + 1, DARK_WOOD, 0.7);
                for q in (x..x + w).step_by(2) {
                    self.put(q, y - 1, DARK_WOOD, 0.7);
                }
                let mut q = x + 1;
                while q + 2 < x + w {
                    let long = dice.next(2);
                    let wash = c([0xE8E4DA, 0xD8605A, 0x6C9CC8, 0xF0C660][dice.next(4) as usize]);
                    self.cube(q, y + 1, q + 3, y + 4 + long, wash, 0.9);
                    q += 4;
                }
            }
            _ => {}
        }
        if dice.next(3) == 0 {
            for n in 0..26 {
                let q = x + (hash(n, k, 1) * 4.0) as i32;
                let y = foot - 1 - (hash(n, k, 2) * (high - 2).min(15) as f64) as i32;
                self.put(q, y, c(0x4C7C4A).mix(c(0x86AC5E), hash(n, k, 3)), 0.8);
            }
        }
    }

    /// One of the old shophouses at the water: an arcade below, tall shutters above, white stucco, the tiles behind it.
    fn shophouse(&mut self, x: i32, foot: i32, w: i32, wall: Rgb, k: i32) {
        let mut dice = Dice::new(k * 77 + 3);
        let top = foot - 29;
        for y in top..foot {
            for q in x..x + w {
                self.put(q, y, wall.mix(c(0x7A7068), if hash(q, y / 3, k) < 0.07 { 0.2 } else { 0.0 }), if q > x + w - 2 { 0.56 } else { 0.84 });
            }
        }
        // The tiles, seen over the front.
        for r in 0..5 {
            for q in x + 1..x + w - 1 {
                let own = if self.snowy() && r > 0 {
                    SNOW_TOP
                } else if r % 2 == 0 {
                    c(0xB45A40)
                } else {
                    c(0x8E4636)
                };
                self.put(q, top - 1 - r, own, if q % 3 == 0 { 0.7 } else { 0.95 });
            }
        }
        // Cornices, and a curved gable on some.
        self.cube(x, top, x + w, top + 2, WHITE, 1.0);
        self.cube(x, top + 2, x + w, top + 3, WHITE, 0.45);
        self.cube(x, foot - 14, x + w, foot - 12, WHITE, 0.95);
        self.cube(x, foot - 12, x + w, foot - 11, WHITE, 0.4);
        for q in (x..x + w).step_by(2) {
            self.put(q, top - 1, WHITE, 0.8);
        }
        if dice.next(2) == 0 {
            let m = x + w / 2;
            self.cube(m - 5, top - 2, m + 6, top, wall, 0.9);
            self.cube(m - 3, top - 4, m + 4, top - 2, wall, 0.9);
            self.cube(m - 5, top - 3, m - 3, top - 2, WHITE, 1.0);
            self.cube(m + 4, top - 3, m + 6, top - 2, WHITE, 1.0);
            self.cube(m - 3, top - 5, m + 4, top - 4, WHITE, 1.0);
            self.put(m, top - 2, WHITE, 1.0);
            self.cap(m - 3, m + 4, top - 5, 2);
        } else {
            self.cap(x, x + w, top - 1, 2);
        }
        // Pillars between the houses.
        self.cube(x, top, x + 1, foot, WHITE, 0.95);
        self.cube(x + w - 1, top, x + w, foot, WHITE, 0.6);
        let paint = c([0x2F7F86, 0x3F6CA6, 0x8E3E3A, 0x5B8B57, 0xE8E2D2][dice.next(5) as usize]);
        let n = if w >= 18 { 3 } else { 2 };
        let gap = (w - 2 - n * 4) / (n + 1);
        for i in 0..n {
            let q = x + 1 + gap + i * (4 + gap);
            let open = dice.next(3) > 0;
            self.panes += 1;
            self.group = self.panes;
            self.cube(q - 1, top + 5, q + 5, top + 14, WHITE, 0.9);
            self.put(q - 1, top + 5, wall, 0.8);
            self.put(q + 4, top + 5, wall, 0.8);
            for y in top + 6..top + 14 {
                for e in 0..4 {
                    if open && (e == 1 || e == 2) {
                        self.paint(q + e, y, PANE, 0.5, Glass);
                    } else {
                        self.put(q + e, y, paint, if y % 2 == 0 { 0.92 } else { 0.6 });
                    }
                }
            }
            self.group = 0;
            if dice.next(3) == 0 {
                self.cube(q - 1, top + 13, q + 5, top + 14, c(0x4F7E4E), 0.8);
                self.put(q, top + 12, c(0xE2566A), 1.0);
                self.put(q + 2, top + 12, c(0xF6C0CC), 1.0);
                self.put(q + 4, top + 12, c(0xE2566A), 1.0);
            }
        }
        // Below: the arcade with a shop inside, or its folding doors.
        let shop = dice.next(4) > 0;
        self.group = -(1 + k % 50) as i16;
        for y in foot - 11..foot {
            for q in x + 2..x + w - 2 {
                let u = (q as f64 - (x as f64 + w as f64 / 2.0 - 0.5)) / (w as f64 / 2.0 - 2.0);
                if (y as f64) < (foot - 11) as f64 + 3.2 * u * u * u * u * 1.2 {
                    continue;
                }
                self.paint(q, y, c(if shop { 0xFFC46E } else { 0x6A4A38 }), 0.6, if shop { Glass } else { Solid });
            }
        }
        if shop {
            // What it sells stands before the light.
            for q in x + 3..x + w - 3 {
                if hash(q, k, 3) < 0.7 {
                    self.put(q, foot - 1 - (hash(q, k, 4) < 0.5) as i32, DARK_WOOD, 0.4);
                }
                self.put(q, foot - 1, DARK_WOOD, 0.5);
                if hash(q, k, 5) < 0.4 {
                    let own = c(if dice.next(2) == 0 { 0xD8604A } else { 0x5E9A5A });
                    self.put(q, foot - 3, own, 0.8);
                }
            }
            let who = x + 4 + dice.next(w - 9);
            self.cube(who, foot - 6, who + 2, foot - 2, c(0x3A3038), 0.3);
            self.put(who, foot - 7, c(0x3A3038), 0.3);
            self.put(who + 1, foot - 7, c(0x3A3038), 0.3);
            let a = c(if dice.next(2) == 0 { 0xD6534A } else { 0x3E8E86 });
            for r in 0..3 {
                for q in x + 1 - r / 2..x + w - 1 + r / 2 {
                    self.put(q, foot - 13 + r, if (q - x + 40) / 2 % 2 == 0 { a } else { WHITE }, 1.0 - r as f64 * 0.12);
                }
            }
            self.cap(x + 1, x + w - 1, foot - 13, 2);
            self.glow(x as f64 + w as f64 / 2.0, foot as f64 - 2.0, 15.0, c(0xFFBE66), 0.75);
            self.group = 0;
        } else {
            self.group = 0;
            for q in (x + 3..x + w - 3).step_by(2) {
                self.cube(q, foot - 8, q + 1, foot, c(0x8A6248), 0.7);
            }
        }
    }

    /// The front at the water: the shophouses, palms, lamps with a string of bulbs, and the quay.
    fn front(&mut self, quay: i32) {
        self.air = 44;
        let (coast, columns) = (self.coast, self.columns);
        const WALLS: [u32; 8] = [0xF0C978, 0x8FC0C4, 0xE7A595, 0xF1E6CC, 0xA7C79A, 0xC9A6C4, 0xE58F6A, 0x9DB7DA];
        let (mut x, mut n) = (coast + 9, 0);
        while x < columns {
            let w = 15 + self.dice.next(5);
            if n % 4 == 3 {
                let high = 25 + self.dice.next(6);
                let lean = if self.dice.next(2) == 0 { 1 } else { -1 };
                self.palm(x + 5, quay - 5, high, lean);
                self.bench(x + 1, quay - 5);
                x += 12;
                n += 1;
                continue;
            }
            self.shophouse(x, quay - 5, w, c(WALLS[((n * 3 + self.seed) % 8) as usize]), n + self.seed);
            x += w;
            n += 1;
        }
        self.palm(coast + 3, quay - 5, 30, -1);
        // The wall of the quay, wet at its foot, with steps down to the boats and tyres for them to lie against.
        for q in coast - 5..columns {
            for y in quay - 5..quay {
                let own = if y == quay - 5 {
                    c(0xD4CCBC)
                } else {
                    let own = if hash((q + (y - quay) / 2 % 2 * 3) / 6, (y - quay) / 2, 41) < 0.5 { STONE } else { c(0xA29A90) };
                    own.mix(c(0x4E6658), if y == quay - 1 { 0.6 } else { 0.0 })
                };
                self.put(q, y, own, if y == quay - 5 { 1.0 } else { 0.55 });
            }
        }
        for q in (coast + 14..columns).step_by(23) {
            self.cube(q, quay - 4, q + 3, quay - 1, c(0x2E2E34), 0.6);
            self.put(q + 1, quay - 3, c(0x7A7670), 0.6);
        }
        self.cap(coast - 5, columns, quay - 5, 2);
        // The lamps, with bulbs on the wire between them.
        let mut last = -1;
        for q in (coast..columns + 40).step_by(37) {
            for h in 0..17 {
                self.put(q, quay - 6 - h, c(0x343A44), 0.7);
            }
            self.cube(q - 1, quay - 24, q + 2, quay - 22, c(0x343A44), 0.8);
            self.lamp(q, quay - 22, c(0xFFDD9A), 20.0, 1.0);
            self.paint(q - 1, quay - 22, c(0xFFDD9A), 1.0, Lamp);
            self.paint(q + 1, quay - 22, c(0xFFDD9A), 1.0, Lamp);
            self.cap(q - 1, q + 2, quay - 24, 2);
            if last >= 0 {
                for e in last + 1..q {
                    let u = (e - last) as f64 / (q - last) as f64;
                    let y = quay - 22 + round(6.0 * 4.0 * u * (1.0 - u));
                    if (e - last) % 4 == 2 {
                        self.paint(e, y + 1, c(0xFFE2A0), 1.0, Lamp);
                    } else {
                        self.put(e, y, c(0x3A3E48), 0.4);
                    }
                }
            }
            last = q;
        }
    }

    fn bench(&mut self, x: i32, foot: i32) {
        self.cube(x, foot - 3, x + 8, foot - 2, WOOD, 1.0);
        self.cube(x, foot - 6, x + 8, foot - 4, WOOD, 0.8);
        for (q, y) in [(x + 1, foot - 1), (x + 6, foot - 1), (x + 1, foot - 2), (x + 6, foot - 2)] {
            self.put(q, y, DARK_STONE, 0.8);
        }
        self.cap(x, x + 8, foot - 6, 1);
    }

    fn palm(&mut self, x: i32, foot: i32, high: i32, lean: i32) {
        let bend = |t: f64| x as f64 + (lean * 6) as f64 * t * t;
        for h in 0..high {
            let q = round(bend(h as f64 / high as f64));
            self.put(q, foot - h, c(0x9A7A58), if h % 3 == 0 { 0.5 } else { 0.85 });
            self.put(q + 1, foot - h, c(0x7A5E46), if h % 3 == 0 { 0.35 } else { 0.55 });
        }
        let (cx, cy) = (round(bend(1.0)), foot - high);
        for (dx, dy, drop) in [(-1.0, -0.3, 1.0), (1.0, -0.3, 1.0), (-0.8, -0.9, 0.8), (0.8, -0.95, 0.8), (-1.0, 0.25, 0.9), (1.0, 0.3, 0.9), (0.1, -1.2, 0.5)] {
            for s in 0..11 {
                let t = s as f64 / 10.0;
                let q = round(cx as f64 + dx * 11.0 * t);
                let y = round(cy as f64 + dy * 7.0 * t + drop * 8.0 * t * t);
                self.put(q, y, c(0x3F7A50).mix(c(0x86AC5C), 1.0 - t), 0.95);
                if s > 2 {
                    self.put(q, y + 1, c(0x2F6044), 0.7);
                    if s % 2 == 0 {
                        self.put(q, y + 2, c(0x2F6044), 0.6);
                    }
                }
                if self.snowy() && s > 0 && s < 9 && dy <= 0.3 {
                    self.put(q, y - 1, SNOW_TOP, 1.0);
                }
            }
        }
        self.put(cx, cy + 1, c(0x6A4A30), 0.7);
        self.put(cx + 1, cy + 2, c(0x7A5636), 0.7);
        self.put(cx - 1, cy + 2, c(0x7A5636), 0.7);
    }

    // -------------------------------------------------------------------------------------------- the pier, near by

    fn pier(&mut self) {
        let (columns, ground, rows) = (self.columns, self.ground, self.rows);
        // The boards, seen from above, and the beams under them.
        let edge = self.up(9);
        for y in edge..ground {
            for x in 0..columns {
                let depth = (y - edge) as f64 / 9.0;
                let gap = (x as f64 - columns as f64 / 2.0) / (1.0 + depth * 0.55) / 11.0;
                let board = gap.floor() as i32;
                let joint = gap - (board as f64) < 0.09;
                let own = c(0x9A7352).mix(c(0x7A583F), hash(board, 3, 0)).mix(c(0xB99470), if hash(x / 5, y, board) < 0.16 { 0.4 } else { 0.0 });
                self.put(x, y, if joint { c(0x3C2A22) } else { own }, if joint { 0.3 } else { 0.55 + 0.45 * depth });
            }
        }
        for x in 0..columns {
            for y in ground..rows {
                let d = y - ground;
                let post = (x + 14) % 58 < 11;
                let own = if d < 9 {
                    c(0x7C5A42).mix(c(0x5E4333), hash(x / 9, d / 3, 5))
                } else if post {
                    c(0x5E4334)
                } else {
                    c(0x1C2C3C)
                };
                let face = if d == 0 {
                    0.95
                } else if d < 9 {
                    0.62 - 0.03 * d as f64 + if hash(x / 6, d, 9) < 0.2 { 0.1 } else { 0.0 }
                } else if post {
                    0.4 - 0.008 * d as f64
                } else {
                    0.2
                };
                self.put(x, y, own, face);
            }
        }
        for x in (6..columns).step_by(29) {
            self.put(x, ground + 3, c(0x2A2422), 0.4);
            self.put(x + 1, ground + 3, c(0xA8A29A), 0.8);
        }
        self.cap(0, columns, edge, 1);
        // A bollard with the rope round it, on the left.
        let (bx, by) = (15, ground - 1);
        for h in 0..21 {
            let half = if h > 16 { 6.4 } else { 4.6 };
            let mut x = (bx as f64 - half) as i32;
            while x as f64 <= bx as f64 + half {
                let own = c(0x46505C).mix(c(0x8A4A34), if hash(x, h, 17) < 0.1 { 0.6 } else { 0.0 });
                self.put(x, by - h, own, 1.0 - 0.75 * soft(((x - bx) as f64 + half * 0.5) / (half * 1.6)));
                x += 1;
            }
        }
        for k in 0..4 {
            for x in bx - 6..=bx + 6 {
                let own = c(0xD9C08E).mix(c(0xA88A5C), if (x + k) % 3 == 0 { 0.7 } else { 0.0 });
                self.put(x, by - 5 - k * 2 + (x > bx) as i32, own, if x < bx { 0.95 } else { 0.6 });
            }
        }
        for s in 0..34 {
            let t = s as f64 / 33.0;
            let x = bx - 6 - (t * 16.0) as i32;
            let y = by - 6 + (6.0 * (t * PI * 0.9).sin()) as i32;
            self.put(x, y, c(0xD9C08E), 0.9);
            self.put(x, y + 1, c(0xA88A5C), 0.6);
        }
        self.cap(bx - 6, bx + 7, by - 20, 4);
        // Crates with the catch, and a storm lamp on them, on the right.
        let cx = columns - 50;
        for i in 0..5 {
            self.fish(cx + 1 + i * 5, by - 14 - if i % 3 == 1 { 2 } else { 0 }, i % 2 == 0);
        }
        self.crate_(cx, by, 28, 13);
        self.crate_(cx + 27, by, 19, 22);
        self.storm(cx + 36, by - 22);
        // A net with its floats, hung over the crate.
        for s in 0..21i32 {
            for d in 0..9 - (s - 10).abs() / 2 {
                if (s + d) % 3 == 0 || (s - d + 30) % 3 == 0 {
                    self.put(cx + 3 + s, by - 11 + d, c(0x3F8E7A), 0.75);
                }
            }
        }
        for s in (0..21).step_by(5) {
            self.cube(cx + 2 + s, by - 13, cx + 5 + s, by - 11, if s % 10 == 0 { c(0xE2673C) } else { c(0xF2C95A) }, 0.95);
        }
        // A bucket with a tail looking out.
        let ux = cx - 15;
        for h in 0..11 {
            for x in ux - 1 - h / 5..=ux + 8 + h / 5 {
                self.put(x, by - h, c(0x4F86A8), (if h == 10 { 1.0 } else { 0.9 }) - 0.55 * soft((x - ux) as f64 / 9.0));
            }
        }
        for (x, y) in [(3, 11), (3, 12), (4, 12), (4, 13), (5, 14), (3, 14), (2, 15), (6, 15), (2, 16), (6, 16), (1, 17), (7, 17)] {
            self.put(ux + x, by - y, c(0x9FB4C4), 0.95);
            self.put(ux + x + 1, by - y, c(0x7C93A8), 0.8);
        }
    }

    fn crate_(&mut self, x: i32, foot: i32, w: i32, h: i32) {
        for y in foot - h + 1..=foot {
            for q in x..x + w {
                let r = (foot - y) % 5;
                let post = q < x + 3 || q >= x + w - 3;
                if r == 4 && !post {
                    self.put(q, y, c(0x3A2A20), 0.3);
                } else {
                    let own = (if post { c(0xA87E58) } else { c(0xC0966A) }).mix(c(0x8A6446), if hash(q / 4, y, x) < 0.2 { 0.5 } else { 0.0 });
                    self.put(q, y, own, if post { 0.95 } else { 0.8 });
                }
            }
        }
        for q in [x + 1, x + w - 2] {
            for y in (foot - h + 3..foot).step_by(5) {
                self.put(q, y, c(0x4A4A50), 0.5);
            }
        }
        self.cap(x, x + 5, foot - h + 1, 2);
        self.cap(x + w - 4, x + w, foot - h + 1, 2);
    }

    fn fish(&mut self, x: i32, y: i32, left: bool) {
        for (r, row) in [b".##....", b"####..#", b"#o#####", b"####..#", b".##...."].into_iter().enumerate() {
            for q in 0..7 {
                let a = row[if left { q } else { 6 - q }];
                if a != b'.' {
                    let own = if a == b'o' {
                        c(0x20242C)
                    } else if r < 2 {
                        c(0x7F9EB4)
                    } else {
                        c(0xD4DEE4)
                    };
                    self.put(x + q as i32, y + r as i32 - 3, own, 1.0 - r as f64 * 0.1);
                }
            }
        }
    }

    fn storm(&mut self, x: i32, foot: i32) {
        self.cube(x - 3, foot - 1, x + 4, foot + 1, c(0x3E444E), 0.8);
        self.cube(x - 2, foot - 3, x + 3, foot - 1, c(0x59616E), 0.9);
        self.fill((x - 2, x + 3), (foot - 9, foot - 3), c(0xFFD27E), 1.0, Glass);
        self.glow(x as f64 + 0.5, foot as f64 - 5.0, 26.0, c(0xFFD890), 0.8);
        self.lamp(x, foot - 5, c(0xFFE2A4), 58.0, 0.8);
        self.paint(x, foot - 6, c(0xFFF2C0), 1.0, Lamp);
        self.paint(x, foot - 4, c(0xFFB850), 1.0, Lamp);
        for y in foot - 9..foot - 3 {
            self.put(x - 3, y, c(0x3E444E), 0.7);
            self.put(x + 3, y, c(0x3E444E), 0.7);
        }
        self.cube(x - 2, foot - 11, x + 3, foot - 9, c(0x59616E), 0.9);
        self.cube(x - 1, foot - 12, x + 2, foot - 11, c(0x3E444E), 0.9);
        for (dx, dy) in [(-3, 12), (-3, 13), (-2, 14), (-1, 15), (0, 15), (1, 15), (2, 14), (3, 13), (3, 12)] {
            self.put(x + dx, foot - dy, c(0x3E444E), 0.8);
        }
        self.cap(x - 2, x + 3, foot - 11, 1);
    }

    // -------------------------------------------------------------------------------------------- boats

    fn afloat(&mut self, wide: i32, high: i32, air: u8) {
        self.layers.push(Layer::new(wide, high));
        self.on = self.layers.len() - 1;
        self.air = air;
    }

    /// A long-tail boat: the high bow with its cloths, a roof of canvas, the engine on its pole.
    fn long_tail(&mut self) {
        self.afloat(66, 34, 10);
        let water = 30;
        let bow = |x: i32| 13.0 * (((x - 4) as f64 / 54.0 - 0.52).max(0.0) / 0.48).powf(2.1);
        for x in 4..58 {
            let u = (x - 4) as f64 / 54.0;
            let top = round(water as f64 - 5.0 - 1.5 * (1.0 - u) * (1.0 - u) - bow(x));
            for y in top..=water - (if u > 0.9 { ((u - 0.9) * 100.0) as i32 } else { 0 }) - (u < 0.05) as i32 {
                let d = y - top;
                let own = match d {
                    0 => c(0xE8D2A0),
                    2 => c(0xC9473B),
                    _ => (if d == 3 { c(0x3E8E86) } else { WOOD }).mix(DARK_WOOD, if hash(x / 4, y, 0) < 0.2 { 0.4 } else { 0.0 }),
                };
                self.put(x, y, own, if d == 0 { 1.0 } else { 0.75 - 0.04 * d as f64 });
            }
        }
        for k in 0..4 {
            for h in 0..12 {
                self.put(16 + k * 7, water - 6 - h, DARK_WOOD, 0.6);
            }
        }
        for x in 13..41 {
            let u = (x - 27) as f64 / 14.0;
            let y = water - 19 + (2.4 * u * u) as i32;
            self.put(x, y, c(0x5E8C8A), 1.0);
            self.put(x, y + 1, c(0x4A7270), 0.8);
            self.put(x, y + 2, if x % 3 == 0 { WHITE } else { c(0xC9473B) }, 0.8);
            if self.snowy() {
                self.put(x, y - 1, SNOW_TOP, 1.0);
                if u.abs() < 0.8 {
                    self.put(x, y - 2, SNOW_TOP, 1.0);
                }
            }
        }
        // Cloths for good luck, garlands on the bow.
        for (k, own) in [c(0xE0453C), c(0xF2C23E), c(0xE87CA6), c(0x3FA564)].into_iter().enumerate() {
            let k = k as i32;
            for h in 0..7 - k {
                self.put(53 + k / 2 - h / 4, water - 13 + h - k, own, 0.95);
                self.put(54 + k / 2 - h / 4, water - 13 + h - k, own, 0.7);
            }
        }
        self.cube(5, water - 11, 9, water - 7, c(0x59616E), 0.7);
        for s in 0..9 {
            self.put(4 - s / 2, water - 8 + s, DARK_STONE, 0.7);
        }
        for x in [24, 34] {
            self.cube(x, water - 8, x + 5, water - 6, c(0xD9A760), 0.9);
        }
        self.lamp(27, water - 15, c(0xFFD68A), 17.0, 1.0);
        self.put(27, water - 16, DARK_STONE, 0.6);
        for x in (42..52).step_by(2) {
            self.cap(x, x + 2, water - 6 - bow(x) as i32, 1);
        }
        self.boats.push(Boat { look: self.on, x: 118.0, h: 64, speed: 0.35, phase: 0.0 });
    }

    /// A fishing boat of the gulf, in all its colours, bulbs over the deck.
    fn trawler(&mut self) {
        self.afloat(66, 50, 20);
        let water = 46;
        for x in 3..62 {
            let u = (x - 3) as f64 / 59.0;
            let top = round(water as f64 - 8.0 - 5.0 * ((0.3 - u).max(0.0) / 0.3).powf(1.6) - 8.0 * ((u - 0.55).max(0.0) / 0.45).powf(1.8));
            let cut = if u > 0.86 {
                ((u - 0.86) * 58.0) as i32
            } else if u < 0.04 {
                2
            } else {
                0
            };
            for y in top..=water - cut {
                let d = y - top;
                let own = match d {
                    0 => WHITE,
                    1 | 2 => c(0xE2673C),
                    3 => c(0xF2C95A),
                    4..=6 => c(0x2F8C94),
                    _ => c(if y > water - 2 { 0x7C2F2C } else { 0x25707A }),
                };
                self.put(x, y, own, if d == 0 { 1.0 } else { 0.8 - 0.03 * d as f64 });
            }
        }
        for x in 52..57 {
            self.put(x, water - 10, WHITE, 0.9);
        }
        self.put(56, water - 12, c(0xF2C95A), 1.0);
        // The house, its roof, the mast and the bulbs along the stays.
        self.cube(10, water - 20, 28, water - 8, c(0xF2ECDC), 0.85);
        self.cube(25, water - 20, 28, water - 8, c(0xF2ECDC), 0.5);
        self.cube(9, water - 22, 30, water - 20, c(0x2F8C94), 1.0);
        self.cube(13, water - 27, 25, water - 22, c(0xF2ECDC), 0.8);
        self.cube(12, water - 29, 27, water - 27, c(0xE2673C), 1.0);
        for x in [12, 17, 22] {
            self.window(x, water - 18, 3, 4, None, None);
        }
        self.fill((15, 18), (water - 26, water - 23), PANE, 0.5, Glass);
        self.fill((20, 23), (water - 26, water - 23), PANE, 0.5, Glass);
        self.cap(12, 27, water - 29, 2);
        self.cap(9, 13, water - 22, 1);
        self.cap(26, 30, water - 22, 1);
        self.cap(31, 52, water - 8, 1);
        for h in 0..28 {
            self.put(35, water - 8 - h, c(0x7A5A42), 0.8);
            self.put(36, water - 8 - h, c(0x5A4232), 0.5);
        }
        for s in 0..=24 {
            let t = s as f64 / 24.0;
            let (xa, ya) = (35 + (24.0 * t) as i32, water - 35 + (19.0 * t) as i32);
            self.put(xa, ya, DARK_STONE, 0.6);
            if s % 5 == 3 {
                self.lamp(xa, ya + 1, c(0xFFF0C0), 11.0, 0.55);
            }
            let (xb, yb) = (35 - (24.0 * t) as i32, (8.0 * t) as i32);
            self.put(xb, water - 35 + yb, DARK_STONE, 0.6);
            if s % 7 == 4 {
                self.lamp(xb, water - 34 + yb, c(0xFFF0C0), 9.0, 0.45);
            }
        }
        for x in 40..50i32 {
            for h in 0..4 - (x - 45).abs() / 2 {
                self.put(x, water - 9 - h, c(0x3F8E6A).mix(c(0x9AD0A8), if (x + h) % 3 == 0 { 0.6 } else { 0.0 }), 0.8);
            }
        }
        for k in 0..7 {
            self.put(37 + k, water - 36 + k % 2, c(0xD2373A), 1.0);
            self.put(37 + k, water - 35 + k % 2, if (2..=4).contains(&k) { c(0x34408C) } else { WHITE }, 1.0);
            self.put(37 + k, water - 34 + k % 2, c(0xD2373A), 0.9);
        }
        self.boats.push(Boat { look: self.on, x: (self.coast + 62) as f64, h: 86, speed: 0.0, phase: 2.0 });
    }
}

// ------------------------------------------------------------------------------------------------ what lights it and what moves in it

impl Town {
    fn mild(&self) -> f64 {
        match self.weather {
            Weather::Rain => 1.0,
            Weather::Snow => 0.9,
            _ => 0.74,
        }
    }

    /// Whether a group of lights is on. The windows go out one after the other in the evening, and a few come on early.
    fn is_on(&self, group: i16) -> bool {
        if self.day.lamps < 0.3 {
            return false;
        }
        if group == 0 {
            return true;
        }
        let g = group as i32;
        let (h, me, late) = (self.hour % 24.0, hash(g, 11, 0), hash(g, 12, 0));
        if group < 0 {
            return h > 5.6 + me && h < 21.5 + 1.8 * late;
        }
        let (from, to) = (17.3 + me * 2.2, 21.4 + late * 5.4); // to = 24 and more: after midnight
        me < 0.86 && (h > from && h < to || h < to - 24.0 || h > 4.9 + me * 1.3 && h < 9.0)
    }

    fn shine(&mut self, l: usize) {
        let mut lay = std::mem::replace(&mut self.layers[l], Layer::new(0, 0));
        let mut add = vec![[0f32; 3]; lay.all.len()];
        for s in &lay.lights {
            if !self.is_on(s.group) {
                continue;
            }
            let much = s.power * self.day.lamps;
            for y in ((s.y - s.r) as i32).max(0)..=((s.y + s.r) as i32).min(lay.high - 1) {
                for x in ((s.x - s.r) as i32).max(0)..=((s.x + s.r) as i32).min(lay.wide - 1) {
                    let (dx, dy) = (x as f64 + 0.5 - s.x, y as f64 + 0.5 - s.y);
                    let d = (dx * dx + dy * dy).sqrt() / s.r;
                    if d >= 1.0 {
                        continue;
                    }
                    // In steps with a mesh between them, not as a smooth blur.
                    let k = ((1.0 - d).powf(1.7) * 7.0 + mesh(x, y) * 0.9).round_ties_even() / 7.0;
                    if k <= 0.0 {
                        continue;
                    }
                    let k = k * (much / 255.0);
                    let a = &mut add[(y * lay.wide + x) as usize];
                    a[0] += (s.c.0 * k) as f32;
                    a[1] += (s.c.1 * k) as f32;
                    a[2] += (s.c.2 * k) as f32;
                }
            }
        }
        let (a, key, air, mild) = (self.day.round, self.day.key, self.day.air, self.mild() / 255.0);
        for (i, b) in lay.all.iter().enumerate() {
            if matches!(b.kind, Sky | Sea) {
                lay.lit[i] = 0;
                continue;
            }
            let (x, y) = (i as i32 % lay.wide, i as i32 / lay.wide);
            let mut far = b.far as f64 * mild;
            let own = if b.kind != Solid && self.is_on(b.group) {
                let id = b.group as i32;
                let glow = if b.kind == Lamp {
                    b.own
                } else if id <= 0 {
                    b.own.mix(c(0xFFB65C), if id < 0 { 0.35 } else { 0.1 })
                } else {
                    let h = hash(id, 5, 0);
                    c(if h < 0.5 {
                        0xFFCF7C
                    } else if h < 0.75 {
                        0xFFB764
                    } else if h < 0.92 {
                        0xFFE6B4
                    } else {
                        0xA8CCFF
                    })
                };
                let k = if b.kind == Lamp { 1.0 } else { 0.86 + 0.14 * hash(x, y, 2) };
                far *= 0.35;
                Rgb(glow.0 * k, glow.1 * k, glow.2 * k)
            } else {
                // By day a pane shows the sky.
                let own = match b.kind {
                    Glass => c(0x3E5264).mix(self.day.mid, 0.35 + 0.3 * hash(x + y, 3, 0)),
                    Lamp => c(0xD8D2C0),
                    _ => b.own,
                };
                let (face, m) = (b.face as f64, add[i]);
                Rgb(
                    own.0 * (a.0 / 100.0 + key.0 / 100.0 * face + m[0] as f64),
                    own.1 * (a.1 / 100.0 + key.1 / 100.0 * face + m[1] as f64),
                    own.2 * (a.2 / 100.0 + key.2 / 100.0 * face + m[2] as f64),
                )
            };
            lay.lit[i] = pack(own.0 + (air.0 - own.0) * far, own.1 + (air.1 - own.1) * far, own.2 + (air.2 - own.2) * far);
        }
        self.layers[l] = lay;
    }

    // -------------------------------------------------------------------------------------------- the sky

    fn heaven(&mut self) {
        let end = self.up(HORIZON) + 1;
        let (columns, day) = (self.columns, self.day);
        let open_sea = (72 + self.coast) as f64 / 2.0;
        // The sun comes up and goes down over the open sea.
        let high = if self.hour < 12.0 { (self.hour - 6.1) / 2.2 } else { (18.35 - self.hour) / 2.2 };
        self.sun_at = (open_sea, self.up(HORIZON) as f64 - 6.0 - high * 90.0, 11.0);
        self.moon_at = (open_sea + 2.0, self.up((HORIZON as f64 + (self.ground - HORIZON) as f64 * 0.47) as i32) as f64, 9.5);
        let (sun, moon) = (self.sun_at, self.moon_at);
        let full = 1.0 - (self.moon - 0.5).abs() * 2.0;
        for y in 0..end {
            for x in 0..columns {
                let t = (((y as f64 / end as f64 + mesh(x, y) * 0.032) * 26.0).round_ties_even() / 26.0).clamp(0.0, 1.0);
                let mut own = if t < 0.58 { day.top.mix(day.mid, t / 0.58) } else { day.mid.mix(day.low, (t - 0.58) / 0.42) };
                if self.weather != Weather::Rain {
                    let far = |p: (f64, f64, f64), k: f64| {
                        let (dx, dy) = (x as f64 - p.0, y as f64 - p.1);
                        (dx * dx + dy * dy * k).sqrt()
                    };
                    // the glow round the sun
                    if high > -0.35 && high < 1.6 {
                        let k = ((1.0 - far(sun, 1.7) / 105.0).max(0.0) * 8.0 + mesh(x, y) * 0.8).round_ties_even() / 8.0 * 0.42;
                        if k > 0.0 {
                            own = own.mix(c(0xFFE2A8), k);
                        }
                    }
                    if day.stars > 0.3 {
                        let k = ((1.0 - far(moon, 1.0) / 46.0).max(0.0) * 6.0 + mesh(x, y) * 0.8).round_ties_even() / 6.0 * 0.3 * full * day.stars;
                        if k > 0.0 {
                            own = own.mix(c(0xBFD0F0), k);
                        }
                    }
                }
                self.sky[(y * columns + x) as usize] = pack(own.0, own.1, own.2);
            }
        }
        self.disc();
        self.stars.clear();
        if day.stars > 0.1 {
            for n in 0..columns * end / 150 {
                let (x, y) = ((hash(n, 1, 50) * columns as f64) as i32, (hash(n, 2, 50) * (end - 26) as f64) as i32);
                // More of them along a band across the sky.
                let band = (y as f64 - (end as f64 * 0.62 - x as f64 * 0.55 * end as f64 / columns as f64)).abs() / 46.0;
                if hash(n, 3, 50) > 0.28 + 0.72 * (-band * band).exp() {
                    continue;
                }
                let (dx, dy) = (x as f64 - moon.0, y as f64 - moon.1);
                if (dx * dx + dy * dy).sqrt() < 16.0 {
                    continue;
                }
                let b = hash(n, 4, 50);
                let b = if b > 0.93 {
                    1.0
                } else if b > 0.6 {
                    0.55
                } else {
                    0.26
                };
                self.stars.push((x, y, b * day.stars * (1.0 - 0.5 * y as f64 / end as f64), hash(n, 5, 50) * 6.28));
            }
        }
        self.clouds(end);
    }

    fn over(&mut self, x: i32, y: i32, own: Rgb, k: f64) {
        if x < 0 || x >= self.columns || y < 0 || y > self.up(HORIZON) {
            return;
        }
        let p = &mut self.sky[(y * self.columns + x) as usize];
        let o = open(*p).mix(own, k);
        *p = pack(o.0, o.1, o.2);
    }

    fn disc(&mut self) {
        if self.weather == Weather::Rain {
            return;
        }
        let round_ = |p: (f64, f64, f64)| {
            let mut all = vec![];
            let mut y = (p.1 - p.2) as i32;
            while y as f64 <= p.1 + p.2 {
                let mut x = (p.0 - p.2) as i32;
                while x as f64 <= p.0 + p.2 {
                    all.push((x, y));
                    x += 1;
                }
                y += 1;
            }
            all
        };
        let (sx, sy, sr) = self.sun_at;
        let sea = self.up(HORIZON) as f64;
        for (x, y) in round_(self.sun_at) {
            let (dx, dy) = (x as f64 - sx, y as f64 - sy);
            if dx * dx + dy * dy < sr * sr && self.day.stars < 0.5 {
                let k = ((y as f64 - sy + sr) / (2.0 * sr) * (1.2 - (sea - sy) / 140.0)).clamp(0.0, 0.9);
                self.over(x, y, c(0xFFF3CC).mix(c(0xFF9A5C), k), 0.96);
            }
        }
        if self.day.stars < 0.3 {
            return;
        }
        let (mx, my, mr) = self.moon_at;
        let (age, turn) = (self.moon, (self.moon * 2.0 * PI).cos());
        for (x, y) in round_(self.moon_at) {
            let (u, v) = ((x as f64 - mx) / mr, (y as f64 - my) / mr);
            if u * u + v * v >= 1.0 {
                continue;
            }
            // The edge of its light is half an ellipse.
            let edge = (1.0 - v * v).sqrt() * turn;
            let light = if age < 0.5 { u > edge } else { u < -edge };
            let spot = (-((u + 0.3) * (u + 0.3) + (v + 0.2) * (v + 0.2)) * 9.0).exp()
                + (-((u - 0.32) * (u - 0.32) + (v - 0.05) * (v - 0.05)) * 16.0).exp() * 0.8
                + (-((u + 0.1) * (u + 0.1) + (v - 0.5) * (v - 0.5)) * 20.0).exp() * 0.7;
            let own = if light {
                c(0xFFF8E0).mix(c(0xC9C4B8), (spot.min(1.0) * 3.0 + mesh(x, y) * 0.6).round_ties_even() / 3.0 * 0.75)
            } else {
                self.day.top.mix(c(0x8C9AC0), 0.16)
            };
            self.over(x, y, own, (if light { 0.98 } else { 0.7 }) * (self.day.stars * 1.4).min(1.0));
        }
    }

    /// Heaps with a flat foot, lit from above. They are painted once and then pass by.
    fn clouds(&mut self, end: i32) {
        self.cloud_wide = self.columns + 190;
        let wide = self.cloud_wide;
        self.cloud = vec![0; (wide * end) as usize];
        let mut dice = Dice::new(self.seed + 100);
        let rain = self.weather == Weather::Rain;
        let many = match self.weather {
            Weather::Rain => 17,
            Weather::Snow => 8,
            _ => 7,
        } * wide
            / 460;
        for n in 0..many {
            let at = dice.real();
            let foot = (end as f64 * (0.2 + 0.68 * at)) as i32;
            let cx = ((n as f64 + 0.2 + 0.6 * dice.real()) * wide as f64 / many as f64) as i32;
            let size = (6.0 + 11.0 * dice.real()) * (1.25 - 0.7 * at) * if rain { 1.5 } else { 1.0 };
            let half = (size * (2.2 + 1.8 * dice.real())) as i32;
            let puffs: Vec<(f64, f64, f64)> = (0..7 + half / 4)
                .map(|_| {
                    let u = dice.real() * 2.0 - 1.0;
                    let hump = (1.0 - u * u).powf(0.8) * (0.55 + 0.45 * (u * 2.6 + n as f64 * 1.9).sin());
                    let y = -size * 0.55 * hump.max(0.0) * dice.real();
                    (u * half as f64, y, 2.0 + size * (0.18 + 0.5 * hump.max(0.0)) * (0.55 + 0.45 * dice.real()))
                })
                .collect();
            for dy in (-size * 1.4) as i32..=0 {
                for dx in -half - 8..=half + 8 {
                    let mut top = if dx.abs() < half { 2.2 * (1.0 - (dx * dx) as f64 / (half * half) as f64).sqrt() } else { 0.0 };
                    for p in &puffs {
                        let q = p.2 * p.2 - (dx as f64 - p.0) * (dx as f64 - p.0);
                        if q > 0.0 {
                            top = top.max(q.sqrt() - p.1);
                        }
                    }
                    if -dy as f64 > top || top < 1.0 {
                        continue;
                    }
                    let (x, y) = ((cx + dx).rem_euclid(wide), foot + dy);
                    if y < 0 || y >= end {
                        continue;
                    }
                    let (depth, m) = (top + dy as f64, mesh(x, y));
                    let b = &mut self.cloud[(y * wide + x) as usize];
                    *b = if depth < 1.6 + m * 1.5 {
                        3
                    } else if dy as f64 > -2.4 + m * 2.0 {
                        1
                    } else if depth < top * 0.45 + m * 3.0 || *b == 3 {
                        2
                    } else if *b != 0 {
                        *b
                    } else if depth > top * 0.75 + m * 3.0 {
                        1
                    } else {
                        2
                    };
                }
            }
        }
    }

    // -------------------------------------------------------------------------------------------- time goes on

    /// Moves everything that moves, ten times a second at most. `time` in seconds. True = there is a new picture.
    pub fn step(&mut self, time: f64) -> bool {
        let tick = (time * 10.0).floor() as i64;
        if tick == self.tick || self.hour.is_nan() {
            return false;
        }
        self.tick = tick;
        let t = tick as f64 / 10.0;
        let end = self.up(HORIZON) + 1;
        self.above(t, end);
        for (p, l) in self.pixels.iter_mut().zip(&self.layers[0].lit) {
            if *l != 0 {
                *p = *l;
            }
        }
        self.light_turns(t);
        self.smoke(t);
        self.people(t);
        self.sea(t, end);
        // far boats first
        let mut boats = std::mem::take(&mut self.boats);
        boats.sort_by_key(|b| -b.h);
        for b in &boats {
            self.float(b, t);
        }
        self.boats = boats;
        self.fin(t);
        // What stands on the pier is before the water and the boats.
        let from = (self.up(60) * self.columns) as usize;
        for (p, l) in self.pixels[from..].iter_mut().zip(&self.layers[0].lit[from..]) {
            if *l != 0 {
                *p = *l;
            }
        }
        if self.day.stars < 0.4 && self.weather != Weather::Rain {
            self.gulls(t);
        }
        match self.weather {
            Weather::Rain => self.rain(t),
            Weather::Blossom => self.petals(t),
            _ => {}
        }
        true
    }

    fn mark(&mut self, x: i32, y: i32, own: Rgb, k: f64) {
        if x < 0 || y < 0 || x >= self.columns || y >= self.rows || k <= 0.0 {
            return;
        }
        let p = &mut self.pixels[(y * self.columns + x) as usize];
        let o = open(*p).mix(own, k.min(1.0));
        *p = pack(o.0, o.1, o.2);
    }
    fn clear(&self, x: i32, y: i32) -> bool {
        x >= 0 && y >= 0 && x < self.columns && y < self.rows && self.kind(x, y) == Sky
    }

    fn above(&mut self, t: f64, end: i32) {
        let (columns, day) = (self.columns, self.day);
        let n = (end * columns) as usize;
        self.pixels[..n].copy_from_slice(&self.sky[..n]);
        for i in 0..self.stars.len() {
            let s = self.stars[i];
            self.mark(s.0, s.1, c(0xFFFBEA), s.2 * (0.72 + 0.28 * (t * (1.1 + s.3 * 0.4) + s.3 * 7.0).sin()));
        }
        let light = 1.0 - day.stars;
        let white = c(0xFFFFFF);
        let lit = day.low.mix(white, 0.62 * light + 0.05);
        let body = day.low.mix(day.mid, 0.45 + 0.25 * day.stars).mix(white, 0.34 * light);
        let under = day.mid.mix(day.low, 0.3 - 0.1 * day.stars).mix(white, 0.1 * light);
        let go = (t * 0.45) as i32;
        for y in 0..end {
            for x in 0..columns {
                match self.cloud[(y * self.cloud_wide + (x + go) % self.cloud_wide) as usize] {
                    0 => {}
                    3 => self.mark(x, y, lit, 0.85),
                    2 => self.mark(x, y, body, 0.72),
                    _ => self.mark(x, y, under, 0.72),
                }
            }
        }
        // A shooting star now and then.
        let fall = t % 47.0 - 9.0;
        if day.stars > 0.6 && fall > 0.0 && fall < 0.9 {
            let (u, k) = (fall / 0.9, (t / 47.0) as i32);
            let x0 = columns as f64 * (0.35 + 0.5 * hash(k, 1, 70));
            let y0 = end as f64 * (0.12 + 0.25 * hash(k, 2, 70));
            for s in 0..16 {
                let s = s as f64;
                self.mark((x0 - 70.0 * u + s * 1.5) as i32, (y0 + 34.0 * u - s * 0.75) as i32, white, (1.0 - s / 16.0) * (u * PI).sin());
            }
        }
        // The squid boats at the horizon, with their green lights.
        if day.lamps > 0.6 {
            for at in [0.18, 0.34, 0.43, 0.71, 0.86] {
                let (x, y) = (74 + (at * (self.coast - 78) as f64) as i32, self.up(HORIZON) - 1);
                let k = 0.8 + 0.2 * hash((t * 2.0) as i32, (at * 100.0) as i32, 0);
                for d in -5..=5i32 {
                    for e in -5..=0i32 {
                        if self.clear(x + d, y + e) {
                            self.mark(x + d, y + e, c(0x58E89A), (0.34 - 0.06 * ((d * d + e * e) as f64).sqrt()).max(0.0) * day.lamps);
                        }
                    }
                }
                if self.clear(x, y) {
                    self.mark(x, y, c(0xC8FFDC), k);
                }
                if self.clear(x + 1, y) {
                    self.mark(x + 1, y, c(0x8CF8BC), k * 0.8);
                }
            }
        }
    }

    /// The beam of the lighthouse.
    fn light_turns(&mut self, t: f64) {
        if self.day.lamps < 0.6 {
            return;
        }
        let turn = t / 9.0 * PI * 2.0;
        let (way, front) = (turn.cos(), turn.sin());
        let reach = (way.abs() * 150.0) as i32;
        for s in 4..reach {
            let half = 0.8 + s as f64 * 0.075;
            let k = 0.34 * (1.0 - s as f64 / reach as f64) * self.day.lamps * (0.6 + 0.4 * way.abs());
            let x = self.beam.0 + if way > 0.0 { s } else { -s };
            let mut d = -(half as i32) - 1;
            while d as f64 <= half + 1.0 {
                let y = self.beam.1 + d - s / 40;
                let a = k * (1.0 - d.abs() as f64 / (half + 1.2)) + mesh(x, y) * 0.05;
                if x >= 0 && x < self.columns && self.kind(x, y.clamp(0, self.rows - 1)) == Sky {
                    self.mark(x, y, c(0xFFEDB4), (a * 12.0).round_ties_even() / 12.0);
                }
                d += 1;
            }
        }
        if front > 0.82 {
            for d in -9..=9i32 {
                let k = (front - 0.82) / 0.18 * (1.0 - d.abs() as f64 / 10.0);
                self.mark(self.beam.0 + d, self.beam.1, c(0xFFF8DC), k);
                if d.abs() < 6 {
                    self.mark(self.beam.0, self.beam.1 + d, c(0xFFF8DC), k * 0.8);
                }
            }
        }
    }

    fn smoke(&mut self, t: f64) {
        let own = self.day.air.mix(Rgb(236.0, 238.0, 244.0), 0.5 - 0.22 * self.day.stars);
        for n in 0..self.chimneys.len() {
            let (cx, cy) = self.chimneys[n];
            let n = n as i32;
            if hash(n, 91, 0) > if self.snowy() { 0.95 } else { 0.55 } {
                continue;
            }
            for k in 0..7 {
                let u = (t / 7.0 + k as f64 / 7.0 + hash(n, 92, 0)) % 1.0;
                let x = cx as f64 + 13.0 * u * u + (u * 7.0 + n as f64).sin() * 1.4;
                let (y, r) = (cy as f64 - 24.0 * u, 0.8 + 2.6 * u);
                let (x, y, reach) = (round(x), round(y), r as i32 + 1);
                for dy in -reach..=reach {
                    for dx in -reach..=reach {
                        if ((dx * dx + dy * dy) as f64) < r * r {
                            self.mark(x + dx, y + dy, own, ((0.55 * (1.0 - u) + mesh(dx + 8, dy + 8) * 0.2) * 8.0).round_ties_even() / 8.0);
                        }
                    }
                }
            }
        }
    }

    /// People and a tuk-tuk on the quay.
    fn people(&mut self, t: f64) {
        let (foot, coast, day) = (self.up(92) - 6, self.coast, self.day);
        let wide = (self.columns - coast + 40) as f64;
        let busy = if self.is_on(-3) || day.lamps < 0.3 { 1.0 } else { 0.3 };
        let seen = |c: Rgb| {
            let k = 0.3 * day.lamps;
            Rgb(
                c.0 * (day.round.0 + day.key.0 * 0.6) / 100.0 + c.0 * k,
                c.1 * (day.round.1 + day.key.1 * 0.6) / 100.0 + c.1 * k * 0.85,
                c.2 * (day.round.2 + day.key.2 * 0.6) / 100.0 + c.2 * k * 0.6,
            )
            .mix(day.air, 0.12)
        };
        let coats = [c(0xD8574A), c(0x4F86B8), c(0xE0B04A), c(0x6FA36A), c(0xB87AA8)];
        let mut n = 0;
        while (n as f64) < 6.0 * wide / 190.0 {
            let i = n;
            n += 1;
            if hash(i, 80, 0) > busy {
                continue;
            }
            let speed = (1.6 + 1.2 * hash(i, 81, 0)) * if i % 2 == 0 { 1.0 } else { -1.0 };
            let at = ((hash(i, 82, 0) * wide + t * speed) % wide + wide) % wide;
            let (x, step) = (coast - 6 + at as i32, (t * 4.0 + i as f64) as i32 % 2);
            let (coat, skin, leg, hair) = (seen(coats[i as usize % 5]), seen(c(0xE0B08C)), seen(c(0x3A3E50)), seen(c(0x3A2A28)));
            let mut dabs = vec![(x, foot - 6, hair), (x + 1, foot - 6, hair), (x, foot - 5, skin), (x + 1, foot - 5, skin)];
            for h in 2..5 {
                dabs.extend([(x, foot - h, coat), (x + 1, foot - h, coat)]);
            }
            dabs.extend([(x - step, foot, leg), (x, foot - 1, leg), (x + 1, foot - 1, leg), (x + 1 + step, foot, leg)]);
            if self.snowy() {
                // the end of a scarf
                dabs.push((x + if i % 2 == 0 { -1 } else { 2 }, foot - 4, seen(coats[(i as usize + 2) % 5])));
            }
            if self.weather == Weather::Rain {
                for d in -3..=4i32 {
                    dabs.push((x + d, foot - 9 + (d * 2 - 1).abs() / 4, seen(coats[(i as usize + 1) % 5])));
                }
            }
            for (x, y, own) in dabs {
                if x > coast - 4 {
                    self.mark(x, y, own, 1.0);
                }
            }
        }
        let drive = (t + 12.0) % 41.0 / 15.0;
        if drive < 1.0 {
            let x = self.columns + 12 - (drive * (wide + 24.0)) as i32;
            let lit = day.lamps > 0.3;
            let art: [&[u8; 13]; 6] = [b"..rrrrrrrrr..", b".rggr.rr.rr..", b".rggr.rr.rr..", b"yrrrrrrrrrrr.", b"yrwwrrwwwrrr.", b"..kk.....kk.."];
            for (r, row) in art.into_iter().enumerate() {
                for (q, a) in row.iter().enumerate() {
                    let own = match a {
                        b'.' => continue,
                        b'r' => seen(c(0x2F6FB4)),
                        b'g' => seen(c(0x9CC4D8)),
                        b'y' if lit => c(0xFFF2B0),
                        b'w' | b'y' => seen(WHITE),
                        _ => c(0x17181C),
                    };
                    if x + q as i32 > coast - 4 {
                        self.mark(x + q as i32, foot - 5 + r as i32, own, 1.0);
                    }
                }
            }
            if lit {
                for d in 1..13 {
                    for e in -1..=2 {
                        if x - d > coast - 4 {
                            self.mark(x - d, foot - 1 + e, c(0xFFE9A0), 0.34 * (1.0 - d as f64 / 13.0));
                        }
                    }
                }
            }
        }
    }

    fn sea(&mut self, t: f64, end: i32) {
        let (a, key, day, columns) = (self.day.round, self.day.key, self.day, self.columns);
        let own = c(0x1E6478);
        let deep = Rgb(own.0 * (a.0 + key.0 * 0.5) / 100.0, own.1 * (a.1 + key.1 * 0.5) / 100.0, own.2 * (a.2 + key.2 * 0.5) / 100.0);
        let shine = day.low.mix(c(0xFFFFFF), 0.25);
        let disc = c(if day.stars > 0.3 { 0xFFF4D0 } else { 0xFFE3A6 });
        let level = self.up(HORIZON) as f64;
        let bright = if self.weather == Weather::Rain {
            0.0
        } else if day.stars > 0.3 {
            day.stars * (1.0 - (self.moon - 0.5).abs() * 2.0)
        } else if self.sun_at.1 > level - 200.0 && self.sun_at.1 < level + 8.0 {
            1.0
        } else {
            0.0
        };
        let last = self.up(8);
        let nearest = (last - end) as f64;
        for x in 0..columns {
            let mut shore = -1;
            let mut glow = Rgb(0.0, 0.0, 0.0);
            for y in end - 1..last {
                if self.kind(x, y) != Sea {
                    shore = -1;
                    continue;
                }
                if shore < 0 {
                    shore = y;
                    glow = self.lamps_over(x, y);
                }
                let (d, yf) = (y - shore, y as f64);
                let near = ((y - end) as f64 / nearest).clamp(0.0, 1.0);
                let sway = (yf * 0.9 + t * 1.5 + (x as f64 * 0.06 + t * 0.4).sin() * 2.0).sin() * (0.35 + 1.9 * near);
                let mut mx = (x + round(sway)).clamp(0, columns - 1);
                let my = (shore - 1 - (d as f64 * (1.02 + 0.5 * near)) as i32).clamp(0, self.rows - 1);
                // Beside a cape there may be water again, which is not painted yet.
                if self.kind(mx, my) == Sea {
                    mx = x;
                }
                let mut o = deep.mix(open(self.pixels[(my * columns + mx) as usize]), 0.74 - 0.42 * near);
                let len = 3 + (near * 9.0) as i32;
                let dash = hash(((x as f64 + t * (1.2 + 4.0 * near) * if y % 2 == 0 { 1.0 } else { -0.6 }) / len as f64).floor() as i32, y, 60);
                if dash > 0.93 {
                    o = o.mix(shine, 0.16 + 0.14 * near);
                } else if dash < 0.1 {
                    o = o.mix(deep, 0.55);
                }
                if glow.0 > 0.0 && hash((x + round(sway)) / 2, y, 61 + (t * 2.5 + yf * 0.37) as i32) < 0.62 {
                    let k = (-d as f64 / 34.0).exp() * if d % 3 == 2 { 0.35 } else { 0.8 };
                    o = Rgb(o.0 + glow.0 * k * 0.55, o.1 + glow.1 * k * 0.5, o.2 + glow.2 * k * 0.42);
                }
                if bright > 0.0 {
                    let u = (x as f64 - self.moon_at.0) / (5.0 + 26.0 * near + 3.0 * (yf * 0.7).sin());
                    let p = (-u * u).exp() * (0.62 - 0.25 * near) * bright;
                    if hash((x + (sway * 2.0) as i32) / (1 + (near * 3.0) as i32), y, 63 + (t * 3.0 + yf * 0.7) as i32) < p * 0.8 {
                        o = o.mix(disc, 0.3 + 0.36 * hash(x / 2, y, 64));
                    }
                }
                self.pixels[(y * columns + x) as usize] = pack(o.0, o.1, o.2);
            }
        }
        // Foam that comes and goes at the wall and the rocks.
        let foam = c(0xE6F0F4).mix(day.air, 0.3 + 0.4 * day.stars);
        for x in 0..columns {
            let y = self.shore[x as usize];
            if y > end + 4 && hash(x / 2, (t * 1.4 + hash(x / 9, 3, 0) * 3.0) as i32, 66) < 0.5 {
                self.mark(x, y, foam, 0.55);
            }
        }
    }

    /// The light above a place at the water: lamps and windows make long streaks on it.
    fn lamps_over(&self, x: i32, shore: i32) -> Rgb {
        let mut sum = Rgb(0.0, 0.0, 0.0);
        for y in (shore - 46).max(0)..shore {
            let i = (y * self.columns + x) as usize;
            let b = &self.layers[0].all[i];
            if matches!(b.kind, Lamp | Glass) && self.is_on(b.group) {
                let (o, k) = (open(self.pixels[i]), if b.kind == Lamp { 0.5 } else { 0.055 });
                sum = Rgb(sum.0 + o.0 * k, sum.1 + o.1 * k, sum.2 + o.2 * k);
            }
        }
        sum
    }

    fn float(&mut self, b: &Boat, t: f64) {
        let span = (self.columns + 90) as f64;
        let x0 = if b.speed == 0.0 { b.x } else { ((b.x + t * b.speed) % span + span) % span - 70.0 };
        let l = std::mem::replace(&mut self.layers[b.look], Layer::new(0, 0));
        let x = round(x0);
        let water = self.up(b.h) + round((t * 0.9 + b.phase).sin() * 0.9);
        let top = water - l.high + 4;
        // Mirrored first, dark and broken by the waves.
        for r in 0..l.high - 4 {
            let from = l.high - 5 - (r as f64 * 1.25) as i32;
            if from < 0 {
                break;
            }
            let sway = round((r as f64 * 0.8 + t * 1.6).sin() * (0.6 + r as f64 * 0.05));
            for q in 0..l.wide {
                let p = l.lit[(from * l.wide + q) as usize];
                if p != 0 && hash((x + q) / 3, r, (t * 2.0) as i32) < 0.8 - r as f64 * 0.012 && water + r < self.up(9) {
                    self.mark(x + q + sway, water + r, open(p), 0.5 - r as f64 * 0.009);
                }
            }
        }
        for y in 0..l.high {
            for q in 0..l.wide {
                let p = l.lit[(y * l.wide + q) as usize];
                if p != 0 {
                    self.mark(x + q, top + y, open(p), 1.0);
                }
            }
        }
        let foam = c(0xE6F0F4).mix(self.day.air, 0.3 + 0.4 * self.day.stars);
        for q in 3..l.wide - 5 {
            if hash(q / 2, (t * 2.0) as i32, 68) < 0.55 {
                self.mark(x + q, water + 1, foam, 0.5);
            }
        }
        self.layers[b.look] = l;
    }

    /// Somebody else who lives here passes by now and then.
    fn fin(&mut self, t: f64) {
        let u = (t + 21.0) % 61.0 / 17.0;
        if u > 1.0 {
            return;
        }
        let x = self.columns + 10 - (u * (self.columns + 30) as f64) as i32;
        let y = self.up(38) + round((t * 1.3).sin());
        let down = (6.0 * ((u - 0.5).abs() * 2.0 - 0.86).max(0.0) / 0.14) as i32;
        let (a, key, low) = (self.day.round, self.day.key, self.day.low);
        let own = Rgb(90.0 * (a.0 + key.0) / 100.0, 108.0 * (a.1 + key.1) / 100.0, 128.0 * (a.2 + key.2) / 100.0);
        for r in down..9 {
            let k = r as f64 / 9.0;
            for q in (5.0 - 5.0 * k.sqrt()) as i32..=6 + (4.0 * k * k) as i32 {
                self.mark(x + q, y - 8 + r, if q > 5 { own.mix(Rgb(0.0, 0.0, 0.0), 0.25) } else { own }, 1.0);
            }
        }
        for s in 0..22 {
            let f = s as f64;
            if hash(s, (t * 4.0) as i32, 69) < 0.7 - f * 0.02 {
                self.mark(x + 2 + s, y + 1 + s / 6, low, 0.6 - f * 0.02);
                self.mark(x + 2 + s, y + 1 - s / 9, low, 0.4 - f * 0.015);
            }
        }
    }

    fn gulls(&mut self, t: f64) {
        let own = c(0xF6F8FA).mix(self.day.air, 0.25);
        for n in 0..5 {
            let f = n as f64;
            let a = t * (0.22 + 0.05 * f) + f * 1.7;
            let x = (self.coast - 30) as f64 + a.cos() * (46 + n * 9) as f64;
            let y = self.up(250 + n * 14) as f64 + (a * 1.3).sin() * 16.0;
            let up = ((t * 3.0 + f) as i32 % 4 < 2) as i32;
            for (dx, dy) in [(-3, -up), (-2, -1), (-1, 0), (0, 0), (1, 0), (2, -1), (3, -up)] {
                let (x, y) = (x as i32 + dx, y as i32 + dy);
                if self.clear(x, y) {
                    self.mark(x, y, if dx.abs() == 3 { c(0x5C646E) } else { own }, 0.95);
                }
            }
        }
    }

    fn rain(&mut self, t: f64) {
        let own = self.day.air.mix(Rgb(226.0, 236.0, 248.0), 0.55);
        let (columns, rows) = (self.columns, self.rows);
        for n in 0..columns * rows / 520 {
            let speed = 260.0 + 90.0 * hash(n, 71, 0);
            let y = (hash(n, 72, 0) * (rows + 30) as f64 + t * speed) % (rows + 30) as f64 - 15.0;
            let x = (hash(n, 73, 0) * (columns + 60) as f64 + y * 0.16) % (columns + 60) as f64 - 30.0;
            for s in 0..6 + n % 4 {
                self.mark((x - s as f64 * 0.16) as i32, y as i32 - s, own, 0.34 - s as f64 * 0.03);
            }
        }
        // rings on the water
        for n in 0..columns / 5 {
            let when = (t * 5.0 + (n % 5) as f64) as i32;
            let x = (hash(n, when, 75) * columns as f64) as i32;
            let y = self.up(10) - (hash(n, when, 76) * 78.0) as i32;
            if y >= self.shore[x as usize] + 2 {
                self.mark(x - 1, y, own, 0.5);
                self.mark(x + 1, y, own, 0.5);
                self.mark(x, y - 1, own, 0.35);
            }
        }
        // and drops that jump on the boards
        for n in 0..columns / 9 {
            let when = (t * 8.0) as i32;
            let x = (hash(n, when, 77) * columns as f64) as i32;
            let y = self.up(8) + (hash(n, when, 78) * 8.0) as i32;
            self.mark(x, y - 1, own, 0.7);
            self.mark(x - 1, y - 2, own, 0.4);
            self.mark(x + 1, y - 2, own, 0.4);
        }
    }

    fn petals(&mut self, t: f64) {
        let (columns, rows) = (self.columns, self.rows);
        let dim = 1.0 - 0.45 * self.day.stars;
        for n in 0..columns / 4 {
            let f = n as f64;
            let speed = 9.0 + 8.0 * hash(n, 85, 0);
            let y = (hash(n, 86, 0) * (rows + 20) as f64 + t * speed) % (rows + 20) as f64 - 10.0;
            let x = (hash(n, 87, 0) * (columns + 40) as f64 + t * (5.0 + 4.0 * hash(n, 88, 0)) + 6.0 * (t * 0.9 + f).sin()) % (columns + 40) as f64 - 20.0;
            let flat = (t * 3.0 + f) as i32 % 3 == 0;
            let own = c(if hash(n, 89, 0) < 0.5 { 0xFFC4D8 } else { 0xF79CBC });
            let own = Rgb(own.0 * dim, own.1 * dim, own.2 * dim);
            let (x, y) = (x as i32, y as i32);
            self.mark(x, y, own, 0.95);
            if flat || n % 3 == 0 {
                self.mark(x + 1, y, own, 0.9);
            }
            if !flat && n % 3 == 0 {
                self.mark(x, y + 1, own, 0.8);
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The town is the same block by block as the one it was ported from. SALT_TOWN = a folder with pictures of that one: `<hour>-<weather>-<moon>-<time>.raw`, two sizes in front.
    #[test]
    fn is_the_same_town() {
        let Ok(dir) = std::env::var("SALT_TOWN") else { return };
        let mut n = 0;
        for f in std::fs::read_dir(dir).unwrap() {
            let f = f.unwrap().path();
            let name = f.file_stem().unwrap().to_str().unwrap().to_string();
            let p: Vec<&str> = name.split('_').collect();
            let b = std::fs::read(&f).unwrap();
            let all: Vec<u32> = b.chunks(4).map(|c| u32::from_le_bytes([c[0], c[1], c[2], c[3]])).collect();
            let mut t = Town::new(all[0] as i32, all[1] as i32);
            t.set(p[0].parse().unwrap(), Weather::named(p[1]).unwrap(), p[2].parse().unwrap());
            t.step(p[3].parse().unwrap());
            let other = t.pixels().iter().zip(&all[2..]).filter(|(a, b)| a != b).count();
            println!("{name}: {} blocks, {other} differ", t.pixels().len());
            assert_eq!(t.pixels().len(), all.len() - 2);
            assert!(other == 0, "{name}: {other} blocks differ, the first at {:?}", t.pixels().iter().zip(&all[2..]).position(|(a, b)| a != b).map(|i| (i as i32 % t.columns, i as i32 / t.columns)));
            n += 1;
        }
        assert!(n > 5);
    }
    #[test]
    fn knows_the_moon_and_the_season() {
        // full on 24 December 2026, new on 7 January 2027
        assert!((moon_at(1_798_071_600) - 0.5).abs() < 0.03, "{}", moon_at(1_798_071_600));
        assert!(moon_at(1_799_357_000) < 0.03 || moon_at(1_799_357_000) > 0.97);
        assert_eq!((Weather::season(2026, 12, 30, 9), Weather::season(2027, 4, 2, 9), Weather::season(2027, 2, 2, 9)), (Weather::Snow, Weather::Blossom, Weather::Clear));
    }
}
