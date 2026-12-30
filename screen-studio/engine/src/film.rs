//! A moving design as a file that every app can show: a clip (MP4) or a GIF.

use crate::{
    clip,
    doc::Doc,
    gpu::Gpu,
    live::{Facts, Now},
    page::Shots,
    raster::Pic,
};
use std::{
    fs::File,
    io::BufWriter,
    path::Path,
    sync::atomic::{AtomicBool, AtomicU32, Ordering::Relaxed},
};

/// How far the work is, for the one who waits; and the wish to stop.
#[derive(Default)]
pub struct Way {
    pub done: AtomicU32,
    pub of: AtomicU32,
    pub stop: AtomicBool,
}
pub const STOPPED: &str = "stopped";

/// After how many ms all of it begins again: the time line, or else the longest of what moves by itself.
pub fn round_ms(d: &Doc) -> i64 {
    let all = || d.layers.iter().filter(|l| l.on);
    let line = d.dur.max(100) as i64 * if d.looping == "swing" { 2 } else { 1 };
    if all().any(|l| l.keys.values().any(|k| k.len() > 1)) {
        return line;
    }
    if all().any(|l| l.kind == "scene") {
        return 10_000;
    }
    all().filter_map(|l| l.round_ms()).max().map_or(line, |v| v as i64)
}

/// Pictures of one size at even steps of time.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Plan {
    pub w: u32,
    pub h: u32,
    pub n: u32,
    /// from one picture to the next, in µs
    pub step: i64,
}
impl Plan {
    /// Small, because the file grows quickly; and no more than half a minute.
    pub fn gif(d: &Doc) -> Plan {
        let k = (480.0 / d.w).min(800.0 / d.h).min(1.0);
        let ms = round_ms(d).min(30_000);
        // the format counts in hundredths of a second
        let step = if ms <= 6000 { 50 } else { 80 };
        Plan { w: ((d.w * k) as u32).max(8), h: ((d.h * k) as u32).max(8), n: ((ms + step / 2) / step).max(2) as u32, step: step * 1000 }
    }
    /// As sharp as the screen. What is over in a moment is repeated, so that there is something to watch.
    pub fn clip(d: &Doc) -> Plan {
        let k = (1080.0 / d.w.min(d.h)).min(2400.0 / d.w.max(d.h)).min(2.0);
        let one = round_ms(d);
        let ms = if one < 4000 { one * (4000 + one - 1).div_euclid(one) } else { one.min(60_000) };
        let even = |v: f32| ((v * k / 2.0).round() as u32 * 2).max(64);
        Plan { w: even(d.w), h: even(d.h), n: ((ms * 30 + 500) / 1000).max(2) as u32, step: 1_000_000 / 30 }
    }
}

/// Takes one picture after the other and hands them on.
fn each(gpu: &Gpu, dir: &Path, d: &Doc, p: &Plan, f: &Facts, way: &Way, mut to: impl FnMut(u32, Pic) -> Result<(), String>) -> Result<(), String> {
    let mut s = Shots::new(dir);
    let begin = f.now.millis();
    way.of.store(p.n, Relaxed);
    for i in 0..p.n {
        if way.stop.load(Relaxed) {
            return Err(STOPPED.into());
        }
        let ms = i as i64 * p.step / 1000;
        let f = Facts { now: Now::from(begin + ms), ..f.clone() };
        to(i, s.take(gpu, d, p.w, p.h, ms, &f)?)?;
        way.done.store(i + 1, Relaxed);
    }
    Ok(())
}

/// Puts white behind what can be seen through.
fn solid(p: &mut Pic) {
    for q in p.px.as_chunks_mut::<4>().0 {
        let more = 255 - q[3];
        if more > 0 {
            *q = [q[0].saturating_add(more), q[1].saturating_add(more), q[2].saturating_add(more), 255];
        }
    }
}

/// Only the dots that change are written, so that a quiet background stays quiet and the file small.
pub fn gif(gpu: &Gpu, dir: &Path, d: &Doc, f: &Facts, to: &Path, way: &Way) -> Result<(), String> {
    let p = Plan::gif(d);
    let bad = |e: gif::EncodingError| e.to_string();
    let file = BufWriter::new(File::create(to).map_err(|e| e.to_string())?);
    let mut out = gif::Encoder::new(file, p.w as u16, p.h as u16, &[]).map_err(bad)?;
    out.set_repeat(gif::Repeat::Infinite).map_err(bad)?;
    // the format knows only dots that are there and dots that are not
    let glass = d.bg.iter().all(|c| c.3 < 255) || d.bg.is_empty();
    let mut last: Vec<u8> = vec![];
    each(gpu, dir, d, &p, f, way, |_, mut pic| {
        if glass {
            for q in pic.px.as_chunks_mut::<4>().0 {
                let a = q[3];
                *q = if a < 110 { [0; 4] } else { [q[0].saturating_add(255 - a), q[1].saturating_add(255 - a), q[2].saturating_add(255 - a), 255] };
            }
        } else {
            solid(&mut pic);
            if last.is_empty() {
                last = pic.px.clone();
            } else {
                for (q, o) in pic.px.as_chunks_mut::<4>().0.iter_mut().zip(last.as_chunks_mut::<4>().0) {
                    if (0..3).all(|i| q[i].abs_diff(o[i]) < 4) { *q = [0; 4] } else { *o = *q }
                }
            }
        }
        let mut one = gif::Frame::from_rgba_speed(p.w as u16, p.h as u16, &mut pic.px, 10);
        one.delay = (p.step / 10_000) as u16;
        one.dispose = if glass { gif::DisposalMethod::Background } else { gif::DisposalMethod::Keep };
        out.write_frame(&one).map_err(|e| e.to_string())
    })
}

pub fn clip(gpu: &Gpu, dir: &Path, d: &Doc, f: &Facts, to: &Path, way: &Way) -> Result<(), String> {
    let p = Plan::clip(d);
    let mut out = clip::Writer::new(to, p.w, p.h, p.step)?;
    each(gpu, dir, d, &p, f, way, |i, mut pic| {
        solid(&mut pic);
        out.put(&pic, i as i64 * p.step)
    })?;
    out.finish(p.n as i64 * p.step)
}

/// Brightness for every dot, and the two colours for every second one across and down, side by side (BT.709, 16 to 235).
/// `row` and `low` are how far apart the rows lie in `y` and `uv`.
pub fn nv12(p: &Pic, y: &mut [u8], row: usize, uv: &mut [u8], low: usize) {
    let (w, h) = (p.w as usize, p.h as usize);
    let line = |j: usize| &p.px[j * w * 4..][..w * 4];
    for j in 0..h {
        for (o, q) in y[j * row..][..w].iter_mut().zip(line(j).as_chunks::<4>().0) {
            *o = ((47 * q[0] as u32 + 157 * q[1] as u32 + 16 * q[2] as u32 + 128) / 256 + 16) as u8;
        }
    }
    for j in 0..h / 2 {
        let (a, b) = (line(j * 2).as_chunks::<8>().0, line(j * 2 + 1).as_chunks::<8>().0);
        for ((o, a), b) in uv[j * low..][..w / 2 * 2].as_chunks_mut::<2>().0.iter_mut().zip(a).zip(b) {
            let c = |i: usize| (a[i] as i32 + a[i + 4] as i32 + b[i] as i32 + b[i + 4] as i32 + 2) / 4;
            let (r, g, b) = (c(0), c(1), c(2));
            *o = [((-26 * r - 87 * g + 112 * b + 128) >> 8).wrapping_add(128) as u8, ((112 * r - 102 * g - 10 * b + 128) >> 8).wrapping_add(128) as u8];
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{clip::Look, doc::*, gpu::mixing};

    #[test]
    fn colours_survive_the_way_into_a_clip() {
        for c in [[255u8, 255, 255], [0, 0, 0], [0, 104, 176], [255, 119, 87], [16, 21, 28], [255, 0, 0], [0, 255, 0], [0, 0, 255], [128, 128, 128]] {
            let p = Pic { w: 4, h: 2, px: [c[0], c[1], c[2], 255].repeat(8) };
            let (mut y, mut uv) = (vec![0; 16], vec![0; 8]);
            nv12(&p, &mut y, 8, &mut uv, 8);
            assert!(y[4..8] == [0; 4] && uv[4..] == [0; 4], "only the picture itself is written");
            let m = mixing(Look { matrix: 1, full: false, curve: 0 }, 0);
            let v = [y[0] as f32 / 255.0, uv[0] as f32 / 255.0, uv[1] as f32 / 255.0, 1.0];
            for i in 0..3 {
                let back = (0..4).map(|j| m[i * 4 + j] * v[j]).sum::<f32>().clamp(0.0, 1.0) * 255.0;
                assert!((back - c[i] as f32).abs() < 4.0, "{c:?} {i} {back}");
            }
        }
    }

    #[test]
    fn a_film_lasts_as_long_as_one_round() {
        let mut d = Doc::new("a", "paper", 1080.0, 2340.0);
        d.dur = 5000;
        let mut l = Layer::new(1, "draw", "film", 0.0, 0.0, 10.0, 10.0);
        l.cels = (0..3).map(|n| Cel { t: n * 150, strokes: vec![] }).collect();
        d.layers.push(l);
        // the hand-drawn film alone: one round as a GIF, several of them as a clip
        assert_eq!(round_ms(&d), 450);
        assert_eq!(Plan::gif(&d), Plan { w: 369, h: 800, n: 9, step: 50_000 });
        assert_eq!(Plan::clip(&d), Plan { w: 1080, h: 2340, n: 122, step: 33_333 });
        let mut m = Layer::new(2, "shape", "box", 0.0, 0.0, 10.0, 10.0);
        m.key("x", 0, 0.0);
        m.key("x", 5000, 10.0);
        d.layers.push(m);
        assert_eq!(round_ms(&d), 5000);
        d.looping = "swing".into();
        assert_eq!((round_ms(&d), Plan::gif(&d).step), (10_000, 80_000));
    }
}
