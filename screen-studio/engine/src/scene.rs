//! Drawn scenes that live by themselves: pictures of square blocks, a few hundred across, moved ten times a second at most.

use crate::{
    live::Facts,
    raster::Pic,
    town::{Town, Weather, hash, moon_at},
};

/// What [crate::doc::Layer::shape] can say.
pub const NAMES: [&str; 2] = ["town", "winter"];

/// What decides how it looks now.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Moment {
    pub hour: f64,
    pub weather: Weather,
    pub moon: f64,
    /// seconds of this day
    pub time: f64,
}
impl Moment {
    /// `weather`: "" = as the season has it.
    pub fn new(f: &Facts, weather: &str) -> Moment {
        let n = &f.now;
        let time = n.h as f64 * 3600.0 + n.mi as f64 * 60.0 + n.s as f64 + n.ms as f64 / 1000.0;
        let w = Weather::named(weather).unwrap_or_else(|| Weather::season(n.y, n.mo as u32, n.d as u32, n.h as u32));
        Moment { hour: time / 3600.0, weather: w, moon: moon_at(n.millis() / 1000), time }
    }
    /// The light is another one than at `o`.
    fn differs(&self, o: &Moment) -> bool {
        let quick = (5.0..7.5).contains(&self.hour) || (17.0..19.6).contains(&self.hour);
        self.weather != o.weather || (self.hour - o.hour).abs() > if quick { 0.02 } else { 0.1 }
    }
}

/// How many blocks go across and down a box of this size, and how many of them there are to be drawn.
fn grid(name: &str, w: f32, h: f32) -> (i32, i32, i32) {
    let across = (w / 4.0).round().clamp(180.0, 400.0);
    let down = ((h * across / w).round() as i32).clamp(20, 1200);
    (across as i32, down, if name == "town" { down.max(332) } else { down })
}

enum Kind {
    Town(Box<Town>),
    Winter(Box<Winter>),
}

pub struct Scene {
    kind: Kind,
    was: Moment,
    pub size: (i32, i32),
    /// how many of the rows are in the box; more than those were drawn when the box is wide
    rows: i32,
}

impl Scene {
    /// Paints everything that stands still: this takes a moment.
    pub fn new(name: &str, w: f32, h: f32, m: Moment) -> Option<Scene> {
        let (across, rows, down) = grid(name, w, h);
        let kind = match name {
            "town" => {
                let mut t = Town::new(across, down - 32);
                t.set(m.hour, m.weather, m.moon);
                t.step(m.time);
                Kind::Town(Box::new(t))
            }
            "winter" => {
                let mut t = Winter::new(across, down);
                t.step(m.time);
                Kind::Winter(Box::new(t))
            }
            _ => return None,
        };
        Some(Scene { kind, was: m, size: (across, down), rows })
    }
    /// It was made for a box of this shape.
    pub fn fits(&self, name: &str, w: f32, h: f32) -> bool {
        let (a, r, d) = grid(name, w, h);
        (a, d) == self.size && r == self.rows && matches!((&self.kind, name), (Kind::Town(_), "town") | (Kind::Winter(_), "winter"))
    }
    /// Which part of the rows is to be seen, 0..1 from the top: the shore rather than the sky, or what lies around `mid`.
    pub fn part(&self, mid: Option<f32>) -> (f32, f32) {
        let over = (self.size.1 - self.rows) as f32 / self.size.1 as f32;
        let top = mid.map_or(over * 0.86, |m| (m - (1.0 - over) / 2.0).clamp(0.0, over));
        (top, top + 1.0 - over)
    }
    /// True = there is a new picture.
    pub fn step(&mut self, m: Moment) -> bool {
        match &mut self.kind {
            Kind::Town(t) => {
                if m.differs(&self.was) {
                    t.set(m.hour, m.weather, m.moon);
                    self.was = m;
                }
                t.step(m.time)
            }
            Kind::Winter(t) => t.step(m.time),
        }
    }
    pub fn pic(&self) -> Pic {
        let px = match &self.kind {
            Kind::Town(t) => t.pixels(),
            Kind::Winter(t) => &t.pixels,
        };
        // 0xAARRGGBB to red, green, blue, alpha
        Pic { w: self.size.0 as u32, h: self.size.1 as u32, px: px.iter().flat_map(|p| [(p >> 16) as u8, (p >> 8) as u8, *p as u8, 255]).collect() }
    }
}

// ------------------------------------------------------------------------------------------------ the snowy night

/// A hut in the snow under northern lights. The picture is ours; the lights, the stars, the window, the smoke and the snow move.
struct Winter {
    w: i32,
    h: i32,
    /// rows of plain snow at the bottom begin here
    ground: i32,
    still: Vec<u32>,
    /// how much of each block is northern light over the plain sky, in 1/255 of red, green and blue
    glow: Vec<[i16; 3]>,
    /// rows of the sky with northern lights
    lights: (i32, i32),
    stars: Vec<(i32, i32, u32)>,
    window: Vec<i32>,
    chimney: (i32, i32),
    tick: i64,
    pixels: Vec<u32>,
}

/// The rows of the picture where its ground, its sky and its hut are.
const GROUND: i32 = 524;
const HILLS: i32 = 466;

fn blend(a: u32, b: u32, k: f64) -> u32 {
    let k = (k.clamp(0.0, 1.0) * 256.0) as u32;
    let m = |s: u32| (((a >> s & 255) * (256 - k) + (b >> s & 255) * k) >> 8) << s;
    0xFF00_0000 | m(16) | m(8) | m(0)
}

impl Winter {
    fn new(w: i32, h: i32) -> Winter {
        let img = image::load_from_memory(include_bytes!("../scenes/winter.png")).expect("winter").to_rgb8();
        let (iw, ih) = (img.width() as i32, img.height() as i32);
        // It stands above a strip of plain snow, where the phone has its row of apps.
        let below = (h / 24).min(40);
        let foot = h - below;
        let side = (w - iw) / 2;
        // sideways it goes on as in a mirror
        let fold = |x: i32| {
            let x = (x - side).rem_euclid(2 * iw);
            if x < iw { x } else { 2 * iw - 1 - x }
        };
        let row = |y: i32| (y - foot + ih).clamp(0, ih - 1);
        let own = |x: i32, y: i32| {
            let p = img.get_pixel(fold(x) as u32, row(y) as u32).0;
            0xFF00_0000 | (p[0] as u32) << 16 | (p[1] as u32) << 8 | p[2] as u32
        };
        let mut still: Vec<u32> = (0..h).flat_map(|y| (0..w).map(move |x| (x, y))).map(|(x, y)| own(x, y)).collect();
        let at = |x: i32, y: i32| (y * w + x) as usize;
        let light = |p: u32| ((p >> 16 & 255) * 3 + (p >> 8 & 255) * 6 + (p & 255)) as i32 / 10;
        let top = foot - ih;
        let mut t = Winter {
            w,
            h,
            ground: top + GROUND,
            still: vec![],
            glow: vec![[0; 3]; (w * h) as usize],
            lights: (h, 0),
            stars: vec![],
            window: vec![],
            chimney: (side + 167, top + 487),
            tick: i64::MIN,
            pixels: vec![],
        };
        // stars are single bright blocks: they are taken out and put back twinkling
        for y in 1..(top + HILLS).clamp(1, h - 1) {
            for x in 1..w - 1 {
                let p = still[at(x, y)];
                let (a, b) = (still[at(x - 1, y)], still[at(x, y - 1)]);
                if light(p) > light(a) + 34 && light(p) > light(b) + 34 && light(p) > light(still[at(x + 1, y)]) + 34 && light(p) > light(still[at(x, y + 1)]) + 34 {
                    t.stars.push((x, y, p));
                    still[at(x, y)] = blend(a, b, 0.5);
                }
            }
        }
        // what is brighter than the plain sky of a row is northern light; not the moon
        for y in 0..(top + 300).clamp(0, h) {
            let mut all: Vec<u32> = (0..w).map(|x| still[at(x, y)]).collect();
            all.sort_by_key(|p| light(*p));
            let sky = all[all.len() / 24];
            for x in 0..w {
                let p = still[at(x, y)];
                if light(p) > 150 {
                    continue;
                }
                let d = |s: u32| ((p >> s & 255) as i16 - (sky >> s & 255) as i16).max(0);
                let g = [d(16), d(8), d(0)];
                if g[0] + g[1] + g[2] > 12 {
                    t.glow[at(x, y)] = g;
                    t.lights = (t.lights.0.min(y), t.lights.1.max(y + 1));
                }
            }
        }
        // the lit window
        for y in (top + 495).max(0)..(top + 515).clamp(0, h) {
            for x in 0..w {
                let p = still[at(x, y)];
                if (p >> 16 & 255) > 200 && (p & 255) < 140 {
                    t.window.push(at(x, y) as i32);
                }
            }
        }
        t.pixels = still.clone();
        t.still = still;
        t
    }

    fn mark(&mut self, x: i32, y: i32, own: u32, k: f64) {
        if x >= 0 && y >= 0 && x < self.w && y < self.h {
            let p = &mut self.pixels[(y * self.w + x) as usize];
            *p = blend(*p, own, k);
        }
    }

    fn step(&mut self, time: f64) -> bool {
        let tick = (time * 10.0).floor() as i64;
        if tick == self.tick {
            return false;
        }
        self.tick = tick;
        let t = tick as f64 / 10.0;
        self.pixels.copy_from_slice(&self.still);
        // the lights come and go in slow waves
        let wave: Vec<f64> = (0..self.w)
            .map(|x| {
                let x = x as f64;
                0.32 * (x * 0.043 + t * 0.31).sin() + 0.22 * (x * 0.11 - t * 0.47).sin() + 0.12 * (x * 0.29 + t * 0.83).sin() - 0.12
            })
            .collect();
        for y in self.lights.0..self.lights.1 {
            let slow = (y as f64 * 0.02 - t * 0.21).sin() * 0.16;
            for x in 0..self.w {
                let i = (y * self.w + x) as usize;
                let g = self.glow[i];
                if g == [0; 3] {
                    continue;
                }
                let k = ((wave[x as usize] + slow) * 256.0) as i32;
                let p = self.pixels[i];
                let m = |s: u32, g: i16| (((p >> s & 255) as i32 + (g as i32 * k >> 8)).clamp(0, 255) as u32) << s;
                self.pixels[i] = 0xFF00_0000 | m(16, g[0]) | m(8, g[1]) | m(0, g[2]);
            }
        }
        for i in 0..self.stars.len() {
            let (x, y, own) = self.stars[i];
            let n = hash(i as i32, 3, 0);
            self.mark(x, y, own, 0.66 + 0.34 * (t * (0.9 + n * 1.3) + n * 40.0).sin());
        }
        // the fire inside
        let fire = 0.1 + 0.1 * hash((t * 3.0) as i32, 5, 0);
        for i in 0..self.window.len() {
            let p = &mut self.pixels[self.window[i] as usize];
            *p = blend(*p, 0xFFFF_8A3C, fire);
        }
        let (cx, cy) = self.chimney;
        for k in 0..6 {
            let u = (t / 8.0 + k as f64 / 6.0) % 1.0;
            let x = cx as f64 + 16.0 * u * u + (u * 6.0).sin() * 1.6;
            let (y, r) = (cy as f64 - 26.0 * u, 0.7 + 2.2 * u);
            let reach = r as i32 + 1;
            for dy in -reach..=reach {
                for dx in -reach..=reach {
                    if ((dx * dx + dy * dy) as f64) < r * r {
                        self.mark(x.round() as i32 + dx, y.round() as i32 + dy, 0xFFC9D4EE, 0.5 * (1.0 - u));
                    }
                }
            }
        }
        // snow in three depths; it stays lying on the ground
        let (w, h) = (self.w as f64, self.h as f64);
        for n in 0..self.w * self.h / 620 {
            let deep = hash(n, 21, 0);
            let (speed, own, k) = if deep < 0.55 {
                (7.0, 0xFF9DB4E2, 0.7)
            } else if deep < 0.88 {
                (12.0, 0xFFD5E2FA, 0.85)
            } else {
                (19.0, 0xFFFFFFFF, 0.95)
            };
            let speed = speed * (0.85 + 0.3 * hash(n, 22, 0));
            let end = (self.ground as f64 + 2.0 + deep * (h - self.ground as f64)).min(h + 6.0);
            let y = (hash(n, 23, 0) * (end + 8.0) + t * speed) % (end + 8.0) - 6.0;
            let sway = (t * (0.5 + 0.6 * hash(n, 24, 0)) + n as f64).sin() * (1.5 + 2.5 * deep);
            let x = (hash(n, 25, 0) * (w + 30.0) + t * 1.6 + sway) % (w + 30.0) - 15.0;
            let (x, y) = (x as i32, y as i32);
            self.mark(x, y, own, k);
            if deep > 0.88 {
                self.mark(x + 1, y, own, k);
                self.mark(x, y + 1, own, k * 0.9);
                self.mark(x + 1, y + 1, own, k * 0.9);
            } else if deep > 0.7 {
                self.mark(x + 1, y, own, k * 0.45);
            }
        }
        true
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::live::Now;

    #[test]
    fn follows_the_day() {
        let f = |h: i32| Facts { now: Now { y: 2026, mo: 12, d: 30, wd: 3, h, mi: 0, s: 1, ms: 0 }, ..Default::default() };
        let light = |s: &Scene| s.pic().px.chunks(4).map(|c| c[0] as u64 + c[1] as u64 + c[2] as u64).sum::<u64>() / (s.size.0 * s.size.1) as u64;
        let noon = Moment::new(&f(12), "");
        assert_eq!(noon.weather, Weather::Snow);
        let mut s = Scene::new("town", 1080.0, 2340.0, noon).unwrap();
        assert_eq!((s.size, s.part(None)), ((270, 585), (0.0, 1.0)));
        let day = light(&s);
        assert!(!s.step(noon) && s.step(Moment::new(&f(23), "rain")));
        assert!(light(&s) * 2 < day, "{day} {}", light(&s));
        assert!(s.fits("town", 1080.0, 2340.0) && !s.fits("winter", 1080.0, 2340.0) && !s.fits("town", 1010.0, 550.0));
        // a wide box shows the shore
        let s = Scene::new("town", 1010.0, 550.0, noon).unwrap();
        assert!(s.size.1 == 332 && s.part(None).0 > 0.3 && s.part(None).1 > 0.9);
        assert!(Scene::new("moon", 100.0, 100.0, noon).is_none());
    }
    #[test]
    fn snows_at_night() {
        let m = Moment { hour: 1.0, weather: Weather::Clear, moon: 0.2, time: 3600.0 };
        let mut s = Scene::new("winter", 1080.0, 2340.0, m).unwrap();
        let (a, _) = (s.pic(), assert!(!s.step(m) && s.step(Moment { time: 3601.0, ..m })));
        let b = s.pic();
        let other = a.px.chunks(4).zip(b.px.chunks(4)).filter(|(a, b)| a != b).count();
        assert!(other > 2000 && other < a.px.len() / 8, "{other}");
        let Kind::Winter(w) = &s.kind else { panic!() };
        assert!(w.stars.len() > 60 && w.window.len() > 20 && w.lights.1 - w.lights.0 > 150, "{} {} {:?}", w.stars.len(), w.window.len(), w.lights);
        for (w, h) in [(500.0, 550.0), (1600.0, 2560.0), (250.0, 275.0), (1010.0, 260.0)] {
            assert!(Scene::new("winter", w, h, m).is_some() && Scene::new("town", w, h, m).is_some());
        }
    }
}
