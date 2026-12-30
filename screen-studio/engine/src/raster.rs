//! Turns one layer into a picture: shapes, letters and brush strokes, drawn by the CPU once and kept.

use crate::{
    doc::{Ink, Layer, Stroke},
    fonts::{self, Type},
    live::Facts,
};
use tiny_skia as sk;

/// A picture with see-through parts (colours already multiplied by their opacity).
#[derive(Clone, Default)]
pub struct Pic {
    pub w: u32,
    pub h: u32,
    pub px: Vec<u8>,
}

/// Colours of a picture file become multiplied by their opacity, as everything here wants them.
pub fn multiply(px: &mut [u8]) {
    for p in px.as_chunks_mut::<4>().0 {
        let a = p[3] as u32;
        if a < 255 {
            for c in &mut p[..3] {
                *c = ((*c as u32 * a + 127) / 255) as u8;
            }
        }
    }
}
/// The other way round, for files.
pub fn divide(px: &mut [u8]) {
    for q in px.as_chunks_mut::<4>().0 {
        let a = q[3] as u32;
        if a > 0 && a < 255 {
            for c in &mut q[..3] {
                *c = ((*c as u32 * 255 + a / 2) / a).min(255) as u8;
            }
        }
    }
}

impl Pic {
    pub fn new(w: u32, h: u32) -> Pic {
        Pic { w, h, px: vec![0; (w * h * 4) as usize] }
    }

    /// Reads PNG, JPEG, WebP, GIF or BMP, turned the way the camera was held.
    pub fn from_file(bytes: &[u8]) -> Result<Pic, String> {
        use image::ImageDecoder;
        let mut r = image::ImageReader::new(std::io::Cursor::new(bytes)).with_guessed_format().map_err(|e| e.to_string())?;
        let mut lim = image::Limits::default();
        lim.max_image_width = Some(16384);
        lim.max_image_height = Some(16384);
        lim.max_alloc = Some(420 << 20);
        r.limits(lim);
        let mut d = r.into_decoder().map_err(|e| e.to_string())?;
        let turned = d.orientation().ok();
        let mut i = image::DynamicImage::from_decoder(d).map_err(|e| e.to_string())?;
        if let Some(o) = turned {
            i.apply_orientation(o);
        }
        let i = i.into_rgba8();
        let mut p = Pic { w: i.width(), h: i.height(), px: i.into_raw() };
        multiply(&mut p.px);
        Ok(p)
    }

    /// Smaller copy, averaged so thin lines stay calm.
    pub fn shrink(self, max_w: u32, max_h: u32) -> Pic {
        let f = (max_w as f32 / self.w as f32).min(max_h as f32 / self.h as f32);
        self.by(f)
    }
    /// Smaller copy that still fills a box of this size.
    pub fn cover(self, w: u32, h: u32) -> Pic {
        let f = (w as f32 / self.w as f32).max(h as f32 / self.h as f32);
        self.by(f)
    }
    fn by(self, f: f32) -> Pic {
        let (w, h) = ((self.w as f32 * f).round() as u32, (self.h as f32 * f).round() as u32);
        if f >= 0.75 { self } else { self.sized(w.max(1), h.max(1)) }
    }
    pub fn sized(self, w: u32, h: u32) -> Pic {
        if (w, h) == (self.w, self.h) {
            return self;
        }
        let src = image::RgbaImage::from_raw(self.w, self.h, self.px).expect("size");
        let out = image::imageops::resize(&src, w, h, image::imageops::FilterType::Triangle);
        Pic { w, h, px: out.into_raw() }
    }
    /// The part with something in it and where that begins. None = nothing in it.
    pub fn cropped(self) -> Option<(Pic, u32, u32)> {
        let (w, h) = (self.w as usize, self.h as usize);
        let (mut x0, mut x1, mut y0, mut y1) = (w, 0, h, 0);
        for (y, row) in self.px.chunks_exact(w * 4).enumerate() {
            let Some(a) = row.chunks_exact(4).position(|p| p[3] > 0) else { continue };
            let b = row.chunks_exact(4).rposition(|p| p[3] > 0).unwrap_or(a);
            (x0, x1, y0, y1) = (x0.min(a), x1.max(b + 1), y0.min(y), y + 1);
        }
        if x0 >= x1 {
            return None;
        }
        // a clear line around it stays, so that its edge is as soft as before
        let (x0, y0, x1, y1) = (x0.saturating_sub(1), y0.saturating_sub(1), (x1 + 1).min(w), (y1 + 1).min(h));
        if (x1 - x0) * (y1 - y0) * 5 > w * h * 4 {
            return Some((self, 0, 0));
        }
        let mut out = Pic::new((x1 - x0) as u32, (y1 - y0) as u32);
        for (o, row) in out.px.chunks_exact_mut((x1 - x0) * 4).zip(self.px.chunks_exact(w * 4).skip(y0)) {
            o.copy_from_slice(&row[x0 * 4..x1 * 4]);
        }
        Some((out, x0 as u32, y0 as u32))
    }
    /// Copies a smaller picture into this one.
    pub fn put(&mut self, p: &Pic, x: u32, y: u32) {
        let (w, h) = (p.w.min(self.w.saturating_sub(x)) as usize * 4, p.h.min(self.h.saturating_sub(y)));
        for j in 0..h {
            let (a, b) = (((y + j) * self.w + x) as usize * 4, (j * p.w) as usize * 4);
            self.px[a..a + w].copy_from_slice(&p.px[b..b + w]);
        }
    }
    pub fn png(&self) -> Result<Vec<u8>, String> {
        let mut px = self.px.clone();
        divide(&mut px);
        let mut out = std::io::Cursor::new(vec![]);
        image::write_buffer_with_format(&mut out, &px, self.w, self.h, image::ExtendedColorType::Rgba8, image::ImageFormat::Png).map_err(|e| e.to_string())?;
        Ok(out.into_inner())
    }
    /// Its colour on the whole.
    pub fn mean(&self) -> Ink {
        let (mut s, mut n) = ([0u64; 4], 0u64);
        let step = (self.px.len() / 4 / 4096).max(1);
        for p in self.px.as_chunks::<4>().0.iter().step_by(step) {
            for i in 0..4 {
                s[i] += p[i] as u64;
            }
            n += 1;
        }
        let c = |i: usize| (s[i] / n.max(1)) as u8;
        Ink(c(0), c(1), c(2), c(3))
    }
    fn skia(self) -> Option<sk::Pixmap> {
        sk::Pixmap::from_vec(self.px, sk::IntSize::from_wh(self.w, self.h)?)
    }
}

/// Softens a picture of `n` bytes a pixel: three box blurs come close to a round one.
pub fn blur(px: &mut [u8], w: usize, h: usize, n: usize, r: f32) {
    if r < 0.3 || w == 0 || h == 0 {
        return;
    }
    let half = ((r * 1.0).round() as usize).clamp(1, 400);
    let mut tmp = vec![0u8; px.len()];
    for _ in 0..3 {
        line_blur(px, &mut tmp, w, h, n, half, n, w * n);
        line_blur(&tmp, px, h, w, n, half, w * n, n);
    }
}
/// Blurs along lines of `len` pixels that are `step` bytes apart; `lines` of them, `next` bytes apart.
#[allow(clippy::too_many_arguments)]
fn line_blur(from: &[u8], to: &mut [u8], len: usize, lines: usize, n: usize, half: usize, step: usize, next: usize) {
    let size = (half * 2 + 1) as u32;
    for l in 0..lines {
        for c in 0..n {
            let o = l * next + c;
            let at = |i: usize| from[o + i * step] as u32;
            let mut sum = 0u32;
            for i in 0..=half.min(len - 1) {
                sum += at(i);
            }
            for i in 0..len {
                to[o + i * step] = ((sum + size / 2) / size) as u8;
                if i + half + 1 < len {
                    sum += at(i + half + 1);
                }
                if i >= half {
                    sum -= at(i - half);
                }
            }
        }
    }
}

pub fn paint(c: Ink) -> sk::Paint<'static> {
    let mut p = sk::Paint::default();
    p.set_color_rgba8(c.0, c.1, c.2, c.3);
    p.anti_alias = true;
    p
}

/// Gives a picture one colour and keeps its form.
pub fn tint(px: &mut [u8], c: Ink) {
    for q in px.as_chunks_mut::<4>().0 {
        let a = q[3] as u32 * c.3 as u32 / 255;
        *q = [c.0, c.1, c.2, 255].map(|v| (v as u32 * a / 255) as u8);
    }
}

fn colour(c: Ink) -> sk::Color {
    sk::Color::from_rgba8(c.0, c.1, c.2, c.3)
}

/// The filling of a layer: one colour, or a fade between two across its box.
fn filling(l: &Layer) -> sk::Paint<'static> {
    let mut p = paint(l.fill);
    if l.fill2.3 == 0 && l.fill2 == Ink::CLEAR {
        return p;
    }
    let stops = vec![sk::GradientStop::new(0.0, colour(l.fill)), sk::GradientStop::new(1.0, colour(l.fill2))];
    let (cx, cy) = (l.w / 2.0, l.h / 2.0);
    let g = if l.round_fade {
        sk::RadialGradient::new(sk::Point::from_xy(cx, cy), 0.0, sk::Point::from_xy(cx, cy), cx.max(cy), stops, sk::SpreadMode::Pad, sk::Transform::identity())
    } else {
        let (s, c) = l.ga.to_radians().sin_cos(); // 0 = downwards
        let half = (l.w * s.abs() + l.h * c.abs()) / 2.0;
        sk::LinearGradient::new(
            sk::Point::from_xy(cx + s * half, cy - c * half),
            sk::Point::from_xy(cx - s * half, cy + c * half),
            stops,
            sk::SpreadMode::Pad,
            sk::Transform::identity(),
        )
    };
    if let Some(g) = g {
        p.shader = g;
    }
    p
}

// ------------------------------------------------------------------------------------------------ outlines

/// Reads an outline written as in SVG and stretches it by `k`.
pub fn path_data(d: &str, kx: f32, ky: f32) -> Option<sk::Path> {
    let mut b = sk::PathBuilder::new();
    let s = d.as_bytes();
    let mut i = 0;
    let mut cmd = b' ';
    let (mut x, mut y, mut sx, mut sy) = (0f32, 0f32, 0f32, 0f32);
    let mut last: Option<(u8, f32, f32)> = None; // the handle that S and T mirror
    let mut n = [0f32; 7];
    loop {
        while i < s.len() && (s[i].is_ascii_whitespace() || s[i] == b',') {
            i += 1;
        }
        if i >= s.len() {
            break;
        }
        if s[i].is_ascii_alphabetic() {
            cmd = s[i];
            i += 1;
        } else if cmd == b' ' || matches!(cmd, b'Z' | b'z') {
            return None;
        }
        let need = match cmd.to_ascii_uppercase() {
            b'M' | b'L' | b'T' => 2,
            b'H' | b'V' => 1,
            b'C' => 6,
            b'S' | b'Q' => 4,
            b'A' => 7,
            b'Z' => 0,
            _ => return None,
        };
        for (j, v) in n.iter_mut().enumerate().take(need) {
            while i < s.len() && (s[i].is_ascii_whitespace() || s[i] == b',') {
                i += 1;
            }
            let from = i;
            if cmd.eq_ignore_ascii_case(&b'A') && (j == 3 || j == 4) {
                i += 1; // the two flags may stand without a space
            } else {
                if i < s.len() && matches!(s[i], b'+' | b'-') {
                    i += 1;
                }
                let (mut dot, mut exp) = (false, false);
                while i < s.len() {
                    match s[i] {
                        b'0'..=b'9' => {}
                        b'.' if !dot && !exp => dot = true,
                        b'e' | b'E' if !exp => {
                            exp = true;
                            if i + 1 < s.len() && matches!(s[i + 1], b'+' | b'-') {
                                i += 1;
                            }
                        }
                        _ => break,
                    }
                    i += 1;
                }
            }
            *v = d.get(from..i.min(s.len()))?.parse().ok()?;
            if !v.is_finite() {
                return None;
            }
        }
        let rel = cmd.is_ascii_lowercase();
        let (ox, oy) = if rel { (x, y) } else { (0.0, 0.0) };
        let mut mirror = None;
        match cmd.to_ascii_uppercase() {
            b'M' => {
                (x, y) = (n[0] + ox, n[1] + oy);
                (sx, sy) = (x, y);
                b.move_to(x * kx, y * ky);
                cmd = if rel { b'l' } else { b'L' };
            }
            b'L' => {
                (x, y) = (n[0] + ox, n[1] + oy);
                b.line_to(x * kx, y * ky);
            }
            b'H' => {
                x = n[0] + ox;
                b.line_to(x * kx, y * ky);
            }
            b'V' => {
                y = n[0] + oy;
                b.line_to(x * kx, y * ky);
            }
            b'C' => {
                b.cubic_to((n[0] + ox) * kx, (n[1] + oy) * ky, (n[2] + ox) * kx, (n[3] + oy) * ky, (n[4] + ox) * kx, (n[5] + oy) * ky);
                mirror = Some((b'C', n[2] + ox, n[3] + oy));
                (x, y) = (n[4] + ox, n[5] + oy);
            }
            b'S' => {
                let (hx, hy) = last.filter(|l| l.0 == b'C').map_or((x, y), |l| (2.0 * x - l.1, 2.0 * y - l.2));
                b.cubic_to(hx * kx, hy * ky, (n[0] + ox) * kx, (n[1] + oy) * ky, (n[2] + ox) * kx, (n[3] + oy) * ky);
                mirror = Some((b'C', n[0] + ox, n[1] + oy));
                (x, y) = (n[2] + ox, n[3] + oy);
            }
            b'Q' => {
                b.quad_to((n[0] + ox) * kx, (n[1] + oy) * ky, (n[2] + ox) * kx, (n[3] + oy) * ky);
                mirror = Some((b'Q', n[0] + ox, n[1] + oy));
                (x, y) = (n[2] + ox, n[3] + oy);
            }
            b'T' => {
                let (hx, hy) = last.filter(|l| l.0 == b'Q').map_or((x, y), |l| (2.0 * x - l.1, 2.0 * y - l.2));
                b.quad_to(hx * kx, hy * ky, (n[0] + ox) * kx, (n[1] + oy) * ky);
                mirror = Some((b'Q', hx, hy));
                (x, y) = (n[0] + ox, n[1] + oy);
            }
            b'A' => {
                let (ex, ey) = (n[5] + ox, n[6] + oy);
                arc(&mut b, x, y, n[0].abs(), n[1].abs(), n[2], n[3] != 0.0, n[4] != 0.0, ex, ey, kx, ky);
                (x, y) = (ex, ey);
            }
            _ => {
                b.close();
                (x, y) = (sx, sy);
            }
        }
        last = mirror;
    }
    b.finish()
}

#[allow(clippy::too_many_arguments)]
fn arc(b: &mut sk::PathBuilder, x1: f32, y1: f32, mut rx: f32, mut ry: f32, turn: f32, large: bool, sweep: bool, x2: f32, y2: f32, kx: f32, ky: f32) {
    if rx == 0.0 || ry == 0.0 || (x1 == x2 && y1 == y2) {
        b.line_to(x2 * kx, y2 * ky);
        return;
    }
    let (sn, cs) = turn.to_radians().sin_cos();
    let (dx, dy) = ((x1 - x2) / 2.0, (y1 - y2) / 2.0);
    let (px, py) = (cs * dx + sn * dy, -sn * dx + cs * dy);
    let l = (px / rx).powi(2) + (py / ry).powi(2);
    if l > 1.0 {
        rx *= l.sqrt();
        ry *= l.sqrt();
    }
    let q = ((rx * ry).powi(2) - (rx * py).powi(2) - (ry * px).powi(2)) / ((rx * py).powi(2) + (ry * px).powi(2));
    let k = q.max(0.0).sqrt() * if large == sweep { -1.0 } else { 1.0 };
    let (cx, cy) = (k * rx * py / ry, -k * ry * px / rx);
    let (mx, my) = (cs * cx - sn * cy + (x1 + x2) / 2.0, sn * cx + cs * cy + (y1 + y2) / 2.0);
    let a0 = ((py - cy) / ry).atan2((px - cx) / rx);
    let mut da = ((-py - cy) / ry).atan2((-px - cx) / rx) - a0;
    let full = std::f32::consts::TAU;
    if sweep && da < 0.0 {
        da += full;
    } else if !sweep && da > 0.0 {
        da -= full;
    }
    let steps = (da.abs() / (full / 4.0)).ceil().max(1.0);
    let s = da / steps;
    let h = 4.0 / 3.0 * (s / 4.0).tan();
    let at = |a: f32| {
        let (u, v) = (a.cos() * rx, a.sin() * ry);
        ((cs * u - sn * v + mx) * kx, (sn * u + cs * v + my) * ky)
    };
    let slope = |a: f32| {
        let (u, v) = (-a.sin() * rx * h, a.cos() * ry * h);
        ((cs * u - sn * v) * kx, (sn * u + cs * v) * ky)
    };
    for i in 0..steps as i32 {
        let (p, r) = (a0 + s * i as f32, a0 + s * (i + 1) as f32);
        let ((ax, ay), (bx, by), (ux, uy), (vx, vy)) = (at(p), at(r), slope(p), slope(r));
        b.cubic_to(ax + ux, ay + uy, bx - vx, by - vy, bx, by);
    }
}

fn corners(n: usize, w: f32, h: f32, inner: Option<f32>) -> Option<sk::Path> {
    let mut b = sk::PathBuilder::new();
    let m = if inner.is_some() { n * 2 } else { n };
    for i in 0..m {
        let a = std::f32::consts::TAU * (i as f32 / m as f32 - 0.25);
        let r = if i % 2 == 1 { inner.map_or(0.5, |v| v / 2.0) } else { 0.5 };
        let (x, y) = (w * (0.5 + a.cos() * r), h * (0.5 + a.sin() * r));
        if i == 0 { b.move_to(x, y) } else { b.line_to(x, y) }
    }
    b.close();
    b.finish()
}

const HEART: &str = "M.5 .98C.2 .76 0 .56 0 .31C0 .13 .13 0 .28 0C.38 0 .46 .06 .5 .15C.54 .06 .62 0 .72 0C.87 0 1 .13 1 .31C1 .56 .8 .76 .5 .98Z";
const DROP: &str = "M.5 0C.62 .24 .93 .42 .93 .68C.93 .86 .74 1 .5 1C.26 1 .07 .86 .07 .68C.07 .42 .38 .24 .5 0Z";
const MOON: &str = "M.62 0C.3 .04 .08 .26 .08 .52C.08 .79 .32 1 .6 1C.75 1 .88 .94 .97 .84C.62 .86 .4 .69 .4 .43C.4 .25 .48 .1 .62 0Z";
const CLOUD: &str = "M.24 1C.1 1 0 .87 0 .7C0 .54 .1 .42 .22 .4C.25 .17 .38 0 .55 0C.7 0 .82 .14 .85 .34C.94 .37 1 .5 1 .67C1 .86 .91 1 .79 1Z";

/// Every shape that can be chosen, in the order of the page.
pub const SHAPES: [&str; 11] = ["rect", "oval", "line", "ring", "tri", "poly", "star", "heart", "drop", "moon", "cloud"];

pub fn shape_path(l: &Layer) -> Option<sk::Path> {
    let (w, h) = (l.w, l.h);
    match l.shape.as_str() {
        "oval" => {
            // begins at the top, so that a part of it can be drawn like the hand of a clock
            let (rx, ry) = (w / 2.0, h / 2.0);
            path_data(&format!("M{rx} 0A{rx} {ry} 0 0 1 {rx} {h}A{rx} {ry} 0 0 1 {rx} 0Z"), 1.0, 1.0)
        }
        "ring" => {
            let e = l.lw / 2.0;
            let (rx, ry) = ((w / 2.0 - e).max(0.1), (h / 2.0 - e).max(0.1));
            path_data(&format!("M{} {e}A{rx} {ry} 0 0 1 {} {}A{rx} {ry} 0 0 1 {} {e}", w / 2.0, w / 2.0, h - e, w / 2.0), 1.0, 1.0)
        }
        "star" => corners(if l.sides >= 3 { l.sides as usize } else { 5 }, w, h, Some(if l.inner > 0.0 { l.inner } else { 0.45 })),
        "tri" => path_data("M.5 0L1 1L0 1Z", w, h),
        "poly" => corners(if l.sides >= 3 { l.sides as usize } else { 6 }, w, h, None),
        "heart" => path_data(HEART, w, h),
        "drop" => path_data(DROP, w, h),
        "moon" => path_data(MOON, w, h),
        "cloud" => path_data(CLOUD, w, h),
        "path" => path_data(&l.d, w, h),
        "glyph" => path_data(crate::words::glyph(&l.d)?, w / 24.0, h / 24.0),
        "line" => {
            let r = h / 2.0;
            let mut b = sk::PathBuilder::new();
            b.move_to(r, r);
            b.line_to((w - r).max(r + 0.01), r);
            b.finish()
        }
        _ => {
            let r = l.round.min(w / 2.0).min(h / 2.0).max(0.0);
            let k = r * 0.447_715_25;
            let mut b = sk::PathBuilder::new();
            b.move_to(r, 0.0);
            b.line_to(w - r, 0.0);
            b.cubic_to(w - k, 0.0, w, k, w, r);
            b.line_to(w, h - r);
            b.cubic_to(w, h - k, w - k, h, w - r, h);
            b.line_to(r, h);
            b.cubic_to(k, h, 0.0, h - k, 0.0, h - r);
            b.line_to(0.0, r);
            b.cubic_to(0.0, k, k, 0.0, r, 0.0);
            b.close();
            b.finish()
        }
    }
}

/// An outline as rows of points.
pub fn flat(p: &sk::Path, fine: f32) -> Vec<Vec<sk::Point>> {
    let mut out: Vec<Vec<sk::Point>> = vec![];
    let mut last = sk::Point::zero();
    let mut start = last;
    for s in p.segments() {
        let mut curve = |f: &dyn Fn(f32) -> sk::Point, len: f32| {
            let n = ((len / fine).sqrt() * 1.6).ceil().clamp(2.0, 96.0) as i32;
            if let Some(r) = out.last_mut() {
                r.extend((1..=n).map(|i| f(i as f32 / n as f32)));
            }
        };
        match s {
            sk::PathSegment::MoveTo(a) => {
                out.push(vec![a]);
                last = a;
                start = a;
            }
            sk::PathSegment::LineTo(a) => {
                if let Some(r) = out.last_mut() {
                    r.push(a);
                }
                last = a;
            }
            sk::PathSegment::QuadTo(a, b) => {
                let o = last;
                let f = move |t: f32| {
                    let u = 1.0 - t;
                    sk::Point::from_xy(u * u * o.x + 2.0 * u * t * a.x + t * t * b.x, u * u * o.y + 2.0 * u * t * a.y + t * t * b.y)
                };
                curve(&f, o.distance(a) + a.distance(b));
                last = b;
            }
            sk::PathSegment::CubicTo(a, b, c) => {
                let o = last;
                let f = move |t: f32| {
                    let u = 1.0 - t;
                    let (p, q, r, s) = (u * u * u, 3.0 * u * u * t, 3.0 * u * t * t, t * t * t);
                    sk::Point::from_xy(p * o.x + q * a.x + r * b.x + s * c.x, p * o.y + q * a.y + r * b.y + s * c.y)
                };
                curve(&f, o.distance(a) + a.distance(b) + b.distance(c));
                last = c;
            }
            sk::PathSegment::Close => {
                if let Some(r) = out.last_mut() {
                    r.push(start);
                }
                last = start;
            }
        }
    }
    out
}

/// Only the part of an outline between `a` and `b` (0..1 of its length).
pub fn part(p: &sk::Path, a: f32, b: f32, fine: f32) -> Option<sk::Path> {
    let rows = flat(p, fine);
    let all: f32 = rows.iter().flat_map(|r| r.windows(2)).map(|q| q[0].distance(q[1])).sum();
    let (a, b) = (a.clamp(0.0, 1.0) * all, b.clamp(0.0, 1.0) * all);
    if b - a < 1e-3 {
        return None;
    }
    let mut out = sk::PathBuilder::new();
    let mut at = 0.0;
    for r in &rows {
        let mut on = false;
        for q in r.windows(2) {
            let len = q[0].distance(q[1]);
            let (f, t) = (a - at, b - at);
            if len > 0.0 && t > 0.0 && f < len {
                let m = |d: f32| {
                    let k = (d / len).clamp(0.0, 1.0);
                    (q[0].x + (q[1].x - q[0].x) * k, q[0].y + (q[1].y - q[0].y) * k)
                };
                if !on {
                    let s = m(f);
                    out.move_to(s.0, s.1);
                    on = true;
                }
                let e = m(t);
                out.line_to(e.0, e.1);
            }
            at += len;
        }
    }
    out.finish()
}

fn draw_shape(m: &mut sk::PixmapMut, l: &Layer, t: sk::Transform, scale: f32) -> Option<()> {
    let p = shape_path(l)?;
    let cap = sk::LineCap::Round;
    if l.shape == "line" || l.shape == "ring" {
        let width = if l.shape == "line" { l.h } else { l.lw };
        let mut s = sk::Stroke { width, line_cap: cap, line_join: sk::LineJoin::Round, ..Default::default() };
        if l.shape == "ring" && l.line.3 > 0 {
            m.stroke_path(&p, &paint(l.line), &s, t, None); // the whole ring behind the part that is filled
        }
        if l.dash.len() == 2 {
            s.dash = sk::StrokeDash::new(vec![l.dash[0].max(0.1) * width, (l.dash[1] + 1.0) * width], 0.0);
        }
        let p = if l.t0 > 0.0 || l.t1 < 1.0 { part(&p, l.t0, l.t1, 0.4 / scale) } else { Some(p) };
        if let Some(p) = p {
            m.stroke_path(&p, &filling(l), &s, t, None);
        }
        return Some(());
    }
    if l.fill.3 > 0 || l.fill2.3 > 0 {
        m.fill_path(&p, &filling(l), if l.wind { sk::FillRule::Winding } else { sk::FillRule::EvenOdd }, t, None);
    }
    if l.lw > 0.0 && l.line.3 > 0 {
        let mut s = sk::Stroke { width: l.lw, line_cap: cap, line_join: sk::LineJoin::Round, ..Default::default() };
        if l.dash.len() == 2 {
            s.dash = sk::StrokeDash::new(vec![l.dash[0].max(0.1) * l.lw, (l.dash[1] + 1.0) * l.lw], 0.0);
        }
        let p = if l.t0 > 0.0 || l.t1 < 1.0 { part(&p, l.t0, l.t1, 0.4 / scale) } else { Some(p) };
        if let Some(p) = p {
            m.stroke_path(&p, &paint(l.line), &s, t, None);
        }
    }
    Some(())
}

// ------------------------------------------------------------------------------------------------ the brush

/// Every brush, in the order of the page.
pub const BRUSHES: [&str; 8] = ["", "ink", "pencil", "marker", "air", "chalk", "neon", "pixel"];

/// A brush line through all points, rounded between them.
pub fn stroke_path(p: &[f32]) -> Option<sk::Path> {
    if p.len() < 2 {
        return None;
    }
    let mut b = sk::PathBuilder::new();
    b.move_to(p[0], p[1]);
    if p.len() < 6 {
        let e = &p[p.len() - 2..];
        b.line_to(e[0] + if p.len() == 2 { 0.01 } else { 0.0 }, e[1]);
        return b.finish();
    }
    for i in (2..p.len() - 3).step_by(2) {
        b.quad_to(p[i], p[i + 1], (p[i] + p[i + 2]) / 2.0, (p[i + 1] + p[i + 3]) / 2.0);
    }
    b.line_to(p[p.len() - 2], p[p.len() - 1]);
    b.finish()
}

/// How far beside its points a line can reach.
pub fn reach(s: &Stroke) -> f32 {
    match s.b.as_str() {
        "air" => s.w * 1.4,
        "neon" => s.w * 2.0,
        "pixel" => s.w,
        "area" => 1.0,
        _ => s.w * 0.75,
    }
}

/// From which number on the picture of a line can change, when it goes on after the first `done` numbers.
pub fn grows(s: &Stroke, done: usize) -> usize {
    let mut i = done.min(s.p.len()).saturating_sub(6) & !1;
    if s.b == "ink" {
        // it runs out towards its end
        let mut far = 0.0;
        while i >= 2 && far < s.w * 2.7 {
            far += (s.p[i] - s.p[i - 2]).hypot(s.p[i + 1] - s.p[i - 1]);
            i -= 2;
        }
    }
    i
}

/// What is there of a drawing while it draws itself: the lines one after the other, from the share `a` to the share `b` of the whole way.
fn partly(all: &[Stroke], a: f32, b: f32) -> Vec<Stroke> {
    let way = |s: &Stroke| match s.b.as_str() {
        "area" => bounds(&s.p)[2] - bounds(&s.p)[0],
        _ => s.w + s.p.windows(4).step_by(2).map(|q| (q[2] - q[0]).hypot(q[3] - q[1])).sum::<f32>(),
    };
    let ways: Vec<f32> = all.iter().map(way).collect();
    let sum = ways.iter().sum::<f32>().max(1e-3);
    let mut out = vec![];
    let mut run = 0.0;
    for (s, w) in all.iter().zip(ways) {
        let (from, to) = ((a * sum - run) / w.max(1e-3), (b * sum - run) / w.max(1e-3));
        run += w;
        if to <= 0.0 || from >= 1.0 {
            continue;
        }
        let mut s = s.clone();
        if s.b == "area" {
            s.c.3 = (s.c.3 as f32 * (to.min(1.0) - from.max(0.0)).clamp(0.0, 1.0)) as u8;
        } else if from > 0.0 || to < 1.0 {
            let (from, to) = (from.max(0.0) * w - s.w, to.min(1.0) * w - s.w);
            let mut p: Vec<f32> = vec![];
            let mut far = 0.0;
            for q in s.p.windows(4).step_by(2) {
                let d = (q[2] - q[0]).hypot(q[3] - q[1]);
                let (x, y) = ((from - far) / d.max(1e-6), (to - far) / d.max(1e-6));
                far += d;
                if y <= 0.0 || x >= 1.0 {
                    continue;
                }
                let at = |f: f32| [q[0] + (q[2] - q[0]) * f, q[1] + (q[3] - q[1]) * f];
                if p.is_empty() {
                    p.extend(at(x.clamp(0.0, 1.0)));
                }
                p.extend(at(y.min(1.0)));
            }
            if p.is_empty() {
                p.extend(s.p.iter().take(2));
            }
            s.p = p;
        }
        out.push(s);
    }
    out
}

fn bounds(p: &[f32]) -> [f32; 4] {
    p.chunks_exact(2).fold([f32::MAX, f32::MAX, f32::MIN, f32::MIN], |b, q| [b[0].min(q[0]), b[1].min(q[1]), b[2].max(q[0]), b[3].max(q[1])])
}

/// Paper grain, the same at the same place of the page however large it is drawn.
fn grain(x: f32, y: f32) -> f32 {
    let h = |x: i32, y: i32| {
        let mut h = (x.wrapping_mul(374761393)).wrapping_add(y.wrapping_mul(668265263)) as u32;
        h = (h ^ (h >> 13)).wrapping_mul(1274126177);
        ((h ^ (h >> 16)) & 0xffff) as f32 / 65535.0
    };
    let (i, j) = (x.floor(), y.floor());
    let (u, v) = (x - i, y - j);
    let (i, j) = (i as i32, j as i32);
    let m = |a: f32, b: f32, f: f32| a + (b - a) * f;
    m(m(h(i, j), h(i + 1, j), u), m(h(i, j + 1), h(i + 1, j + 1), u), v)
}

pub fn draw_stroke(to: &mut sk::PixmapMut, s: &Stroke, t: sk::Transform) {
    if s.p.len() < 2 {
        return;
    }
    let mut p = paint(s.c);
    if s.e {
        p.set_color_rgba8(0, 0, 0, 255);
        p.blend_mode = sk::BlendMode::DestinationOut;
    }
    if s.b == "area" {
        let mut b = sk::PathBuilder::new();
        for (i, q) in s.p.chunks_exact(2).enumerate() {
            if i == 0 || s.rings.contains(&(i as u32)) {
                if i > 0 {
                    b.close();
                }
                b.move_to(q[0], q[1]);
            } else {
                b.line_to(q[0], q[1]);
            }
        }
        b.close();
        if let Some(b) = b.finish() {
            to.fill_path(&b, &p, sk::FillRule::EvenOdd, t, None);
        }
        return;
    }
    let Some(path) = stroke_path(&s.p) else { return };
    let st = sk::Stroke { width: s.w, line_cap: sk::LineCap::Round, line_join: sk::LineJoin::Round, ..Default::default() };
    if s.b.is_empty() {
        to.stroke_path(&path, &p, &st, t, None);
        return;
    }
    if s.b == "pixel" {
        p.anti_alias = false;
        let g = s.w.max(0.5);
        let mut last = (i32::MIN, i32::MIN);
        let mut put = |x: i32, y: i32| {
            if (x, y) != last
                && let Some(r) = sk::Rect::from_xywh(x as f32 * g, y as f32 * g, g, g)
            {
                to.fill_rect(r, &p, t, None);
                last = (x, y);
            }
        };
        let cell = |x: f32, y: f32| ((x / g).floor() as i32, (y / g).floor() as i32);
        let a = cell(s.p[0], s.p[1]);
        put(a.0, a.1);
        for q in s.p.windows(4).step_by(2) {
            let (a, b) = (cell(q[0], q[1]), cell(q[2], q[3]));
            let n = (b.0 - a.0).abs().max((b.1 - a.1).abs()).min(8192);
            for i in 1..=n {
                let f = i as f32 / n as f32;
                put((a.0 as f32 + (b.0 - a.0) as f32 * f).round() as i32, (a.1 as f32 + (b.1 - a.1) as f32 * f).round() as i32);
            }
        }
        return;
    }
    // the others are drawn beside the page first: how much paint lies where, then the colour in one go
    let k = t.sx;
    let r = reach(s) * k + 2.0;
    let b = bounds(&s.p);
    let (x0, y0) = (((b[0] * k + t.tx - r).floor().max(-r) as i32), ((b[1] * k + t.ty - r).floor().max(-r) as i32));
    let (x1, y1) = (((b[2] * k + t.tx + r).ceil().min(to.width() as f32 + r) as i32), ((b[3] * k + t.ty + r).ceil().min(to.height() as f32 + r) as i32));
    if x1 <= x0 || y1 <= y0 {
        return;
    }
    let (w, h) = ((x1 - x0) as u32, (y1 - y0) as u32);
    let Some(mut m) = sk::Pixmap::new(w, h) else { return };
    let o = t.post_translate(-x0 as f32, -y0 as f32);
    let full = paint(Ink::WHITE);
    match s.b.as_str() {
        "ink" => {
            // thin where the hand was quick, and running out at both ends
            let n = s.p.len() / 2;
            let at = |i: usize| (s.p[i * 2], s.p[i * 2 + 1]);
            let far: Vec<f32> = (0..n).map(|i| if i == 0 { 0.0 } else { (at(i).0 - at(i - 1).0).hypot(at(i).1 - at(i - 1).1) }).collect();
            let all: f32 = far.iter().sum();
            let (mut run, mut wide) = (0.0, 0.6f32);
            for i in 0..n.max(2) - 1 {
                let j = (i + 1).min(n - 1);
                run += far[j];
                // compared with how fast it was so far, so that a line that goes on keeps what is drawn already
                let mean = (run / j.max(1) as f32).max(0.01);
                let ends = ((run / (s.w * 2.5)).min((all - run + far[j]) / (s.w * 2.5))).clamp(0.12, 1.0);
                let quick = (1.35 - 0.35 * (far[j] / mean)).clamp(0.45, 1.15);
                wide += (quick - wide) * 0.35;
                let line = [at(i).0, at(i).1, at(j).0 + 0.01, at(j).1];
                if let Some(q) = stroke_path(&line) {
                    m.stroke_path(
                        &q,
                        &full,
                        &sk::Stroke { width: (s.w * wide * if all < s.w { 1.0 } else { ends }).max(0.3), line_cap: sk::LineCap::Round, ..Default::default() },
                        o,
                        None,
                    );
                }
            }
        }
        "air" => {
            m.stroke_path(&path, &full, &sk::Stroke { width: s.w * 0.55, ..st.clone() }, o, None);
            blur(m.data_mut(), w as usize, h as usize, 4, s.w * k * 0.22);
        }
        "marker" => {
            m.stroke_path(&path, &full, &sk::Stroke { line_cap: sk::LineCap::Square, line_join: sk::LineJoin::Bevel, ..st.clone() }, o, None);
        }
        "neon" => {
            m.stroke_path(&path, &full, &sk::Stroke { width: s.w, ..st.clone() }, o, None);
            let mut glow = m.data().to_vec();
            blur(&mut glow, w as usize, h as usize, 4, s.w * k * 0.32);
            m.fill(sk::Color::TRANSPARENT);
            m.stroke_path(&path, &full, &sk::Stroke { width: s.w * 0.42, ..st.clone() }, o, None);
            let mut core = m.data().to_vec();
            blur(&mut core, w as usize, h as usize, 4, s.w * k * 0.03);
            // the glow has the colour, the tube is nearly white
            let c = s.c;
            for (q, (g, u)) in m.data_mut().as_chunks_mut::<4>().0.iter_mut().zip(glow.as_chunks::<4>().0.iter().zip(core.as_chunks::<4>().0)) {
                let (g, u) = (g[3] as f32 / 255.0, u[3] as f32 / 255.0);
                let a = (g * 0.85 + u * (1.0 - g * 0.85)) * c.3 as f32 / 255.0;
                let v = |v: u8| ((v as f32 + (255.0 - v as f32) * u * 0.82) * a).round() as u8;
                *q = [v(c.0), v(c.1), v(c.2), (a * 255.0).round() as u8];
            }
            let mode = if s.e { sk::BlendMode::DestinationOut } else { sk::BlendMode::SourceOver };
            to.draw_pixmap(x0, y0, m.as_ref(), &sk::PixmapPaint { blend_mode: mode, ..Default::default() }, sk::Transform::identity(), None);
            return;
        }
        _ => {
            m.stroke_path(&path, &full, &st, o, None);
            let (fine, hard) = if s.b == "chalk" { (0.42, 1.9) } else { (0.75, 1.35) };
            let (ox, oy) = (x0 as f32 - t.tx, y0 as f32 - t.ty);
            for (i, q) in m.data_mut().as_chunks_mut::<4>().0.iter_mut().enumerate() {
                if q[3] > 0 {
                    let (x, y) = (((i as u32 % w) as f32 + ox) / k, ((i as u32 / w) as f32 + oy) / k);
                    let g = grain(x * fine, y * fine) * 0.6 + grain(x * fine * 0.37 + 9.0, y * fine * 0.37) * 0.4;
                    let a = ((g - 0.5) * hard * 2.2 + 0.62).clamp(0.0, 1.0);
                    *q = [(q[3] as f32 * a) as u8; 4];
                }
            }
        }
    }
    let a = s.c.3 as u32 * if s.b == "marker" { 150 } else { 255 } / 255;
    let c = [s.c.0 as u32, s.c.1 as u32, s.c.2 as u32];
    for q in m.data_mut().as_chunks_mut::<4>().0 {
        let v = q[3] as u32 * if s.e { 255 } else { a } / 255;
        *q = [(c[0] * v / 255) as u8, (c[1] * v / 255) as u8, (c[2] * v / 255) as u8, v as u8];
    }
    let mode = if s.e { sk::BlendMode::DestinationOut } else { sk::BlendMode::SourceOver };
    to.draw_pixmap(x0, y0, m.as_ref(), &sk::PixmapPaint { blend_mode: mode, ..Default::default() }, sk::Transform::identity(), None);
}

// ------------------------------------------------------------------------------------------------ whole layers

/// How far shadow, softness and outline reach beyond the box, in page units.
pub fn edge(l: &Layer) -> f32 {
    let line = match l.kind.as_str() {
        "shape" if !matches!(l.shape.as_str(), "line" | "ring") && l.line.3 > 0 => l.lw / 2.0,
        "text" if l.line.3 > 0 => l.lw,
        _ => 0.0,
    };
    let s = l.shadow.map_or(0.0, |s| s.b * 1.7 + s.x.abs().max(s.y.abs()));
    line + l.blur * 1.7 + s
}

/// Softens the picture and puts its shadow behind it. `scale` = pixels for each page unit.
pub fn finish(p: &mut Pic, l: &Layer, scale: f32) {
    if l.blur > 0.0 {
        blur(&mut p.px, p.w as usize, p.h as usize, 4, l.blur * scale * 0.55);
    }
    let Some(s) = shade(p, l, scale) else { return };
    for (q, s) in p.px.chunks_exact_mut(4).zip(s.px.chunks_exact(4)) {
        let left = 255 - q[3] as u32;
        for (q, s) in q.iter_mut().zip(s) {
            *q = (*q as u32 + *s as u32 * left / 255).min(255) as u8;
        }
    }
}

/// Only the shadow of a picture.
fn shade(p: &Pic, l: &Layer, scale: f32) -> Option<Pic> {
    let s = l.shadow.filter(|s| s.c.3 > 0)?;
    let (w, h) = (p.w as usize, p.h as usize);
    let mut a: Vec<u8> = p.px.iter().skip(3).step_by(4).copied().collect();
    blur(&mut a, w, h, 1, s.b * scale * 0.55);
    let (dx, dy) = ((s.x * scale).round() as i64, (s.y * scale).round() as i64);
    let mut out = Pic::new(p.w, p.h);
    for y in 0..h {
        for x in 0..w {
            let (u, v) = (x as i64 - dx, y as i64 - dy);
            if u < 0 || v < 0 || u >= w as i64 || v >= h as i64 {
                continue;
            }
            let k = a[v as usize * w + u as usize] as u32 * s.c.3 as u32 / 255;
            for (q, c) in out.px[(y * w + x) * 4..][..4].iter_mut().zip([s.c.0, s.c.1, s.c.2, 255]) {
                *q = (c as u32 * k / 255) as u8;
            }
        }
    }
    Some(out)
}

/// How a text layer is to be written.
pub fn typed(l: &Layer) -> Type<'_> {
    Type { font: &l.font, weight: l.weight, size: l.size, space: l.space, lead: l.lead, align: &l.align }
}

/// The size a text layer wants, in page units.
pub fn text_size(l: &Layer, text: &str) -> (f32, f32) {
    let (_, w, h) = fonts::letters(text, &typed(l));
    (w.max(l.size * 0.3), h)
}

/// The words as they stand in the box: cut to its width, or in several lines.
fn fitted<'a>(l: &Layer, text: &'a str) -> std::borrow::Cow<'a, str> {
    let t = typed(l);
    match l.wrap.as_str() {
        "cut" => fonts::cut(text, &t, l.w).into(),
        "lines" => fonts::lines(text, &t, l.w, l.h).into(),
        _ => text.into(),
    }
}

/// Draws a layer `scale` times its natural size with a clear edge around it, wide enough for outline and shadow. Gives the picture and the edge in pixels.
pub fn layer(l: &Layer, text: &str, scale: f32, strokes: &[Stroke], facts: &Facts) -> Option<(Pic, u32)> {
    let x = match l.align.as_str() {
        "left" => 0.0,
        "right" => l.w,
        _ => l.w / 2.0,
    };
    let words = (l.kind == "text").then(|| fonts::letters(&fitted(l, text), &typed(l))).and_then(|(p, _, h)| Some((p?, (l.h - h) / 2.0)));
    // marks above tall Thai letters, tails and words that are too long reach beyond the box
    let over = words.as_ref().map_or(0.0, |(p, y)| {
        let b = p.bounds();
        (-x - b.left()).max(x + b.right() - l.w).max(-y - b.top()).max(y + b.bottom() - l.h).clamp(0.0, l.w.max(l.h) / 2.0)
    });
    let pad = 2 + ((edge(l) + over) * scale).ceil() as u32;
    let (w, h) = ((l.w * scale).ceil() as u32 + pad * 2, (l.h * scale).ceil() as u32 + pad * 2);
    if w == 0 || h == 0 || w > 8192 || h > 8192 {
        return None;
    }
    let mut m = sk::Pixmap::new(w, h)?;
    let t = sk::Transform::from_row(scale, 0.0, 0.0, scale, pad as f32, pad as f32);
    match l.kind.as_str() {
        "shape" => draw_shape(&mut m.as_mut(), l, t, scale)?,
        "text" => {
            if let Some((p, y)) = words {
                let t = t.pre_translate(x, y);
                if l.lw > 0.0 && l.line.3 > 0 {
                    m.stroke_path(&p, &paint(l.line), &sk::Stroke { width: l.lw * 2.0, line_join: sk::LineJoin::Round, ..Default::default() }, t, None);
                }
                // a fade goes across the box, not across every letter
                let mut f = filling(l);
                f.shader.transform(sk::Transform::from_translate(-x, -y));
                m.fill_path(&p, &f, sk::FillRule::Winding, t, None);
            }
        }
        "draw" => {
            let part = (l.t0 > 0.0 || l.t1 < 1.0).then(|| partly(strokes, l.t0, l.t1));
            for s in part.as_deref().unwrap_or(strokes) {
                draw_stroke(&mut m.as_mut(), s, t);
            }
        }
        "month" => crate::live::month(&mut m.as_mut(), l, t, facts),
        "dots" => crate::live::dots(&mut m.as_mut(), l, t, facts),
        "moon" => crate::live::moon(&mut m.as_mut(), l, t, facts),
        _ => return None,
    }
    let mut p = Pic { w, h, px: m.take() };
    finish(&mut p, l, scale);
    Some((p, pad))
}

/// Words that take turns at one place, side by side on one sheet: `across` in a row, each in a cell of the same size.
pub struct Cells {
    pub face: Pic,
    /// their shadows, on a sheet of the same shape that may be smaller
    pub shade: Option<Pic>,
    pub across: u32,
    /// the size of a cell and where a line begins and has its top in it, in page units
    pub cell: (f32, f32),
    pub at: (f32, f32),
    /// how far each word brings the line on
    pub wide: Vec<f32>,
}

/// Draws them as the text of `l`. `at`: where they stand in the layer's box, for a fade that goes across all of it.
pub fn cells(l: &Layer, words: &[String], scale: f32, at: (f32, f32)) -> Option<Cells> {
    let ty = Type { align: "left", ..typed(l) };
    let drawn: Vec<_> = words.iter().map(|w| if w.is_empty() { (None, 0.0, 0.0) } else { fonts::letters(w, &ty) }).collect();
    let gap = l.space * l.size / 100.0;
    let wide = words.iter().zip(&drawn).map(|(w, d)| if w.is_empty() { 0.0 } else { fonts::advance(w, &ty).max(d.1) + gap }).collect();
    let all = drawn
        .iter()
        .filter_map(|d| Some(d.0.as_ref()?.bounds()))
        .reduce(|a, b| sk::Rect::from_ltrb(a.left().min(b.left()), a.top().min(b.top()), a.right().max(b.right()), a.bottom().max(b.bottom())).unwrap_or(a));
    // only spaces: nothing to draw
    let Some(all) = all else { return Some(Cells { face: Pic::new(1, 1), shade: None, across: 1, cell: (0.0, 0.0), at: (0.0, 0.0), wide }) };
    let edge = edge(l) + 1.5 / scale;
    let (cw, ch) = (((all.width() + edge * 2.0) * scale).ceil().max(1.0), ((all.height() + edge * 2.0) * scale).ceil().max(1.0));
    // as square as it gets
    let n = words.len() as f32;
    let across = (n * ch / cw).sqrt().ceil().clamp(1.0, n);
    let down = (n / across).ceil();
    if cw * across > 8192.0 || ch * down > 8192.0 {
        return None;
    }
    let (x0, y0) = (edge - all.left(), edge - all.top());
    let mut m = sk::Pixmap::new((cw * across) as u32, (ch * down) as u32)?;
    for (i, (p, ..)) in drawn.iter().enumerate() {
        let Some(p) = p else { continue };
        let (x, y) = (i as f32 % across * cw, (i as f32 / across).floor() * ch);
        let t = sk::Transform::from_row(scale, 0.0, 0.0, scale, x + x0 * scale, y + y0 * scale);
        if l.lw > 0.0 && l.line.3 > 0 {
            m.stroke_path(p, &paint(l.line), &sk::Stroke { width: l.lw * 2.0, line_join: sk::LineJoin::Round, ..Default::default() }, t, None);
        }
        let mut f = filling(l);
        f.shader.transform(sk::Transform::from_translate(-at.0, -at.1));
        m.fill_path(p, &f, sk::FillRule::Winding, t, None);
    }
    let mut face = Pic { w: m.width(), h: m.height(), px: m.take() };
    if l.blur > 0.0 {
        blur(&mut face.px, face.w as usize, face.h as usize, 4, l.blur * scale * 0.55);
    }
    let shade = shade(&face, l, scale).map(|s| if l.shadow.is_some_and(|q| q.b * scale > 8.0) { s.sized(face.w.div_ceil(2), face.h.div_ceil(2)) } else { s });
    Some(Cells { face, shade, across: across as u32, cell: (cw / scale, ch / scale), at: (x0, y0), wide })
}

/// A picture that already exists, with the room and the effects its layer wants.
pub fn framed(p: Pic, l: &Layer, scale: f32) -> Option<(Pic, u32)> {
    let pad = (edge(l) * scale).ceil() as u32 + 2;
    let mut m = sk::Pixmap::new(p.w + pad * 2, p.h + pad * 2)?;
    let src = p.skia()?;
    m.draw_pixmap(pad as i32, pad as i32, src.as_ref(), &Default::default(), sk::Transform::identity(), None);
    let mut p = Pic { w: m.width(), h: m.height(), px: m.take() };
    finish(&mut p, l, scale);
    Some((p, pad))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reads_outlines() {
        let p = path_data("M0 0h1v1H0z m.25.25q.5 0 .5.5t-.5-.5", 10.0, 20.0).unwrap();
        let b = p.compute_tight_bounds().unwrap();
        assert_eq!((b.width(), b.height()), (10.0, 20.0));
        assert!(path_data("M0 0 L 1", 1.0, 1.0).is_none() && path_data("hello", 1.0, 1.0).is_none() && path_data("M0 0A1 1 0 012 2", 1.0, 1.0).is_some());
        for s in SHAPES {
            let mut l = Layer::new(1, "shape", s, 0.0, 0.0, 200.0, 100.0);
            l.shape = s.into();
            l.fill = Ink::rgb(0x0068b0);
            l.lw = 12.0;
            let b = shape_path(&l).unwrap_or_else(|| panic!("{s}")).bounds();
            assert!(b.left() > -0.6 && b.top() > -0.6 && b.right() < 200.6 && b.bottom() < 100.6, "{s} {b:?}");
        }
    }

    #[test]
    fn a_drawing_draws_itself() {
        let line = |x: f32| Stroke { c: Ink::rgb(0), w: 1.0, p: vec![x, 0.0, x, 4.5, x, 9.0], ..Default::default() };
        let all = [line(0.0), line(20.0)];
        assert_eq!(partly(&all, 0.0, 1.0), all);
        assert_eq!(partly(&all, 0.0, 0.5), all[..1]);
        let p = partly(&all, 0.0, 0.75);
        assert!(p.len() == 2 && p[0] == all[0] && p[1].p == [20.0, 0.0, 20.0, 4.0], "{p:?}");
        assert!(partly(&all, 0.0, 0.0).is_empty());
        // with a brush that looks at the whole line, what is drawn stays when it goes on
        let long: Vec<f32> = (0..60).flat_map(|i| [i as f32 * 3.0, (i as f32 * 0.3).sin() * 20.0 + 30.0]).collect();
        let pic = |n: usize| {
            let s = Stroke { c: Ink::rgb(0), w: 8.0, b: "ink".into(), p: long[..n * 2].into(), ..Default::default() };
            let mut m = sk::Pixmap::new(190, 60).unwrap();
            draw_stroke(&mut m.as_mut(), &s, sk::Transform::identity());
            (m, grows(&s, 40 * 2))
        };
        let ((a, _), (b, from)) = (pic(40), pic(60));
        let same = long[from] - 8.0;
        assert!(same > 60.0, "{same}");
        for y in 0..60 {
            for x in 0..same as u32 {
                assert_eq!(a.pixel(x, y), b.pixel(x, y), "{x} {y}");
            }
        }
    }

    #[test]
    fn a_part_of_an_outline() {
        let p = path_data("M0 0H10V10", 1.0, 1.0).unwrap();
        let q = part(&p, 0.25, 0.75, 0.1).unwrap().bounds();
        assert!((q.left() - 5.0).abs() < 1e-3 && (q.bottom() - 5.0).abs() < 1e-3 && q.right() == 10.0);
        assert!(part(&p, 0.5, 0.5, 0.1).is_none());
    }

    #[test]
    fn blurring_keeps_what_is_even() {
        let mut a = vec![200u8; 40 * 30];
        blur(&mut a, 40, 30, 1, 3.0);
        assert!(a[15 * 40 + 20] == 200 && a[0] < 200);
    }
}
