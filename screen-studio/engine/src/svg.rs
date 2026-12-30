//! Drawings made of outlines (SVG): sharp at every size, and they can be taken apart into shapes that are changed and moved one by one.

use crate::{
    doc::{Ink, Layer},
    raster::Pic,
};
use resvg::usvg::{self, Group, Node, Options, Paint, Tree};
use std::{
    fmt::Write,
    io::Read,
    path::{Path, PathBuf},
    sync::{Arc, Mutex},
};
use tiny_skia as sk;

const BAD: &str = "bad_file";
const MOST_BYTES: u64 = 24 << 20;
/// So many pieces fit into a list one can still find one's way in.
pub const MOST: usize = 150;

/// The words of the file, also when it is packed.
pub fn text(bytes: &[u8]) -> Result<String, String> {
    let b = if bytes.starts_with(&[0x1f, 0x8b]) {
        let mut v = vec![];
        flate2::read::GzDecoder::new(bytes).take(MOST_BYTES * 2).read_to_end(&mut v).map_err(|_| BAD)?;
        v
    } else {
        bytes.to_vec()
    };
    match b.as_slice() {
        [0xff, 0xfe, r @ ..] => Ok(String::from_utf16_lossy(&r.as_chunks::<2>().0.iter().map(|c| u16::from_le_bytes(*c)).collect::<Vec<_>>())),
        [0xfe, 0xff, r @ ..] => Ok(String::from_utf16_lossy(&r.as_chunks::<2>().0.iter().map(|c| u16::from_be_bytes(*c)).collect::<Vec<_>>())),
        _ => String::from_utf8(b).map_err(|_| BAD.into()),
    }
}

/// It has written words. Those need the fonts of the computer it was made on, so they are left out here.
pub fn has_words(text: &str) -> bool {
    text.contains("<text") || text.contains(":text ")
}

pub fn parse(text: &str) -> Result<Tree, String> {
    let o = usvg::roxmltree::ParsingOptions { allow_dtd: true, nodes_limit: 400_000, ..Default::default() };
    let x = usvg::roxmltree::Document::parse_with_options(text.trim_start_matches('\u{feff}'), o).map_err(|_| BAD)?;
    // pictures may only come from inside the file, never from a place on the phone that it names
    let image_href = usvg::ImageHrefResolver { resolve_data: usvg::ImageHrefResolver::default_data_resolver(), resolve_string: Box::new(|_, _, _| None) };
    let t = Tree::from_xmltree(&x, &Options { max_depth: 256, ..Default::default() }, &usvg::Resolvers { image_href }).map_err(|_| BAD)?;
    if t.root().children().is_empty() { Err("empty".into()) } else { Ok(t) }
}

type Kept = Vec<(PathBuf, u64, Arc<Tree>)>;
static KEPT: Mutex<Kept> = Mutex::new(vec![]);

/// The drawing in this file. The last few are kept.
pub fn open(path: &Path) -> Result<Arc<Tree>, String> {
    let stamp = crate::store::changed(path);
    if let Some(k) = KEPT.lock().unwrap().iter().find(|k| k.0 == path && k.1 == stamp) {
        return Ok(k.2.clone());
    }
    if std::fs::metadata(path).map_err(|e| e.to_string())?.len() > MOST_BYTES {
        return Err("too_big".into());
    }
    let t = Arc::new(parse(&text(&std::fs::read(path).map_err(|e| e.to_string())?)?)?);
    let mut k = KEPT.lock().unwrap();
    k.retain(|k| k.0 != path);
    k.insert(0, (path.into(), stamp, t.clone()));
    k.truncate(4);
    Ok(t)
}

/// A piece is named by the way to it: the third part of the first group is "0/2". Gives it and where its group stands.
fn find<'a>(t: &'a Tree, piece: &str) -> Option<(&'a Node, sk::Transform)> {
    let mut g = t.root();
    let mut found = None;
    for n in piece.split('/') {
        let node = g.children().get(n.parse::<usize>().ok()?)?;
        found = Some((node, g.abs_transform()));
        if let Node::Group(n) = node {
            g = n;
        }
    }
    found
}

/// Where a piece lies in the drawing: left, top, right, bottom in its own units.
pub fn place(t: &Tree, piece: &str) -> Option<[f32; 4]> {
    if piece.is_empty() {
        return Some([0.0, 0.0, t.size().width(), t.size().height()]);
    }
    let b = find(t, piece)?.0.abs_layer_bounding_box()?;
    Some([b.left(), b.top(), b.right(), b.bottom()])
}

/// The drawing, or one piece of it, filling a picture of this size. `cut`: only this part of it, 0..1.
pub fn draw(t: &Tree, piece: &str, w: u32, h: u32, cut: [f32; 4]) -> Option<Pic> {
    let mut m = sk::Pixmap::new(w, h)?;
    let b = place(t, piece)?;
    let (bw, bh) = (b[2] - b[0], b[3] - b[1]);
    let b = [b[0] + cut[0] * bw, b[1] + cut[1] * bh, b[0] + cut[2] * bw, b[1] + cut[3] * bh];
    let k = sk::Transform::from_scale(w as f32 / (b[2] - b[0]).max(1e-6), h as f32 / (b[3] - b[1]).max(1e-6));
    if piece.is_empty() {
        resvg::render(t, k.pre_translate(-b[0], -b[1]), &mut m.as_mut());
    } else {
        let (node, up) = find(t, piece)?;
        // the renderer moves a piece to its own corner by itself
        let own = node.abs_layer_bounding_box()?;
        resvg::render_node(node, k.pre_translate(-b[0], -b[1]).pre_concat(up).pre_translate(own.x(), own.y()), &mut m.as_mut())?;
    }
    Some(Pic { w, h, px: m.take() })
}

/// What can be told of a group is told by its parts alone.
fn open_group(g: &Group) -> bool {
    g.clip_path().is_none() && g.mask().is_none() && g.filters().is_empty() && g.blend_mode() == usvg::BlendMode::Normal
}

/// A name that somebody gave it, not one that a program counted up.
fn named(id: &str) -> Option<String> {
    let n = id.trim_matches(['_', '-', ' ']);
    let word = n.trim_end_matches(|c: char| c.is_ascii_digit() || matches!(c, '-' | '_' | '.'));
    let dull =
        ["path", "g", "rect", "circle", "ellipse", "polygon", "polyline", "line", "use", "svg", "image", "group", "vector", "shape", "clip", "mask", "text", "tspan", ""];
    if dull.contains(&word.to_ascii_lowercase().as_str()) {
        return None;
    }
    Some(n.replace("_x20_", " ").replace(['_', '-'], " ").chars().take(40).collect())
}

/// The pieces of this drawing (or of one piece of it) as layers, from the back to the front, with their boxes in the drawing's units.
/// What is a plain shape becomes one; everything else stays a piece of the file `src`. Nothing comes back when there is only one thing in it.
pub fn apart(t: &Tree, piece: &str, src: &str, word: &str) -> Result<Vec<(Layer, [f32; 4])>, String> {
    let (mut g, mut way, mut o) = match piece {
        "" => (t.root(), String::new(), 1.0),
        p => match find(t, p) {
            Some((Node::Group(g), _)) if open_group(g) => (&**g, format!("{p}/"), g.opacity().get()),
            Some((n, _)) => return Ok(shape(n).map(|(l, b)| vec![(Layer { name: named(n.id()).unwrap_or_else(|| word.into()), ..l }, b)]).unwrap_or_default()),
            None => return Err(BAD.into()),
        },
    };
    // groups that hold nothing but one more group
    while let [Node::Group(n)] = g.children() {
        if !open_group(n) {
            break;
        }
        (g, way, o) = (n, format!("{way}0/"), o * n.opacity().get());
    }
    if g.children().len() > MOST {
        return Err("too_many_parts".into());
    }
    let mut out = vec![];
    for (i, n) in g.children().iter().enumerate() {
        let name = named(n.id()).unwrap_or_else(|| format!("{word} {}", i + 1));
        let (mut l, b) = match shape(n) {
            Some(s) => s,
            None => {
                let Some(b) = n.abs_layer_bounding_box() else { continue };
                let mut l = Layer::new(0, "svg", "", 0.0, 0.0, 1.0, 1.0);
                (l.src, l.d) = (src.into(), format!("{way}{i}"));
                (l, [b.left(), b.top(), b.right(), b.bottom()])
            }
        };
        l.name = name;
        l.o = o;
        out.push((l, b));
    }
    if out.len() < 2 && !out.iter().any(|(l, _)| l.kind == "shape") {
        return Ok(vec![]);
    }
    Ok(out)
}

fn ink(c: usvg::Color, o: f32) -> Ink {
    Ink(c.red, c.green, c.blue, (o * 255.0).round() as u8)
}

/// How a fade of the drawing looks across the box `b`: both colours, the direction, and whether it is round.
fn fade(p: &Paint, o: f32, b: [f32; 4], up: sk::Transform) -> Option<(Ink, Ink, f32, bool)> {
    let two = |g: &usvg::BaseGradient| {
        let [a, z] = g.stops() else { return None };
        Some((ink(a.color(), a.opacity().get() * o), ink(z.color(), z.opacity().get() * o), a.offset().get(), z.offset().get()))
    };
    let (w, h) = (b[2] - b[0], b[3] - b[1]);
    let (cx, cy) = ((b[0] + b[2]) / 2.0, (b[1] + b[3]) / 2.0);
    match p {
        Paint::Color(c) => Some((ink(*c, o), Ink::CLEAR, 0.0, false)),
        Paint::LinearGradient(g) => {
            let (a, z, from, to) = two(g)?;
            let mut q = [sk::Point::from_xy(g.x1(), g.y1()), sk::Point::from_xy(g.x2(), g.y2())];
            up.pre_concat(g.transform()).map_points(&mut q);
            let (dx, dy) = (q[1].x - q[0].x, q[1].y - q[0].y);
            let all = dx * dx + dy * dy;
            if all < 1e-9 {
                return None;
            }
            // our own goes from edge to edge: this one has to do nearly the same
            let ga = (-dx).atan2(dy);
            let (s, c) = ga.sin_cos();
            let half = (w * s.abs() + h * c.abs()) / 2.0;
            let at = |x: f32, y: f32| (((x - q[0].x) * dx + (y - q[0].y) * dy) / all - from) / (to - from).max(1e-6);
            let (t0, t1) = (at(cx + s * half, cy - c * half), at(cx - s * half, cy + c * half));
            if t0 < -0.12 || t1 > 1.12 {
                return None;
            }
            Some((a.mix(z, t0.clamp(0.0, 1.0)), a.mix(z, t1.clamp(0.0, 1.0)), ga.to_degrees(), false))
        }
        Paint::RadialGradient(g) => {
            let (a, z, from, to) = two(g)?;
            let mut q = [sk::Point::from_xy(g.cx(), g.cy()), sk::Point::from_xy(g.cx() + g.r().get(), g.cy()), sk::Point::from_xy(g.cx(), g.cy() + g.r().get())];
            up.pre_concat(g.transform()).map_points(&mut q);
            let r = w.max(h) / 2.0;
            let near = |a: f32, b: f32| (a - b).abs() < r * 0.12;
            let even = near((q[1].x - q[0].x).hypot(q[1].y - q[0].y), r) && near((q[2].x - q[0].x).hypot(q[2].y - q[0].y), r);
            if !even || !near(q[0].x, cx) || !near(q[0].y, cy) || from > 0.02 || to < 0.98 {
                return None;
            }
            Some((a, z, 0.0, true))
        }
        Paint::Pattern(_) => None,
    }
}

/// A simple path as a shape of ours, with its box.
fn shape(n: &Node) -> Option<(Layer, [f32; 4])> {
    let mut o = 1.0;
    let mut n = n;
    while let Node::Group(g) = n {
        let [one] = g.children() else { return None };
        if !open_group(g) {
            return None;
        }
        o *= g.opacity().get();
        n = one;
    }
    let Node::Path(p) = n else { return None };
    let up = p.abs_transform();
    let d = p.data().clone().transform(up)?;
    let b = d.compute_tight_bounds()?;
    // a line that goes straight across has no height: it gets a little
    let (w, h) = (b.width().max(0.01), b.height().max(0.01));
    let b = [b.left(), b.top(), b.left() + w, b.top() + h];
    let mut l = Layer::new(0, "shape", "", 0.0, 0.0, w, h);
    l.shape = "path".into();
    l.d = outline(&d, b)?;
    if let Some(f) = p.fill() {
        (l.fill, l.fill2, l.ga, l.round_fade) = fade(f.paint(), f.opacity().get() * o, b, up)?;
        l.wind = f.rule() == usvg::FillRule::NonZero;
    }
    if let Some(s) = p.stroke() {
        let Paint::Color(c) = s.paint() else { return None };
        // stretched unevenly, a line would be thicker on one side
        let (kx, ky) = (up.sx.hypot(up.ky), up.kx.hypot(up.sy));
        if (kx - ky).abs() > 0.02 * kx.max(ky) {
            return None;
        }
        l.lw = s.width().get() * (kx + ky) / 2.0;
        l.line = ink(*c, s.opacity().get() * o);
        match s.dasharray() {
            Some([a, b]) if s.width().get() > 0.0 => l.dash = vec![a / s.width().get(), (b / s.width().get() - 1.0).max(0.0)],
            Some(_) => return None,
            None => {}
        }
    }
    (l.fill.3 > 0 || l.fill2.3 > 0 || (l.lw > 0.0 && l.line.3 > 0)).then_some((l, b))
}

/// An outline as it is written in a design: 0..1 across its box.
pub fn outline(p: &sk::Path, b: [f32; 4]) -> Option<String> {
    let mut o = String::new();
    let (w, h) = (b[2] - b[0], b[3] - b[1]);
    let mut put = |c: char, q: &[sk::Point]| {
        o.push(c);
        for (i, q) in q.iter().enumerate() {
            let f = |v: f32| ((v * 1e5).round() / 1e5) + 0.0;
            let _ = write!(o, "{}{} {}", if i > 0 { " " } else { "" }, f((q.x - b[0]) / w), f((q.y - b[1]) / h));
        }
    };
    for s in p.segments() {
        match s {
            sk::PathSegment::MoveTo(a) => put('M', &[a]),
            sk::PathSegment::LineTo(a) => put('L', &[a]),
            sk::PathSegment::QuadTo(a, b) => put('Q', &[a, b]),
            sk::PathSegment::CubicTo(a, b, c) => put('C', &[a, b, c]),
            sk::PathSegment::Close => put('Z', &[]),
        }
    }
    (o.len() < 400_000).then_some(o)
}

#[cfg(test)]
mod tests {
    use super::*;

    const CAT: &str = r##"<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 100 50" width="200" height="100">
      <defs><linearGradient id="g" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ff0000"/><stop offset="1" stop-color="#0000ff"/></linearGradient>
      <clipPath id="c"><rect x="60" y="10" width="10" height="10"/></clipPath></defs>
      <g transform="translate(10 0)"><g id="everything">
        <rect id="sky" x="-10" y="0" width="100" height="50" fill="url(#g)"/>
        <g id="left_ear" opacity="0.5" transform="scale(2)"><path d="M5 5h10v10H5z" fill="#00ff00" stroke="#000" stroke-width="1"/></g>
        <g id="g12"><circle cx="40" cy="20" r="5"/><circle cx="50" cy="20" r="5"/></g>
        <g clip-path="url(#c)"><rect x="50" y="0" width="40" height="40" fill="#ff0"/></g>
        <path id="path77" d="M0 0H20V20H0zM5 5H15V15H5z" fill-rule="nonzero"/>
        <image x="0" y="0" width="10" height="10" xlink:href="/etc/hostname"/>
      </g></g></svg>"##;

    const ALL: [f32; 4] = [0.0, 0.0, 1.0, 1.0];

    #[test]
    fn draws_and_comes_apart() {
        let t = parse(CAT).unwrap();
        assert_eq!((t.size().width(), t.size().height()), (200.0, 100.0));
        let p = draw(&t, "", 100, 50, ALL).unwrap();
        let at = |p: &Pic, x: u32, y: u32| p.px[((y * p.w + x) * 4) as usize..][..4].to_vec();
        assert!(at(&p, 95, 1)[0] > 240 && at(&p, 95, 48)[2] > 240, "{:?}", at(&p, 95, 1));
        let v = apart(&t, "", "s1.svg", "Part").unwrap();
        let names: Vec<_> = v.iter().map(|(l, _)| (l.name.as_str(), l.kind.as_str())).collect();
        assert_eq!(names, [("sky", "shape"), ("left ear", "shape"), ("Part 3", "svg"), ("Part 4", "svg"), ("Part 5", "shape")]);
        let (sky, b) = &v[0];
        assert_eq!((sky.fill, sky.fill2, sky.ga.round(), *b), (Ink::rgb(0xff0000), Ink::rgb(0x0000ff), 0.0, [0.0, 0.0, 200.0, 100.0]));
        let (ear, b) = &v[1];
        assert_eq!((ear.fill, ear.lw, ear.line, *b), (Ink(0, 255, 0, 128), 4.0, Ink(0, 0, 0, 128), [40.0, 20.0, 80.0, 60.0]));
        assert!(v[4].0.wind && v[4].0.d.starts_with("M0 0"));
        // a piece looks the same alone as it did in the whole
        let (two, b) = &v[2];
        let q = draw(&t, &two.d, (b[2] - b[0]).round() as u32, (b[3] - b[1]).round() as u32, ALL).unwrap();
        assert!(at(&q, 10, 10)[3] == 255 && at(&q, 30, 10)[3] == 255 && at(&q, 0, 0)[3] < 30, "{b:?}");
        assert_eq!(*b, [90.0, 30.0, 130.0, 50.0]);
        let (cut, b) = &v[3];
        assert_eq!((draw(&t, &cut.d, 20, 20, ALL).map(|p| at(&p, 10, 10)), b[0]), (Some(vec![255, 255, 0, 255]), 140.0));
        // the group of two circles comes apart once more, a clipped one does not
        let w = apart(&t, &two.d, "s1.svg", "Part").unwrap();
        assert_eq!(w.iter().map(|(l, _)| l.kind.as_str()).collect::<Vec<_>>(), ["shape", "shape"]);
        assert!(apart(&t, &cut.d, "s1.svg", "Part").unwrap().is_empty());
    }

    #[test]
    fn broken_or_packed() {
        assert!(parse("<svg").is_err() && parse("<svg xmlns=\"http://www.w3.org/2000/svg\"/>").is_err());
        let mut z = flate2::write::GzEncoder::new(vec![], flate2::Compression::fast());
        std::io::Write::write_all(&mut z, CAT.as_bytes()).unwrap();
        assert_eq!(text(&z.finish().unwrap()).unwrap(), CAT);
        assert!(!has_words(CAT) && has_words("<svg><text x='1'>a</text></svg>"));
        assert_eq!((named("path-12_3"), named("_x31_"), named("Left_Arm-2")), (None, Some("x31".into()), Some("Left Arm 2".into())));
    }
}
