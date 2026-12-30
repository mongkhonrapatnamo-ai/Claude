//! Drawings of other apps with all their layers: Photoshop files (Procreate, ibisPaint, Clip Studio, Krita and others write them too) and OpenRaster.
//! The layers are handed over one after the other, so that a large drawing never has to be in memory as a whole.

use crate::{
    doc::Ink,
    raster::{Pic, multiply},
    zip,
};
use std::{
    fs::File,
    io::{BufReader, Read, Seek, SeekFrom},
    path::Path,
};

/// What a layer shows.
pub enum Face {
    /// a picture (premultiplied) with its left upper corner in the drawing
    Pic(Pic, i32, i32),
    /// the whole drawing in one colour, and how large it is
    Plain(Ink, (u32, u32)),
}

pub struct Sheet {
    pub name: String,
    pub face: Face,
    pub o: f32,
    pub on: bool,
    /// one of [crate::gpu::MIXES] or ""
    pub blend: &'static str,
    /// only to be seen where the layer below is
    pub mask: bool,
    /// the folder it lies in: its number and name; 0 = none
    pub band: u32,
    pub folder: String,
}

type Each<'a> = &'a mut dyn FnMut(Sheet) -> Result<(), String>;

const BAD: &str = "bad_file";
/// Dots of one picture, layers of one drawing.
const DOTS: i64 = 100 << 20;
const MOST: usize = 500;

fn bad<E>(_: E) -> String {
    BAD.into()
}

/// How large the drawing is and how many dots all its layers have together, before they are read.
pub fn size(path: &Path) -> Result<(u32, u32, f32), String> {
    let mut f = File::open(path).map_err(bad)?;
    let mut h = [0u8; 4];
    f.read_exact(&mut h).map_err(bad)?;
    if &h == b"8BPS" {
        f.seek(SeekFrom::Start(0)).map_err(bad)?;
        let q = begin(f)?;
        let dots = |r: &Rec| (r.at[2] - r.at[0]).max(0) as f32 * (r.at[3] - r.at[1]).max(0) as f32;
        return Ok((q.w, q.h, q.all.iter().filter(|r| r.seen()).map(dots).sum()));
    }
    let x = stack(&mut f)?;
    let d = roxmltree::Document::parse(&x).map_err(bad)?;
    let n = |k: &str| d.root_element().attribute(k).and_then(|v| v.parse::<f32>().ok()).unwrap_or(0.0) as u32;
    let (w, h) = fine(n("w"), n("h"))?;
    Ok((w, h, w as f32 * h as f32 * d.descendants().filter(|n| n.has_tag_name("layer")).count().max(1) as f32))
}
fn fine(w: u32, h: u32) -> Result<(u32, u32), String> {
    if w == 0 || h == 0 {
        Err(BAD.into())
    } else if w > 30_000 || h > 30_000 {
        Err("too_big".into())
    } else {
        Ok((w, h))
    }
}

/// Reads every layer, from the back to the front. An error of `each` stops it.
pub fn read(path: &Path, each: Each) -> Result<(), String> {
    let mut f = File::open(path).map_err(bad)?;
    let mut h = [0u8; 4];
    f.read_exact(&mut h).map_err(bad)?;
    f.seek(SeekFrom::Start(0)).map_err(bad)?;
    if &h == b"8BPS" { psd(f, each) } else { ora(f, each) }
}

// ------------------------------------------------------------------------------------------------ Photoshop

struct Psd {
    f: BufReader<File>,
    len: u64,
    /// the larger kind of the format has longer numbers in some places
    long: bool,
    depth: u16,
    mode: u16,
}
impl Psd {
    fn at(&mut self) -> Result<u64, String> {
        self.f.stream_position().map_err(bad)
    }
    fn go(&mut self, to: u64) -> Result<(), String> {
        if to > self.len {
            return Err(BAD.into());
        }
        let now = self.at()?;
        self.f.seek_relative(to as i64 - now as i64).map_err(bad)
    }
    fn skip(&mut self, n: u64) -> Result<(), String> {
        let to = self.at()? + n;
        self.go(to)
    }
    fn bytes(&mut self, n: u64) -> Result<Vec<u8>, String> {
        if n > self.len {
            return Err(BAD.into());
        }
        let mut v = vec![0; n as usize];
        self.f.read_exact(&mut v).map_err(bad)?;
        Ok(v)
    }
    fn some<const N: usize>(&mut self) -> Result<[u8; N], String> {
        let mut v = [0; N];
        self.f.read_exact(&mut v).map_err(bad)?;
        Ok(v)
    }
    fn n1(&mut self) -> Result<u8, String> {
        Ok(self.some::<1>()?[0])
    }
    fn n2(&mut self) -> Result<u16, String> {
        Ok(u16::from_be_bytes(self.some()?))
    }
    fn n4(&mut self) -> Result<u32, String> {
        Ok(u32::from_be_bytes(self.some()?))
    }
    fn i4(&mut self) -> Result<i32, String> {
        Ok(i32::from_be_bytes(self.some()?))
    }
    /// a length that is longer in the larger kind
    fn far(&mut self) -> Result<u64, String> {
        if self.long { Ok(u64::from_be_bytes(self.some()?)) } else { Ok(self.n4()? as u64) }
    }
}

#[derive(Default, Clone)]
struct Rec {
    name: String,
    /// left, top, right, bottom
    at: [i32; 4],
    channels: Vec<(i16, u64)>,
    blend: [u8; 4],
    o: f32,
    clipped: bool,
    hidden: bool,
    /// rectangle of the mask, its value beside it, and whether it is in use
    veil: Option<([i32; 4], u8, bool)>,
    /// 1, 2 = a folder, 3 = its lower end
    folder: u32,
    plain: Option<Ink>,
    data: u64,
}

fn blend(k: &[u8]) -> &'static str {
    match k {
        b"mul " => "multiply",
        b"scrn" => "screen",
        b"lddg" => "add",
        b"over" => "overlay",
        b"dark" | b"dkCl" => "darken",
        b"lite" | b"lgCl" => "lighten",
        b"div " => "dodge",
        b"idiv" | b"lbrn" => "burn",
        b"hLit" | b"vLit" | b"lLit" | b"pLit" | b"hMix" => "hard",
        b"sLit" => "soft",
        b"diff" => "difference",
        b"smud" => "exclusion",
        b"hue " => "hue",
        b"sat " => "saturation",
        b"colr" => "color",
        b"lum " => "luminosity",
        _ => "",
    }
}

impl Rec {
    /// It shows something of its own.
    fn seen(&self) -> bool {
        self.folder == 0 && (self.plain.is_some() || (self.at[2] > self.at[0] && self.at[3] > self.at[1]))
    }
}

/// A file whose list of layers was read.
struct Begun {
    p: Psd,
    w: u32,
    h: u32,
    channels: usize,
    palette: Vec<u8>,
    all: Vec<Rec>,
    /// where the finished picture begins
    end: u64,
}
fn begin(f: File) -> Result<Begun, String> {
    let len = f.metadata().map_err(bad)?.len();
    let mut p = Psd { f: BufReader::with_capacity(1 << 16, f), len, long: false, depth: 8, mode: 3 };
    p.skip(4)?;
    p.long = p.n2()? == 2;
    p.skip(6)?;
    let channels = p.n2()? as usize;
    let (h, w) = (p.n4()?, p.n4()?);
    let (w, h) = fine(w, h)?;
    (p.depth, p.mode) = (p.n2()?, p.n2()?);
    let n = p.n4()? as u64;
    let palette = p.bytes(n)?;
    let n = p.n4()? as u64;
    p.skip(n)?;
    let n = p.far()?;
    let end = p.at()? + n;
    let mut all = vec![];
    if n > 8 {
        let n = p.far()?;
        let inner = p.at()? + n;
        if n > 0 {
            all = records(&mut p)?;
        }
        p.go(inner.min(end))?;
        if all.is_empty() && p.depth > 8 {
            // drawings with more than 8 bits keep their layers behind everything else
            let n = p.n4()? as u64;
            p.skip(n)?;
            while p.at()? + 12 < end {
                let (sig, key) = (p.some::<4>()?, p.some::<4>()?);
                if &sig != b"8BIM" && &sig != b"8B64" {
                    break;
                }
                let n = if long_block(&key) { p.far()? } else { p.n4()? as u64 };
                let next = p.at()? + n.div_ceil(4) * 4;
                if &key == b"Lr16" || &key == b"Lr32" {
                    all = records(&mut p)?;
                    break;
                }
                p.go(next)?;
            }
        }
    }
    Ok(Begun { p, w, h, channels, palette, all, end })
}

fn psd(f: File, each: Each) -> Result<(), String> {
    let Begun { mut p, w, h, channels, palette, all, end } = begin(f)?;
    if !all.iter().any(Rec::seen) || !matches!(p.mode, 1 | 3 | 4) {
        // no layers, or in a kind of colour that only the finished picture tells in full
        p.go(end)?;
        let pic = merged(&mut p, w, h, channels, &palette)?;
        return each(Sheet { name: String::new(), face: Face::Pic(pic, 0, 0), o: 1.0, on: true, blend: "", mask: false, band: 0, folder: String::new() });
    }
    // a folder is written above its layers: from the front to the back it is known in time
    let mut open: Vec<(u32, String, f32, bool)> = vec![];
    let mut out: Vec<(Rec, u32, String)> = vec![];
    let mut next = 0;
    for r in all.into_iter().rev() {
        match r.folder {
            1 | 2 => {
                next += 1;
                let (o, on) = open.last().map_or((1.0, true), |g| (g.2, g.3));
                open.push((next, r.name.clone(), o * r.o, on && !r.hidden));
            }
            3 => {
                open.pop();
            }
            _ => {
                let mut r = r;
                let (mut band, mut folder) = (0, String::new());
                if let Some((n, name, o, on)) = open.last() {
                    (band, folder) = (*n, name.clone());
                    r.o *= o;
                    r.hidden |= !on;
                }
                out.push((r, band, folder));
            }
        }
    }
    for (r, band, folder) in out.into_iter().rev() {
        let face = if let Some(c) = r.plain {
            Face::Plain(c, (w, h))
        } else {
            let Some(pic) = pixels(&mut p, &r)? else { continue };
            Face::Pic(pic, r.at[0], r.at[1])
        };
        each(Sheet { name: r.name, face, o: r.o, on: !r.hidden, blend: blend(&r.blend), mask: r.clipped, band, folder })?;
    }
    Ok(())
}

fn long_block(k: &[u8; 4]) -> bool {
    matches!(k, b"LMsk" | b"Lr16" | b"Lr32" | b"Layr" | b"Mt16" | b"Mt32" | b"Mtrn" | b"Alph" | b"FMsk" | b"lnk2" | b"FEid" | b"FXid" | b"PxSD")
}

fn records(p: &mut Psd) -> Result<Vec<Rec>, String> {
    let n = (p.n2()? as i16).unsigned_abs() as usize;
    if n > MOST * 3 {
        return Err("too_big".into());
    }
    let mut all = Vec::with_capacity(n);
    for _ in 0..n {
        let mut r = Rec::default();
        let (t, l, b, e) = (p.i4()?, p.i4()?, p.i4()?, p.i4()?);
        r.at = [l, t, e, b];
        for _ in 0..p.n2()?.min(64) {
            let id = p.n2()? as i16;
            r.channels.push((id, p.far()?));
        }
        if &p.some::<4>()? != b"8BIM" {
            return Err(BAD.into());
        }
        r.blend = p.some()?;
        r.o = p.n1()? as f32 / 255.0;
        r.clipped = p.n1()? != 0;
        r.hidden = p.n1()? & 2 != 0;
        p.skip(1)?;
        let n = p.n4()? as u64;
        let end = p.at()? + n;
        let n = p.n4()? as u64;
        let next = p.at()? + n;
        if n >= 18 {
            let (t, l, b, e) = (p.i4()?, p.i4()?, p.i4()?, p.i4()?);
            let (beside, flags) = (p.n1()?, p.n1()?);
            r.veil = Some(([l, t, e, b], beside, flags & 2 == 0));
        }
        p.go(next)?;
        let n = p.n4()? as u64;
        p.skip(n)?;
        let n = p.n1()? as u64;
        r.name = String::from_utf8_lossy(&p.bytes(n)?).into_owned();
        p.skip((4 - (n + 1) % 4) % 4)?;
        while p.at()? + 12 <= end {
            let (sig, key) = (p.some::<4>()?, p.some::<4>()?);
            if &sig != b"8BIM" && &sig != b"8B64" {
                break;
            }
            let n = if long_block(&key) { p.far()? } else { p.n4()? as u64 };
            let next = p.at()? + n + n % 2;
            match &key {
                b"luni" if n >= 4 && n < 4096 => {
                    let b = p.bytes(n)?;
                    let u: Vec<u16> = b[4..].as_chunks::<2>().0.iter().map(|c| u16::from_be_bytes(*c)).take_while(|c| *c != 0).collect();
                    r.name = String::from_utf16_lossy(&u);
                }
                b"lsct" if n >= 4 => r.folder = p.n4()?,
                b"iOpa" if n >= 1 => r.o *= p.n1()? as f32 / 255.0,
                b"SoCo" if n < 1 << 16 => r.plain = colour(&p.bytes(n)?),
                _ => {}
            }
            p.go(next.min(end))?;
        }
        p.go(end)?;
        all.push(r);
    }
    for r in &mut all {
        r.data = p.at()?;
        for c in &r.channels {
            p.skip(c.1)?;
        }
    }
    Ok(all)
}

/// The colour of a layer that is one plain colour.
fn colour(b: &[u8]) -> Option<Ink> {
    let part = |k: &[u8]| {
        let i = b.windows(8).position(|w| w[..4] == *k && &w[4..] == b"doub")? + 8;
        Some(f64::from_be_bytes(b.get(i..i + 8)?.try_into().ok()?).round().clamp(0.0, 255.0) as u8)
    };
    Some(Ink(part(b"Rd  ")?, part(b"Grn ")?, part(b"Bl  ")?, 255))
}

/// One channel as bytes, one for each dot.
fn plane(p: &mut Psd, kind: u16, w: usize, h: usize, left: u64) -> Result<Vec<u8>, String> {
    let deep = (p.depth as usize / 8).max(1);
    let row = if p.depth == 1 { w.div_ceil(8) } else { w * deep };
    let mut raw = vec![0u8; row * h];
    match kind {
        0 => p.f.read_exact(&mut raw).map_err(bad)?,
        1 => {
            let each = if p.long { 4 } else { 2 };
            let t = p.bytes((h * each) as u64)?;
            for (y, n) in t.chunks_exact(each).enumerate() {
                let n = n.iter().fold(0u64, |a, b| a << 8 | *b as u64);
                let b = p.bytes(n)?;
                unroll(&b, &mut raw[y * row..][..row]);
            }
        }
        2 | 3 => {
            let b = p.bytes(left)?;
            let mut z = flate2::read::ZlibDecoder::new(&b[..]);
            let mut n = 0;
            while n < raw.len() {
                match z.read(&mut raw[n..]) {
                    Ok(0) | Err(_) => break,
                    Ok(k) => n += k,
                }
            }
            if n == 0 {
                return Err(BAD.into());
            }
            if kind == 3 {
                raw.chunks_exact_mut(row).for_each(|r| sum(r, w, deep));
            }
        }
        _ => return Err(BAD.into()),
    }
    Ok(match p.depth {
        1 => (0..h).flat_map(|y| (0..w).map(move |x| (x, y))).map(|(x, y)| if raw[y * row + x / 8] >> (7 - x % 8) & 1 == 1 { 0 } else { 255 }).collect(),
        16 => raw.iter().step_by(2).copied().collect(),
        32 => raw.as_chunks::<4>().0.iter().map(|b| (f32::from_be_bytes(*b).clamp(0.0, 1.0).powf(1.0 / 2.2) * 255.0).round() as u8).collect(),
        _ => raw,
    })
}
/// Runs of equal bytes.
fn unroll(b: &[u8], to: &mut [u8]) {
    let (mut i, mut o) = (0, 0);
    while i < b.len() && o < to.len() {
        let n = b[i] as i8;
        i += 1;
        if n >= 0 {
            let k = (n as usize + 1).min(b.len() - i).min(to.len() - o);
            to[o..o + k].copy_from_slice(&b[i..i + k]);
            (i, o) = (i + n as usize + 1, o + k);
        } else if n != -128 {
            let k = (1 - n as isize) as usize;
            let k = k.min(to.len() - o);
            let Some(v) = b.get(i) else { return };
            to[o..o + k].fill(*v);
            (i, o) = (i + 1, o + k);
        }
    }
}
/// Every value was written as the difference to the one before it.
fn sum(r: &mut [u8], w: usize, deep: usize) {
    match deep {
        2 => {
            let mut a = 0u16;
            for c in r.as_chunks_mut::<2>().0 {
                a = a.wrapping_add(u16::from_be_bytes(*c));
                *c = a.to_be_bytes();
            }
        }
        4 => {
            let mut a = 0u8;
            for c in r.iter_mut() {
                a = a.wrapping_add(*c);
                *c = a;
            }
            let q = r.to_vec();
            for x in 0..w {
                for k in 0..4 {
                    r[x * 4 + k] = q[k * w + x];
                }
            }
        }
        _ => {
            let mut a = 0u8;
            for c in r {
                a = a.wrapping_add(*c);
                *c = a;
            }
        }
    }
}

/// Puts the channels of a colour together.
fn blended(mode: u16, c: [Option<&[u8]>; 4], a: Option<&[u8]>, n: usize) -> Vec<u8> {
    let mut px = vec![255u8; n * 4];
    let v = |k: usize, i: usize, other: u8| c[k].map_or(other, |c| c[i]);
    for (i, q) in px.as_chunks_mut::<4>().0.iter_mut().enumerate() {
        let k = |x: u8, k: u8| (x as u32 * k as u32 / 255) as u8;
        let (r, g, b) = match mode {
            1 | 8 => (v(0, i, 0), v(0, i, 0), v(0, i, 0)),
            4 => {
                let d = v(3, i, 255);
                (k(v(0, i, 255), d), k(v(1, i, 255), d), k(v(2, i, 255), d))
            }
            _ => (v(0, i, 0), v(1, i, 0), v(2, i, 0)),
        };
        *q = [r, g, b, a.map_or(255, |a| a[i])];
    }
    multiply(&mut px);
    px
}

fn pixels(p: &mut Psd, r: &Rec) -> Result<Option<Pic>, String> {
    let (w, h) = (r.at[2] as i64 - r.at[0] as i64, r.at[3] as i64 - r.at[1] as i64);
    if w <= 0 || h <= 0 {
        return Ok(None);
    }
    if w * h > DOTS {
        return Err("too_big".into());
    }
    let (w, h) = (w as usize, h as usize);
    let mut c: [Option<Vec<u8>>; 4] = [const { None }; 4];
    let (mut a, mut veil) = (None, None);
    let mut at = r.data;
    for (id, len) in &r.channels {
        p.go(at)?;
        at += len;
        let (w, h) = match (id, &r.veil) {
            (-2, Some((v, _, true))) => ((v[2] as i64 - v[0] as i64).max(0) as usize, (v[3] as i64 - v[1] as i64).max(0) as usize),
            (-1 | 0..=3, _) => (w, h),
            _ => continue,
        };
        if *len < 2 || w == 0 || h == 0 || (w * h) as i64 > DOTS {
            continue;
        }
        let kind = p.n2()?;
        let v = plane(p, kind, w, h, len - 2)?;
        match id {
            -1 => a = Some(v),
            -2 => veil = Some(v),
            i => c[*i as usize] = Some(v),
        }
    }
    if let Some((m, beside, true)) = r.veil {
        let a = a.get_or_insert_with(|| vec![255; w * h]);
        let mw = (m[2] - m[0]).max(0);
        for y in 0..h {
            for x in 0..w {
                let (u, v) = (x as i32 + r.at[0] - m[0], y as i32 + r.at[1] - m[1]);
                let k = match &veil {
                    Some(q) if u >= 0 && v >= 0 && u < mw && v < m[3] - m[1] => q[(v * mw + u) as usize],
                    _ => beside,
                };
                let q = &mut a[y * w + x];
                *q = (*q as u32 * k as u32 / 255) as u8;
            }
        }
    }
    let px = blended(p.mode, [0, 1, 2, 3].map(|i: usize| c[i].as_deref()), a.as_deref(), w * h);
    Ok(Some(Pic { w: w as u32, h: h as u32, px }))
}

/// The finished picture at the end of the file.
fn merged(p: &mut Psd, w: u32, h: u32, channels: usize, palette: &[u8]) -> Result<Pic, String> {
    if w as i64 * h as i64 > DOTS {
        return Err("too_big".into());
    }
    let (w, h) = (w as usize, h as usize);
    let kind = p.n2()?;
    let colours = match p.mode {
        0 | 1 | 2 | 8 => 1,
        3 => 3,
        4 => 4,
        _ => return Err(BAD.into()),
    };
    let n = channels.min(colours + 1);
    let mut all: Vec<Vec<u8>> = vec![];
    if kind == 1 {
        // here the lengths of all rows stand before the first one
        let each = if p.long { 4 } else { 2 };
        let t = p.bytes((h * channels * each) as u64)?;
        let deep = (p.depth as usize / 8).max(1);
        for c in 0..n {
            let mut v = vec![0; w * h];
            let mut row = vec![0; if p.depth == 1 { w.div_ceil(8) } else { w * deep }];
            for y in 0..h {
                let k = t[(c * h + y) * each..][..each].iter().fold(0u64, |a, b| a << 8 | *b as u64);
                let b = p.bytes(k)?;
                unroll(&b, &mut row);
                for x in 0..w {
                    v[y * w + x] = if p.depth == 1 { if row[x / 8] >> (7 - x % 8) & 1 == 1 { 0 } else { 255 } } else { row[x * deep] };
                }
            }
            all.push(v);
        }
    } else {
        for _ in 0..n {
            all.push(plane(p, kind, w, h, 0)?);
        }
    }
    let c = |i: usize| (i < colours).then(|| all.get(i).map(|v| &v[..])).flatten();
    if p.mode == 2 && palette.len() >= 768 {
        let mut px = vec![255; w * h * 4];
        for (q, i) in px.as_chunks_mut::<4>().0.iter_mut().zip(&all[0]) {
            *q = [palette[*i as usize], palette[256 + *i as usize], palette[512 + *i as usize], 255];
        }
        return Ok(Pic { w: w as u32, h: h as u32, px });
    }
    let mode = if p.mode == 0 { 1 } else { p.mode };
    let px = blended(mode, [c(0), c(1), c(2), c(3)], if p.mode == 3 { all.get(3).map(|v| &v[..]) } else { None }, w * h);
    Ok(Pic { w: w as u32, h: h as u32, px })
}

// ------------------------------------------------------------------------------------------------ OpenRaster

fn part(f: &mut File, all: &[zip::Entry], name: &str) -> Result<Vec<u8>, String> {
    let e = all.iter().find(|e| e.name == name).ok_or(BAD)?;
    let (mut v, mut left) = (Vec::with_capacity(e.size.min(64 << 20) as usize), 200 << 20);
    zip::unpack(f, e, &mut v, &mut left).map_err(bad)?;
    Ok(v)
}
fn stack(f: &mut File) -> Result<String, String> {
    let all = zip::list(f).map_err(bad)?;
    if !all.iter().any(|e| e.name == "stack.xml") {
        // other drawing apps keep at least the finished picture
        let p = finished(f, &all)?;
        return Ok(format!("<image w=\"{}\" h=\"{}\"/>", p.w, p.h));
    }
    String::from_utf8(part(f, &all, "stack.xml")?).map_err(bad)
}
fn finished(f: &mut File, all: &[zip::Entry]) -> Result<Pic, String> {
    Pic::from_file(&part(f, all, "mergedimage.png")?).map_err(bad)
}

fn ora(mut f: File, each: Each) -> Result<(), String> {
    let all = zip::list(&mut f).map_err(bad)?;
    if !all.iter().any(|e| e.name == "stack.xml") {
        let face = Face::Pic(finished(&mut f, &all)?, 0, 0);
        return each(Sheet { name: String::new(), face, o: 1.0, on: true, blend: "", mask: false, band: 0, folder: String::new() });
    }
    let x = stack(&mut f)?;
    let d = roxmltree::Document::parse(&x).map_err(bad)?;
    struct Up {
        band: u32,
        folder: String,
        o: f32,
        on: bool,
        x: i32,
        y: i32,
    }
    fn walk<'a>(n: roxmltree::Node<'a, 'a>, up: &Up, next: &mut u32, out: &mut Vec<(roxmltree::Node<'a, 'a>, Up)>) {
        for c in n.children().filter(|c| c.is_element()).rev() {
            let num = |k: &str, other: f32| c.attribute(k).and_then(|v| v.parse::<f32>().ok()).unwrap_or(other);
            let mut u = Up {
                band: up.band,
                folder: up.folder.clone(),
                o: up.o * num("opacity", 1.0).clamp(0.0, 1.0),
                on: up.on && c.attribute("visibility") != Some("hidden"),
                x: up.x + num("x", 0.0) as i32,
                y: up.y + num("y", 0.0) as i32,
            };
            match c.tag_name().name() {
                "stack" => {
                    *next += 1;
                    (u.band, u.folder) = (*next, c.attribute("name").unwrap_or("").into());
                    walk(c, &u, next, out);
                }
                "layer" if out.len() < MOST => out.push((c, u)),
                _ => {}
            }
        }
    }
    let mut out = vec![];
    // the outermost stack is the drawing itself, not a folder
    let first = d.root_element().children().find(|c| c.has_tag_name("stack")).ok_or(BAD)?;
    walk(first, &Up { band: 0, folder: String::new(), o: 1.0, on: true, x: 0, y: 0 }, &mut 0, &mut out);
    for (l, u) in out {
        let Some(src) = l.attribute("src") else { continue };
        let pic = Pic::from_file(&part(&mut f, &all, src)?).map_err(bad)?;
        let op = l.attribute("composite-op").unwrap_or("").rsplit(':').next().unwrap_or("");
        let blend = match op {
            "multiply" | "screen" | "overlay" | "darken" | "lighten" | "difference" | "exclusion" | "hue" | "saturation" | "color" | "luminosity" => {
                crate::gpu::MIXES.into_iter().find(|m| *m == op).unwrap_or("")
            }
            "color-dodge" => "dodge",
            "color-burn" => "burn",
            "hard-light" => "hard",
            "soft-light" => "soft",
            "plus" | "lighter" => "add",
            _ => "",
        };
        each(Sheet {
            name: l.attribute("name").unwrap_or("").into(),
            face: Face::Pic(pic, u.x, u.y),
            o: u.o,
            on: u.on,
            blend,
            mask: op == "src-atop",
            band: u.band,
            folder: u.folder,
        })?;
    }
    Ok(())
}

#[cfg(test)]
pub mod tests {
    use super::*;

    /// Writes a small drawing the way Photoshop does: a picture, a folder with a clipped layer and a hidden one, and a plain colour at the back.
    pub fn sample(rle: bool, depth: u16) -> Vec<u8> {
        let mut o = b"8BPS\0\x01\0\0\0\0\0\0\0\x03".to_vec();
        for v in [40u32, 30] {
            o.extend(v.to_be_bytes());
        }
        o.extend(depth.to_be_bytes());
        o.extend(3u16.to_be_bytes());
        o.extend([0; 8]);
        let deep = depth as usize / 8;
        struct L<'a>(&'a str, [i32; 4], [u8; 4], &'a [u8; 4], u8, bool, bool, u32, Option<[f64; 3]>, bool);
        // name, left top right bottom, colour, blend, opacity, clipped, hidden, folder, plain colour, mask
        let all = [
            L("Paper", [0; 4], [0; 4], b"norm", 255, false, false, 0, Some([250.0, 240.0, 230.0]), false),
            L("</Layer group>", [0; 4], [0; 4], b"norm", 255, false, false, 3, None, false),
            L("Body", [2, 4, 12, 24], [200, 100, 50, 255], b"norm", 255, false, false, 0, None, true),
            L("Shine", [4, 6, 9, 9], [255, 255, 255, 128], b"scrn", 128, true, false, 0, None, false),
            L("แมว", [0; 4], [0; 4], b"pass", 128, false, false, 1, None, false),
            L("Draft", [0, 0, 30, 40], [0, 0, 0, 255], b"mul ", 255, false, true, 0, None, false),
        ];
        let mut rec = (-(all.len() as i16)).to_be_bytes().to_vec();
        let mut data = vec![];
        for L(name, at, c, mode, op, clip, hide, folder, plain, veil) in &all {
            let (w, h) = ((at[2] - at[0]) as usize, (at[3] - at[1]) as usize);
            for i in [1, 0, 3, 2] {
                rec.extend(at[i].to_be_bytes());
            }
            let mut ch: Vec<(i16, Vec<u8>)> = [(-1i16, c[3]), (0, c[0]), (1, c[1]), (2, c[2])]
                .into_iter()
                .map(|(id, v)| {
                    let row: Vec<u8> = (0..w * deep).map(|i| if i % deep == 0 { v } else { 0 }).collect();
                    (id, packed(&vec![row; h], rle))
                })
                .collect();
            if *veil {
                ch.push((-2, packed(&vec![vec![0u8; 3 * deep]; 5], rle)));
            }
            rec.extend((ch.len() as u16).to_be_bytes());
            for (id, d) in ch {
                rec.extend(id.to_be_bytes());
                rec.extend((d.len() as u32).to_be_bytes());
                data.extend(d);
            }
            rec.extend(b"8BIM");
            rec.extend(*mode);
            rec.extend([*op, *clip as u8, (*hide as u8) << 1, 0]);
            let mut x = vec![];
            if *veil {
                x.extend(20u32.to_be_bytes());
                for v in [4i32, 2, 9, 5] {
                    x.extend(v.to_be_bytes());
                }
                x.extend([255, 0, 0, 0]);
            } else {
                x.extend([0; 4]);
            }
            x.extend([0; 4]);
            x.extend([1, b'x', 0, 0]);
            let mut more = |k: &[u8; 4], d: Vec<u8>| {
                x.extend(b"8BIM");
                x.extend(k);
                x.extend((d.len() as u32).to_be_bytes());
                x.extend(&d);
                x.extend(vec![0; d.len() % 2]);
            };
            let u: Vec<u16> = name.encode_utf16().collect();
            more(b"luni", (u.len() as u32).to_be_bytes().into_iter().chain(u.iter().flat_map(|c| c.to_be_bytes())).collect());
            if *folder > 0 {
                more(b"lsct", folder.to_be_bytes().to_vec());
            }
            if let Some(c) = plain {
                more(b"SoCo", [b"Rd  ", b"Grn ", b"Bl  "].into_iter().zip(c).flat_map(|(k, v)| [&k[..], b"doub", &v.to_be_bytes()].concat()).collect());
            }
            rec.extend((x.len() as u32).to_be_bytes());
            rec.extend(x);
        }
        rec.extend(data);
        rec.extend(vec![0; rec.len() % 2]);
        let mut info = vec![];
        if depth == 8 {
            info.extend((rec.len() as u32).to_be_bytes());
            info.extend(&rec);
            info.extend([0; 4]);
        } else {
            info.extend([0; 8]);
            info.extend(b"8BIMLr16");
            info.extend((rec.len() as u32).to_be_bytes());
            info.extend(&rec);
        }
        info.extend(vec![0; (4 - info.len() % 4) % 4]);
        info.extend([0; 4]);
        o.extend((info.len() as u32).to_be_bytes());
        o.extend(info);
        o.extend([0, 0]);
        o.extend(vec![77; 30 * 40 * 3 * deep]);
        o
    }
    fn packed(rows: &[Vec<u8>], rle: bool) -> Vec<u8> {
        let mut o = vec![0, rle as u8];
        if !rle {
            rows.iter().for_each(|r| o.extend(r));
            return o;
        }
        let r: Vec<Vec<u8>> = rows
            .iter()
            .map(|r| {
                // half as it is, half as runs
                let (a, b) = r.split_at(r.len() / 2);
                let mut o = vec![];
                if !a.is_empty() {
                    o.push(a.len() as u8 - 1);
                    o.extend(a);
                }
                for q in b.chunk_by(|a, b| a == b) {
                    if q.len() == 1 { o.extend([0, q[0]]) } else { o.extend([(1 - q.len() as i32) as i8 as u8, q[0]]) }
                }
                o
            })
            .collect();
        r.iter().for_each(|r| o.extend((r.len() as u16).to_be_bytes()));
        r.iter().for_each(|r| o.extend(r));
        o
    }

    fn all(b: &[u8], name: &str) -> Vec<Sheet> {
        let p = std::env::temp_dir().join(format!("salt-layered-{}-{name}", std::process::id()));
        std::fs::write(&p, b).unwrap();
        let mut v = vec![];
        read(&p, &mut |s| {
            v.push(s);
            Ok(())
        })
        .unwrap();
        let q = size(&p).unwrap();
        assert!((q.0, q.1) == (30, 40) && q.2 > 100.0);
        std::fs::remove_file(&p).unwrap();
        v
    }

    #[test]
    fn reads_layers_folders_and_masks() {
        for (rle, depth) in [(false, 8), (true, 8), (false, 16), (true, 16)] {
            let v = all(&sample(rle, depth), &format!("{rle}{depth}.psd"));
            let names: Vec<&str> = v.iter().map(|s| s.name.as_str()).collect();
            assert_eq!(names, ["Paper", "Body", "Shine", "Draft"], "{rle} {depth}");
            assert!(matches!(v[0].face, Face::Plain(Ink(250, 240, 230, 255), (30, 40))) && v[0].band == 0);
            let Face::Pic(p, 2, 4) = &v[1].face else { panic!("where is it") };
            assert_eq!((p.w, p.h, v[1].band, v[1].folder.as_str(), v[1].on), (10, 20, 1, "แมว", true));
            // the mask lies over its left upper corner
            assert_eq!((&p.px[..4], &p.px[4 * 3..4 * 4]), (&[0u8, 0, 0, 0][..], &[200u8, 100, 50, 255][..]));
            assert!((v[1].o - 128.0 / 255.0).abs() < 1e-6 && (v[2].o - (128.0f32 / 255.0).powi(2)).abs() < 1e-6);
            assert_eq!((v[2].blend, v[2].mask, v[3].blend, v[3].on, v[3].band), ("screen", true, "multiply", false, 0));
            let Face::Pic(p, ..) = &v[2].face else { panic!() };
            assert_eq!(p.px[..4], [128, 128, 128, 128]);
        }
    }

    #[test]
    fn a_broken_drawing_says_so() {
        let b = sample(true, 8);
        let p = std::env::temp_dir().join(format!("salt-layered-{}-broken.psd", std::process::id()));
        for n in [10, 30, 60, 200, 700, 1200] {
            std::fs::write(&p, &b[..n.min(b.len() - 1)]).unwrap();
            let r = read(&p, &mut |_| Ok(()));
            assert!(n > 600 || r.is_err(), "{n} {r:?}");
        }
        let _ = std::fs::remove_file(&p);
    }

    #[test]
    fn reads_openraster() {
        let dir = std::env::temp_dir().join(format!("salt-layered-{}-ora", std::process::id()));
        std::fs::create_dir_all(&dir).unwrap();
        let x = r#"<?xml version='1.0' encoding='UTF-8'?><image w="30" h="40"><stack><stack name="Head" opacity="0.5" x="1" y="2">
            <layer name="Eyes" src="data/a.png" x="3" y="4" composite-op="svg:multiply"/></stack>
            <layer name="Sky" src="data/a.png" visibility="hidden"/></stack></image>"#;
        let mut pic = Pic::new(2, 3);
        pic.px.fill(255);
        std::fs::write(dir.join("a"), pic.png().unwrap()).unwrap();
        std::fs::write(dir.join("x"), x).unwrap();
        let z = dir.join("z");
        zip::write(&z, &[("stack.xml".into(), dir.join("x")), ("data/a.png".into(), dir.join("a"))]).unwrap();
        let v = all(&std::fs::read(&z).unwrap(), "o.ora");
        assert_eq!(
            v.iter().map(|s| (s.name.as_str(), s.on, s.o, s.blend, s.band, s.folder.as_str())).collect::<Vec<_>>(),
            [("Sky", false, 1.0, "", 0, ""), ("Eyes", true, 0.5, "multiply", 1, "Head")]
        );
        assert!(matches!(&v[1].face, Face::Pic(p, 4, 6) if p.w == 2));
        let _ = std::fs::remove_dir_all(&dir);
    }
}
