//! Brings files into the library: pictures, moving pictures, clips, 3D models, whole designs and fonts.
//! What goes wrong is told with a short word that the pages put into a sentence.

use crate::{
    clip,
    doc::{Doc, Ink, Layer, Model},
    fonts,
    raster::Pic,
    store,
};
use image::{AnimationDecoder, ImageDecoder};
use std::{
    fs::File,
    io::{BufReader, Read},
    path::Path,
};

/// What a file is, by its first bytes and not by its name.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Sort {
    /// one of our own designs
    Design,
    Model(&'static str),
    Still(&'static str),
    Film,
    Clip(&'static str),
    Font,
    /// nothing we read ourselves; the phone may be able to turn it into a picture
    Odd,
}

/// Pictures larger than this are made smaller by the phone first.
const DOTS: u64 = 16 << 20;
const MOST_FRAMES: usize = 300;
const MOST_BYTES: u64 = 160 << 20;

pub fn sort(path: &Path) -> Sort {
    let mut h = Vec::with_capacity(4096);
    if File::open(path).and_then(|f| f.take(4096).read_to_end(&mut h)).is_err() {
        return Sort::Odd;
    }
    let has = |s: &[u8]| h.windows(s.len()).any(|w| w == s);
    match h.as_slice() {
        [b'P', b'K', 3, 4, ..] => Sort::Design,
        [b'g', b'l', b'T', b'F', ..] => Sort::Model("glb"),
        [b'G', b'I', b'F', b'8', ..] => Sort::Film,
        [0x89, b'P', b'N', b'G', ..] => {
            if has(b"acTL") {
                Sort::Film
            } else {
                Sort::Still("png")
            }
        }
        [0xFF, 0xD8, 0xFF, ..] => Sort::Still("jpg"),
        [b'R', b'I', b'F', b'F', _, _, _, _, b'W', b'E', b'B', b'P', ..] => {
            if has(b"ANIM") || has(b"ANMF") {
                Sort::Film
            } else {
                Sort::Still("webp")
            }
        }
        [b'B', b'M', ..] if h.len() > 26 => Sort::Still("bmp"),
        [0x1A, 0x45, 0xDF, 0xA3, ..] => Sort::Clip("webm"),
        [_, _, _, _, b'f', b't', b'y', b'p', brand @ ..] => {
            let still = [&b"heic"[..], b"heix", b"heim", b"heis", b"hevc", b"mif1", b"msf1", b"avif", b"avis"];
            if still.iter().any(|s| brand.starts_with(s)) { Sort::Odd } else { Sort::Clip("mp4") }
        }
        [_, _, _, _, b'm', b'o', b'o', b'v', ..] | [_, _, _, _, b'w', b'i', b'd', b'e', ..] | [_, _, _, _, b'm', b'd', b'a', b't', ..] => Sort::Clip("mp4"),
        [0, 1, 0, 0, 0, _, ..] | [b'O', b'T', b'T', b'O', ..] | [b't', b't', b'c', b'f', ..] | [b't', b'r', b'u', b'e', ..] => Sort::Font,
        #[cfg(not(target_os = "android"))]
        [b'S', b'A', b'L', b'T', b'C', ..] => Sort::Clip("mp4"),
        t => {
            let t = t.strip_prefix(b"\xEF\xBB\xBF").unwrap_or(t);
            let first = t.iter().find(|c| !c.is_ascii_whitespace());
            if first == Some(&b'{') && (has(b"\"asset\"") || has(b"\"scenes\"") || has(b"\"buffers\"") || has(b"\"accessors\"")) {
                Sort::Model("gltf")
            } else {
                Sort::Odd
            }
        }
    }
}

/// The phone has to turn this one into an ordinary picture (or a smaller one) before we can take it.
pub fn needs_help(path: &Path) -> bool {
    match sort(path) {
        Sort::Odd => true,
        Sort::Still(_) => dots(path).is_none_or(|(w, h)| w as u64 * h as u64 > DOTS || w.max(h) > 16384),
        _ => false,
    }
}
fn dots(path: &Path) -> Option<(u32, u32)> {
    image::ImageReader::open(path).ok()?.with_guessed_format().ok()?.into_dimensions().ok()
}

/// How large the picture or clip of a layer is, as one sees it.
pub fn size_of(design: &Path, l: &Layer) -> Option<(f32, f32)> {
    let p = design.join("assets").join(l.frames.first().map_or(&l.src, |f| &f.0));
    let (w, h) = if l.kind == "clip" { clip::probe(&p).map(|i| (i.w, i.h)).ok() } else { dots(&p) }?;
    (w > 0 && h > 0).then_some((w as f32, h as f32))
}

/// What came out of a file.
#[derive(Clone, Debug, PartialEq)]
pub enum Got {
    /// a new design in the library
    Design(String),
    Layer(Box<Layer>),
    Font(String),
}

/// A file name as a name for people.
pub fn title(file: &str) -> String {
    let n = file.rsplit(['/', '\\']).next().unwrap_or("");
    let n = n.strip_suffix(".salt.zip").unwrap_or(n.rsplit_once('.').map_or(n, |(a, _)| a));
    n.replace('_', " ").trim().chars().filter(|c| !c.is_control()).take(40).collect()
}

/// A new design made of this file.
pub fn design(files: &Path, path: &Path, name: &str, screen: (f32, f32)) -> Result<Got, String> {
    let kind = sort(path);
    if kind == Sort::Design {
        return store::unpack(files, path).map(Got::Design).map_err(|e| if e == "too_many" { e } else { "bad_file".into() });
    }
    if kind == Sort::Font {
        return font(path, name);
    }
    store::room(files)?;
    let id = store::new_id();
    let dir = store::dir(files, &id);
    let r = (|| {
        let a = dir.join("assets");
        std::fs::create_dir_all(&a).map_err(|e| e.to_string())?;
        let (mut l, mean) = read(&a, path, kind)?;
        l.id = 1;
        if !name.is_empty() {
            l.name = name.into();
        }
        let d = around(l, mean, name, screen);
        store::save(files, &id, &d)
    })();
    match r {
        Ok(()) => Ok(Got::Design(id)),
        Err(e) => {
            let _ = std::fs::remove_dir_all(&dir);
            Err(e)
        }
    }
}

/// The page around a single picture, clip or model.
fn around(mut l: Layer, mean: Ink, name: &str, screen: (f32, f32)) -> Doc {
    let name = if name.is_empty() { l.name.clone() } else { name.to_string() };
    if l.kind == "model" {
        let mut d = Doc::new(&name, "paper", screen.0, screen.1);
        d.bg = vec![Ink::WHITE, Ink::rgb(0xdcebf5)];
        (l.x, l.y, l.w, l.h) = (d.w / 2.0, d.h / 2.0, d.w, d.w);
        d.layers.push(l);
        return d;
    }
    let sheet = if l.kind == "image" { fitting(l.w, l.h) } else { None };
    let (w, h, kind) = sheet.unwrap_or((screen.0, screen.1, "paper"));
    let mut d = Doc::new(&name, kind, w, h);
    (l.x, l.y) = (w / 2.0, h / 2.0);
    if sheet.is_some() {
        d.bg = vec![Ink::CLEAR];
    } else {
        d.bg = vec![if mean.3 == 255 { mean } else { Ink::WHITE }];
        d.from = "shot".into();
        l.crop = Some([0.5, 0.5, 1.0]);
    }
    (l.w, l.h) = (w, h);
    d.layers.push(l);
    d
}

/// A drawing made on one of our sheets goes back to the page it was made for.
fn fitting(w: f32, h: f32) -> Option<(f32, f32, &'static str)> {
    let all = store::SIZES.iter().filter(|s| s.2 > 0).map(|s| store::size(s.0, (0.0, 0.0)));
    let same = |a: &(f32, f32, &str)| (w, h) == (a.0, a.1);
    let times = |a: &(f32, f32, &str)| {
        let k = w / a.0;
        k >= 1.0 && (w / h - a.0 / a.1).abs() < 0.002 && (k * 4.0 - (k * 4.0).round()).abs() < 0.02
    };
    all.clone().find(same).or_else(|| all.clone().find(times))
}

/// The same file as one more layer of an open design. Its files are copied there; the layer itself is for the caller to put in.
pub fn layer(files: &Path, id: &str, page: (f32, f32), path: &Path, name: &str) -> Result<Got, String> {
    layer_in(&store::dir(files, id), page, path, name)
}
/// `dir`: where the design lies, also one that is not in the library yet.
pub fn layer_in(dir: &Path, page: (f32, f32), path: &Path, name: &str) -> Result<Got, String> {
    let kind = sort(path);
    match kind {
        Sort::Font => return font(path, name),
        Sort::Design => return Err("not_here".into()),
        _ => {}
    }
    let a = dir.join("assets");
    std::fs::create_dir_all(&a).map_err(|e| e.to_string())?;
    let (mut l, _) = read(&a, path, kind)?;
    if !name.is_empty() {
        l.name = name.into();
    }
    let (w, h) = page;
    (l.x, l.y) = (w / 2.0, h / 2.0);
    if l.kind == "model" {
        (l.w, l.h) = (w.min(h), w.min(h));
    } else {
        let same = (l.w / l.h - w / h).abs() < 0.004;
        let k = if same { w / l.w } else { (w / l.w).min(h / l.h).min(1.0 / 0.9) * 0.9 };
        (l.w, l.h) = ((l.w * k).round().max(1.0), (l.h * k).round().max(1.0));
    }
    Ok(Got::Layer(Box::new(l)))
}
/// Layer `old` shows what `new` brought: same place, same width, same movement. False: they are of different kinds.
pub fn swap(old: &mut Layer, new: &Layer) -> bool {
    if old.kind == "model" && new.kind == "model" {
        if let (Some(a), Some(b)) = (&mut old.model, &new.model) {
            a.src = b.src.clone();
        }
        return true;
    }
    let flat = |l: &Layer| matches!(l.kind.as_str(), "image" | "clip");
    if !flat(old) || !flat(new) {
        return false;
    }
    if old.crop.is_none() {
        old.h = old.w * new.h / new.w;
    }
    (old.kind, old.src, old.frames, old.len) = (new.kind.clone(), new.src.clone(), new.frames.clone(), new.len);
    (old.from, old.to) = (0, 0);
    true
}

fn font(path: &Path, name: &str) -> Result<Got, String> {
    let b = std::fs::read(path).map_err(|e| e.to_string())?;
    if b.len() > 40 << 20 {
        return Err("too_big".into());
    }
    fonts::add(b, name).map(Got::Font).map_err(|_| "bad_file".into())
}

/// The first free name: p1, p2 …
fn free(dir: &Path, start: &str) -> String {
    let used: std::collections::HashSet<String> =
        std::fs::read_dir(dir).into_iter().flatten().flatten().filter_map(|f| Some(f.file_name().to_str()?.split(['.', '_']).next()?.to_string())).collect();
    (1..).map(|i| format!("{start}{i}")).find(|n| !used.contains(n)).unwrap_or_default()
}

fn read(assets: &Path, path: &Path, kind: Sort) -> Result<(Layer, Ink), String> {
    let copy = |to: &str| std::fs::copy(path, assets.join(to)).map(|_| ()).map_err(|_| "no_room".to_string());
    match kind {
        Sort::Model(end) => {
            let b = std::fs::read(path).map_err(|e| e.to_string())?;
            crate::model::check(&b)?;
            let n = format!("{}.{end}", free(assets, "m"));
            copy(&n)?;
            let mut l = Layer::new(0, "model", "Model", 0.0, 0.0, 1.0, 1.0);
            l.model = Some(Model { src: n, ..Default::default() });
            Ok((l, Ink::CLEAR))
        }
        Sort::Still(end) => {
            let p = std::fs::read(path).map_err(|e| e.to_string()).and_then(|b| Pic::from_file(&b)).map_err(|_| "bad_file")?;
            let mut l = Layer::new(0, "image", "Picture", 0.0, 0.0, p.w as f32, p.h as f32);
            l.src = format!("{}.{end}", free(assets, "p"));
            copy(&l.src)?;
            Ok((l, p.mean()))
        }
        Sort::Film => film(assets, path),
        Sort::Clip(end) => {
            let i = clip::probe(path).map_err(|_| "bad_clip")?;
            let n = format!("{}.{end}", free(assets, "c"));
            let to = assets.join(&n);
            // the sound is of no use here; if the clip can't be written without it, it is kept as it is
            let good =
                clip::quiet(path, &to).is_ok() && clip::probe(&to).is_ok_and(|j| (j.w, j.h, j.turn) == (i.w, i.h, i.turn) && (j.ms - i.ms).abs() < i.ms / 10 + 200);
            if !good {
                copy(&n)?;
            }
            let mean = clip::still(&to, i.ms / 4).map(|(f, _)| f.mean()).map_err(|_| "bad_clip")?;
            let mut l = Layer::new(0, "clip", "Clip", 0.0, 0.0, i.w as f32, i.h as f32);
            (l.src, l.len) = (n, i.ms.min(i32::MAX as i64) as i32);
            Ok((l, mean))
        }
        _ => Err("bad_file".into()),
    }
}

type Frames = image::Frames<'static>;
fn frames(path: &Path) -> Result<Frames, String> {
    let e = |e: image::ImageError| e.to_string();
    let open = || File::open(path).map(BufReader::new).map_err(|e| e.to_string());
    let mut h = [0u8; 4];
    File::open(path).and_then(|mut f| f.read_exact(&mut h)).map_err(|e| e.to_string())?;
    let small = |(w, h): (u32, u32)| if w > 0 && h > 0 && w as u64 * h as u64 <= DOTS { Ok(()) } else { Err("too_big".to_string()) };
    match &h {
        b"GIF8" => {
            let d = image::codecs::gif::GifDecoder::new(open()?).map_err(e)?;
            small(d.dimensions())?;
            Ok(d.into_frames())
        }
        b"RIFF" => {
            let d = image::codecs::webp::WebPDecoder::new(open()?).map_err(e)?;
            small(d.dimensions())?;
            Ok(d.into_frames())
        }
        _ => {
            let d = image::codecs::png::PngDecoder::new(open()?).map_err(e)?;
            small(d.dimensions())?;
            Ok(d.apng().map_err(e)?.into_frames())
        }
    }
}
fn film(assets: &Path, path: &Path) -> Result<(Layer, Ink), String> {
    // how many there are decides how large they may be
    let mut n = 0u64;
    let mut size = (1, 1);
    for f in frames(path)?.take(MOST_FRAMES) {
        let Ok(f) = f else { break };
        size = f.buffer().dimensions();
        n += 1;
    }
    if n == 0 {
        return Err("bad_file".into());
    }
    let k = (MOST_BYTES as f32 / (size.0 as f32 * size.1 as f32 * 4.0 * n as f32)).sqrt().min(1.0);
    let name = free(assets, "g");
    let mut l = Layer::new(0, "image", "Moving picture", 0.0, 0.0, size.0 as f32, size.1 as f32);
    let mut last: Option<image::RgbaImage> = None;
    let mut mean = Ink::CLEAR;
    for f in frames(path)?.take(MOST_FRAMES) {
        let Ok(f) = f else { break };
        let (a, b) = f.delay().numer_denom_ms();
        let ms = (a / b.max(1)) as i32;
        let ms = if ms <= 10 { 100 } else { ms.min(60_000) };
        let i = f.into_buffer();
        if last.as_ref() == Some(&i)
            && let Some(f) = l.frames.last_mut()
        {
            f.1 += ms;
            continue;
        }
        let mut p = Pic { w: i.width(), h: i.height(), px: i.as_raw().clone() };
        crate::raster::multiply(&mut p.px);
        if last.is_none() {
            mean = p.mean();
        }
        if k < 1.0 {
            let (w, h) = (((p.w as f32 * k) as u32).max(1), ((p.h as f32 * k) as u32).max(1));
            p = p.sized(w, h);
        }
        let to = format!("{name}_{:03}.png", l.frames.len());
        std::fs::write(assets.join(&to), p.png()?).map_err(|_| "no_room")?;
        l.frames.push((to, ms));
        last = Some(i);
    }
    l.src = l.frames[0].0.clone();
    if l.frames.len() == 1 {
        l.frames.clear();
    }
    Ok((l, mean))
}

// ------------------------------------------------------------------------------------------------ sheets to draw on in another app

/// A see-through page of the right size with lines that show what will be where.
pub fn sheet(what: &str, screen: (f32, f32), thai: bool) -> Result<Pic, String> {
    use crate::fonts::Type;
    use tiny_skia as sk;
    let (w, h, kind) = store::size(what, screen);
    let mut m = sk::Pixmap::new(w as u32, h as u32).ok_or("size")?;
    let paper = kind == "paper";
    let u = w / 1080.0 * if paper { 1.0 } else { (1080.0 / w).min(1.6) };
    let ink = |a: u8| {
        let mut p = sk::Paint { anti_alias: true, ..Default::default() };
        p.set_color_rgba8(0, 0x68, 0xb0, a);
        p
    };
    let line = |m: &mut sk::Pixmap, path: Option<sk::Path>, a: u8, dash: bool| {
        if let Some(p) = path {
            let dash = if dash { sk::StrokeDash::new(vec![18.0 * u, 12.0 * u], 0.0) } else { None };
            m.stroke_path(&p, &ink(a), &sk::Stroke { width: 3.0 * u, dash, ..Default::default() }, sk::Transform::identity(), None);
        }
    };
    let bar = |x0: f32, y0: f32, x1: f32, y1: f32| {
        let mut b = sk::PathBuilder::new();
        b.move_to(x0, y0);
        b.line_to(x1, y1);
        b.finish()
    };
    let rect = |x0: f32, y0: f32, x1: f32, y1: f32, r: f32| {
        let mut l = Layer::new(0, "shape", "", 0.0, 0.0, x1 - x0, y1 - y0);
        (l.shape, l.round) = ("rect".into(), r);
        crate::raster::shape_path(&l).and_then(|p| p.transform(sk::Transform::from_translate(x0, y0)))
    };
    let say = |m: &mut sk::Pixmap, en: &str, th: &str, x: f32, y: f32| {
        let (p, _, h) = fonts::letters(if thai { th } else { en }, &Type::plain(30.0 * u, 500));
        if let Some(p) = p {
            m.fill_path(&p, &ink(0xb0), sk::FillRule::Winding, sk::Transform::from_translate(x, y - h), None);
        }
    };
    if paper {
        let (top, low) = (0.043 * h, h - 0.054 * h);
        line(&mut m, rect(2.0, 2.0, w - 2.0, h - 2.0, 0.0), 0xb0, false);
        line(&mut m, bar(0.0, top, w, top), 0xb0, true);
        say(&mut m, "Top bar", "แถบบน", 24.0, top - 14.0 * u);
        line(&mut m, rect(0.14 * w, 0.085 * h, 0.86 * w, 0.24 * h, 40.0), 0xb0, true);
        say(&mut m, "Lock screen clock", "นาฬิกาหน้าล็อก", 0.16 * w, 0.115 * h);
        let cw = w / 4.0;
        let ch = 275.0 / 252.0 * cw;
        let y0 = low - ch * 6.4;
        for r in 0..6 {
            for i in 0..4 {
                let (x, y, g) = (cw * i as f32, y0 + ch * r as f32 + 35.0 * u, 55.0 * u);
                line(&mut m, rect(x + g, y, x + cw - g, y + cw - 2.0 * g, 44.0 * u), 0x66, true);
            }
        }
        say(&mut m, "Icons are usually here", "ไอคอนมักอยู่แถวนี้", 24.0, y0);
        line(&mut m, bar(0.0, low, w, low), 0xb0, true);
        say(&mut m, "Buttons", "ปุ่มล่าง", 24.0, low + 60.0 * u);
        line(&mut m, bar(w / 2.0, h / 2.0 - 40.0, w / 2.0, h / 2.0 + 40.0), 0xb0, false);
        line(&mut m, bar(w / 2.0 - 40.0, h / 2.0, w / 2.0 + 40.0, h / 2.0), 0xb0, false);
    } else {
        let (r, g) = if kind == "icon" { (60.0, 14.0) } else { (72.0, 32.0) };
        line(&mut m, rect(2.0, 2.0, w - 2.0, h - 2.0, r), 0xb0, false);
        line(&mut m, rect(g, g, w - g, h - g, r - g / 2.0), 0xb0, true);
        line(&mut m, bar(w / 2.0, g, w / 2.0, h - g), 0x66, true);
        line(&mut m, bar(g, h / 2.0, w - g, h / 2.0), 0x66, true);
    }
    Ok(Pic { w: m.width(), h: m.height(), px: m.take() })
}

#[cfg(test)]
mod tests {
    use super::*;

    fn gif(p: &Path, colours: &[[u8; 4]]) {
        let mut e = image::codecs::gif::GifEncoder::new(File::create(p).unwrap());
        for c in colours {
            let i = image::RgbaImage::from_pixel(60, 40, image::Rgba(*c));
            e.encode_frame(image::Frame::from_parts(i, 0, 0, image::Delay::from_numer_denom_ms(80, 1))).unwrap();
        }
    }

    #[test]
    fn takes_every_kind_of_file() {
        let f = std::env::temp_dir().join(format!("salt-bring-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&f);
        std::fs::create_dir_all(&f).unwrap();
        let screen = (1080.0, 2340.0);
        let id = |g: Result<Got, String>| match g.unwrap() {
            Got::Design(i) => i,
            o => panic!("{o:?}"),
        };
        // a photo fills the screen
        let p = f.join("photo.bin");
        image::RgbaImage::from_pixel(800, 600, image::Rgba([200, 90, 40, 255])).save_with_format(&p, image::ImageFormat::Png).unwrap();
        assert!(sort(&p) == Sort::Still("png") && !needs_help(&p));
        let d = store::load(&f, &id(design(&f, &p, "My photo", screen))).unwrap();
        let l = &d.layers[0];
        assert_eq!((d.name.as_str(), d.from.as_str(), l.w, l.h, l.crop, d.bg[0]), ("My photo", "shot", 1080.0, 2340.0, Some([0.5, 0.5, 1.0]), Ink(200, 90, 40, 255)));
        // drawings on our sheets go back to their page
        for (what, k) in [("wide", 1.0), ("icon", 2.0), ("small", 2.0), ("big", 1.0), ("tall", 1.5), ("bar", 1.0), ("half", 1.0)] {
            let s = store::size(what, screen);
            let q = f.join("drawn.png");
            image::RgbaImage::new((s.0 * k) as u32, (s.1 * k) as u32).save(&q).unwrap();
            let d = store::load(&f, &id(design(&f, &q, "", screen))).unwrap();
            assert_eq!((d.w, d.h, d.kind.as_str(), d.bg[0]), if what == "icon" { (500.0, 550.0, "widget", Ink::CLEAR) } else { (s.0, s.1, s.2, Ink::CLEAR) }, "{what}");
        }
        // a moving picture: the same picture twice is one that stays longer
        let g = f.join("a.gif");
        gif(&g, &[[255, 0, 0, 255], [255, 0, 0, 255], [0, 0, 255, 255]]);
        assert_eq!(sort(&g), Sort::Film);
        let i = id(design(&f, &g, "", screen));
        let d = store::load(&f, &i).unwrap();
        assert_eq!(d.layers[0].frames, [("g1_000.png".to_string(), 160), ("g1_001.png".to_string(), 80)]);
        assert_eq!(d.name, "Moving picture");
        // as a layer of a design that is open
        let Ok(Got::Layer(mut l)) = layer(&f, &i, (1000.0, 500.0), &p, "x") else { panic!() };
        assert_eq!((l.src.as_str(), l.w, l.h), ("p1.png", 600.0, 450.0));
        let Ok(Got::Layer(n)) = layer(&f, &i, (1000.0, 500.0), &g, "y") else { panic!() };
        assert!(swap(&mut l, &n) && l.frames.len() == 2 && (l.w, l.h) == (600.0, 400.0) && l.name == "x" && n.src == "g2_000.png");
        // a clip
        let c = f.join("clip");
        std::fs::write(&c, r#"SALTCLIP{"w":320,"h":200,"ms":3000,"turn":90}"#).unwrap();
        let d = store::load(&f, &id(design(&f, &c, "Clip", screen))).unwrap();
        assert_eq!((d.layers[0].kind.as_str(), d.layers[0].len, d.from.as_str()), ("clip", 3000, "shot"));
        // models, whole designs, fonts
        let m = f.join("m");
        std::fs::write(&m, include_bytes!("../models/shark.glb")).unwrap();
        let i = id(design(&f, &m, "Fish", screen));
        let d = store::load(&f, &i).unwrap();
        assert_eq!((d.layers[0].model.as_ref().unwrap().src.as_str(), d.layers[0].h), ("m1.glb", 1080.0));
        let z = store::pack(&f, &i, &f.join("out")).unwrap();
        assert_eq!(store::load(&f, &id(design(&f, &z, "", screen))).unwrap().name, "Fish");
        // and what can't be read says so and leaves nothing behind
        let n = store::Lib::default().list(&f).len();
        for (bytes, why) in [
            (&b"hello"[..], "bad_file"),
            (b"\x89PNG\r\n\x1a\nbroken", "bad_file"),
            (b"GIF89a", "bad_file"),
            (b"glTF\x02\0\0\0", "bad_file"),
            (b"PK\x03\x04", "bad_file"),
            (b"\0\0\0\x18ftypmp42", "bad_clip"),
        ] {
            std::fs::write(&p, bytes).unwrap();
            assert_eq!(
                design(&f, &p, "", screen).map_err(|e| if e.contains(' ') { "bad_file".into() } else { e }),
                Err(why.to_string()),
                "{:?}",
                String::from_utf8_lossy(bytes)
            );
        }
        assert_eq!((store::Lib::default().list(&f).len(), std::fs::read_dir(f.join("library")).unwrap().count()), (n, n));
        std::fs::write(&p, b"\0\0\0\x18ftypheic\0\0\0\0").unwrap();
        assert!(needs_help(&p));
        assert_eq!((title("a/b/my_cat.salt.zip"), title("photo.of.me.jpg"), title("x")), ("my cat".into(), "photo.of.me".into(), "x".into()));
        let _ = std::fs::remove_dir_all(&f);
    }

    #[test]
    fn draws_the_sheets() {
        for (what, ..) in store::SIZES {
            for thai in [false, true] {
                let p = sheet(what, (1080.0, 2340.0), thai).unwrap();
                assert!(p.px.as_chunks::<4>().0.iter().filter(|q| q[3] > 0).count() > 500, "{what}");
                if let (Ok(d), true) = (std::env::var("SALT_OUT"), thai) {
                    std::fs::write(Path::new(&d).join(format!("sheet-{what}.png")), p.png().unwrap()).unwrap();
                }
            }
        }
    }
}
