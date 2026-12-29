//! Turns one layer into a picture: shapes, letters and brush strokes, drawn by the CPU once and kept.

use crate::doc::{Ink, Layer, Stroke};
use std::sync::OnceLock;
use tiny_skia as sk;

/// A picture with see-through parts (colours already multiplied by their opacity).
#[derive(Clone)]
pub struct Pic { pub w: u32, pub h: u32, pub px: Vec<u8> }

impl Pic {
    pub fn from_file(bytes: &[u8]) -> Result<Pic, String> {
        let mut r = image::ImageReader::new(std::io::Cursor::new(bytes)).with_guessed_format().map_err(|e| e.to_string())?;
        let mut lim = image::Limits::default(); lim.max_image_width = Some(8192); lim.max_image_height = Some(8192); lim.max_alloc = Some(300 << 20); r.limits(lim);
        let mut i = r.decode().map_err(|e| e.to_string())?.into_rgba8();
        for p in i.pixels_mut() { let a = p.0[3] as u32; if a < 255 { for c in 0..3 { p.0[c] = ((p.0[c] as u32 * a + 127) / 255) as u8; } } }
        Ok(Pic { w: i.width(), h: i.height(), px: i.into_raw() })
    }

    /// Smaller copy, averaged so thin lines stay calm.
    pub fn shrink(self, max_w: u32, max_h: u32) -> Pic {
        let f = (max_w as f32 / self.w as f32).min(max_h as f32 / self.h as f32);
        if f >= 0.75 { return self; }
        let (w, h) = (((self.w as f32 * f).round() as u32).max(1), ((self.h as f32 * f).round() as u32).max(1));
        let src = image::RgbaImage::from_raw(self.w, self.h, self.px).expect("size");
        let out = image::imageops::resize(&src, w, h, image::imageops::FilterType::Triangle);
        Pic { w, h, px: out.into_raw() }
    }
}

struct Face { shape: harfrust::Font, data: &'static [u8] }

fn face(weight: u16) -> &'static Face {
    static F: [OnceLock<Face>; 4] = [const { OnceLock::new() }; 4];
    const D: [&[u8]; 4] = [include_bytes!("../../../shell/src/main/assets/font/Anuphan-400.ttf"), include_bytes!("../../../shell/src/main/assets/font/Anuphan-500.ttf"),
        include_bytes!("../../../shell/src/main/assets/font/Anuphan-600.ttf"), include_bytes!("../../../shell/src/main/assets/font/Anuphan-700.ttf")];
    let i = match weight { 0..450 => 0, 450..550 => 1, 550..650 => 2, _ => 3 };
    F[i].get_or_init(|| Face { shape: harfrust::Font::new(harfrust::font::Blob::from(std::sync::Arc::new(D[i]) as std::sync::Arc<dyn AsRef<[u8]> + Send + Sync>), 0).expect("font"), data: D[i] })
}

pub const FONTS: [&str; 4] = ["Anuphan-400", "Anuphan-500", "Anuphan-600", "Anuphan-700"];

struct Pen { b: sk::PathBuilder, k: f32, x: f32, y: f32 }
impl skrifa::outline::OutlinePen for Pen {
    fn move_to(&mut self, x: f32, y: f32) { self.b.move_to(self.x + x * self.k, self.y - y * self.k); }
    fn line_to(&mut self, x: f32, y: f32) { self.b.line_to(self.x + x * self.k, self.y - y * self.k); }
    fn quad_to(&mut self, a: f32, b: f32, x: f32, y: f32) { self.b.quad_to(self.x + a * self.k, self.y - b * self.k, self.x + x * self.k, self.y - y * self.k); }
    fn curve_to(&mut self, a: f32, b: f32, c: f32, d: f32, x: f32, y: f32) {
        self.b.cubic_to(self.x + a * self.k, self.y - b * self.k, self.x + c * self.k, self.y - d * self.k, self.x + x * self.k, self.y - y * self.k);
    }
    fn close(&mut self) { self.b.close(); }
}

/// The letters as one outline, every line centred on x = 0, first line's top at y = 0. Also gives width and height.
pub fn letters(text: &str, size: f32, weight: u16) -> (Option<sk::Path>, f32, f32) {
    use skrifa::{instance::{LocationRef, Size}, outline::DrawSettings, FontRef, GlyphId, MetadataProvider};
    let f = face(weight);
    let font = FontRef::new(f.data).expect("font");
    let m = font.metrics(Size::unscaled(), LocationRef::default());
    let k = size / m.units_per_em as f32;
    let (up, down) = (m.ascent * k, -m.descent * k);
    let step = up + down;
    let glyphs = font.outline_glyphs();
    let mut pen = Pen { b: sk::PathBuilder::new(), k, x: 0.0, y: up };
    let (mut widest, mut rows) = (0f32, 0);
    for row in text.split('\n') {
        let mut out = harfrust::Buffer::new();
        out.push_str(row); out.guess_segment_properties();
        let _ = harfrust::shape(&harfrust::ShaperFont::new(&f.shape), &mut out, harfrust::ShapeOptions::new());
        let wide: i32 = out.glyph_positions().iter().map(|p| p.x_advance).sum();
        let wide = wide as f32 * k; widest = widest.max(wide);
        let mut x = -wide / 2.0;
        let base = up + rows as f32 * step;
        for (i, p) in out.glyph_infos().iter().zip(out.glyph_positions()) {
            pen.x = x + p.x_offset as f32 * k; pen.y = base - p.y_offset as f32 * k;
            if let Some(g) = glyphs.get(GlyphId::new(i.glyph_id)) { let _ = g.draw(DrawSettings::unhinted(Size::unscaled(), LocationRef::default()), &mut pen); }
            x += p.x_advance as f32 * k;
        }
        rows += 1;
    }
    (pen.b.finish(), widest, rows.max(1) as f32 * step)
}

/// Natural size of a text layer, in page units.
pub fn text_size(text: &str, size: f32, weight: u16) -> (f32, f32) { let (_, w, h) = letters(text, size, weight); (w.max(size * 0.3), h) }

fn paint(c: Ink) -> sk::Paint<'static> { let mut p = sk::Paint::default(); p.set_color_rgba8(c.0, c.1, c.2, c.3); p.anti_alias = true; p }

pub fn star(w: f32, h: f32) -> Option<sk::Path> {
    let mut b = sk::PathBuilder::new();
    for i in 0..10 {
        let a = std::f32::consts::PI * (i as f32 / 5.0 - 0.5); let r = if i % 2 == 0 { 0.5 } else { 0.225 };
        let (x, y) = (w * (0.5 + a.cos() * r), h * (0.5 + a.sin() * r));
        if i == 0 { b.move_to(x, y) } else { b.line_to(x, y) }
    }
    b.close(); b.finish()
}

fn shape_path(l: &Layer) -> Option<sk::Path> {
    match l.shape.as_str() {
        "oval" => sk::PathBuilder::from_oval(sk::Rect::from_xywh(0.0, 0.0, l.w, l.h)?),
        "star" => star(l.w, l.h),
        _ => {
            let r = l.round.min(l.w / 2.0).min(l.h / 2.0).max(0.0); let (w, h, k) = (l.w, l.h, r * 0.447_715_25);
            let mut b = sk::PathBuilder::new();
            b.move_to(r, 0.0); b.line_to(w - r, 0.0); b.cubic_to(w - k, 0.0, w, k, w, r); b.line_to(w, h - r); b.cubic_to(w, h - k, w - k, h, w - r, h);
            b.line_to(r, h); b.cubic_to(k, h, 0.0, h - k, 0.0, h - r); b.line_to(0.0, r); b.cubic_to(0.0, k, k, 0.0, r, 0.0); b.close(); b.finish()
        }
    }
}

/// A brush line through all points, rounded between them.
pub fn stroke_path(p: &[f32]) -> Option<sk::Path> {
    if p.len() < 2 { return None; }
    let mut b = sk::PathBuilder::new();
    b.move_to(p[0], p[1]);
    if p.len() < 6 { let e = &p[p.len() - 2..]; b.line_to(e[0] + if p.len() == 2 { 0.01 } else { 0.0 }, e[1]); return b.finish(); }
    for i in (2..p.len() - 3).step_by(2) { b.quad_to(p[i], p[i + 1], (p[i] + p[i + 2]) / 2.0, (p[i + 1] + p[i + 3]) / 2.0); }
    b.line_to(p[p.len() - 2], p[p.len() - 1]); b.finish()
}

pub fn draw_stroke(to: &mut sk::PixmapMut, s: &Stroke, t: sk::Transform) {
    let Some(path) = stroke_path(&s.p) else { return };
    let mut p = paint(s.c);
    if s.e { p.set_color_rgba8(0, 0, 0, 255); p.blend_mode = sk::BlendMode::DestinationOut; }
    let st = sk::Stroke { width: s.w, line_cap: sk::LineCap::Round, line_join: sk::LineJoin::Round, ..Default::default() };
    to.stroke_path(&path, &p, &st, t, None);
}

/// Draws a layer `scale` times its natural size with a clear edge around it, wide enough for an outline. Gives the picture and the edge in pixels.
pub fn layer(l: &Layer, text: &str, scale: f32) -> Option<(Pic, u32)> {
    let pad = 2 + if l.kind == "shape" && l.shape != "line" && l.line.3 > 0 { (l.lw / 2.0 * scale).ceil() as u32 } else { 0 };
    let (w, h) = ((l.w * scale).ceil() as u32 + pad * 2, (l.h * scale).ceil() as u32 + pad * 2);
    if w == 0 || h == 0 || w > 8192 || h > 8192 { return None; }
    let mut m = sk::Pixmap::new(w, h)?;
    let t = sk::Transform::from_row(scale, 0.0, 0.0, scale, pad as f32, pad as f32);
    match l.kind.as_str() {
        "shape" => {
            if l.shape == "line" {
                let mut b = sk::PathBuilder::new(); let r = l.h / 2.0; b.move_to(r, r); b.line_to((l.w - r).max(r + 0.01), r);
                let s = sk::Stroke { width: l.h, line_cap: sk::LineCap::Round, ..Default::default() };
                m.stroke_path(&b.finish()?, &paint(l.fill), &s, t, None);
            } else {
                let p = shape_path(l)?;
                if l.fill.3 > 0 { m.fill_path(&p, &paint(l.fill), sk::FillRule::Winding, t, None); }
                if l.lw > 0.0 && l.line.3 > 0 { m.stroke_path(&p, &paint(l.line), &sk::Stroke { width: l.lw, line_join: sk::LineJoin::Round, ..Default::default() }, t, None); }
            }
        }
        "text" => {
            let (p, _, th) = letters(text, l.size, l.weight);
            if let Some(p) = p { m.fill_path(&p, &paint(l.fill), sk::FillRule::Winding, t.pre_translate(l.w / 2.0, (l.h - th) / 2.0), None); }
        }
        "draw" => for s in &l.strokes { draw_stroke(&mut m.as_mut(), s, t); },
        _ => return None,
    }
    Some((Pic { w, h, px: m.take() }, pad))
}

/// The words of a live text layer for a given local time.
pub fn live_text(pattern: &str, now: &[i32; 6]) -> String {
    const DAY: [&str; 7] = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    const MON: [&str; 12] = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    let [_, mo, d, wd, h, mi] = *now;
    let (mo, wd) = ((mo - 1).clamp(0, 11) as usize, wd.clamp(0, 6) as usize);
    match pattern { "HH:mm" => format!("{h:02}:{mi:02}"), "HH" => format!("{h:02}"), "mm" => format!("{mi:02}"), "EEEE" => DAY[wd].into(),
        "d MMMM" => format!("{d} {}", MON[mo]), "EEE d MMM" => format!("{} {d} {}", &DAY[wd][..3], &MON[mo][..3]), p => p.into() }
}
