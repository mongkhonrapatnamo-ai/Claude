//! Letters: our own fonts, the user's, and how a line of words becomes an outline.

use skrifa::{
    FontRef, GlyphId, MetadataProvider,
    instance::{LocationRef, Size},
    outline::DrawSettings,
};
use std::{
    collections::HashMap,
    path::PathBuf,
    sync::{Arc, Mutex, RwLock},
};
use tiny_skia as sk;

pub struct Type<'a> {
    pub font: &'a str,
    pub weight: u16,
    pub size: f32,
    pub space: f32,
    pub lead: f32,
    pub align: &'a str,
}
impl Type<'_> {
    pub fn plain(size: f32, weight: u16) -> Type<'static> {
        Type { font: "", weight, size, space: 0.0, lead: 1.0, align: "" }
    }
}

struct Own {
    name: &'static str,
    cuts: &'static [(u16, &'static [u8])],
}
macro_rules! font { ($name:literal, $($w:literal $f:literal),+) => { Own { name: $name, cuts: &[$(($w, include_bytes!(concat!(env!("OUT_DIR"), "/", $f, ".z")))),+] } } }

/// The first one is the app's own; the others are for the user's designs. Those without Thai letters borrow them from the first.
static OWN: &[Own] = &[
    font!("Anuphan", 400 "Anuphan-400", 500 "Anuphan-500", 600 "Anuphan-600", 700 "Anuphan-700"),
    font!("Kanit", 300 "Kanit-Light", 600 "Kanit-SemiBold"),
    font!("Trirong", 400 "Trirong-Regular", 700 "Trirong-Bold"),
    font!("Mali", 500 "Mali-Medium"),
    font!("Itim", 400 "Itim-Regular"),
    font!("Chonburi", 400 "Chonburi-Regular"),
    font!("Pattaya", 400 "Pattaya-Regular"),
    font!("Bebas Neue", 400 "BebasNeue-Regular"),
    font!("Abril Fatface", 400 "AbrilFatface-Regular"),
    font!("Space Mono", 400 "SpaceMono-Regular"),
    font!("Pacifico", 400 "Pacifico-Regular"),
];

/// The font files lie packed in the app.
fn unpack(z: &[u8]) -> Vec<u8> {
    let mut v = vec![];
    let _ = std::io::Read::read_to_end(&mut flate2::read::ZlibDecoder::new(z), &mut v);
    v
}

pub struct Face {
    shape: harfrust::Font,
    data: Arc<Vec<u8>>,
}
impl Face {
    fn new(data: Vec<u8>) -> Option<Face> {
        let data = Arc::new(data);
        FontRef::new(&data).ok().filter(|f| f.metrics(Size::unscaled(), LocationRef::default()).units_per_em > 0)?;
        let shape = harfrust::Font::new(harfrust::font::Blob::from(data.clone() as Arc<dyn AsRef<[u8]> + Send + Sync>), 0)?;
        Some(Face { shape, data })
    }
    fn font(&self) -> FontRef<'_> {
        FontRef::new(&self.data).expect("checked when it was opened")
    }
    fn has(&self, c: char) -> bool {
        c.is_whitespace() || c.is_control() || c == '\u{200b}' || self.font().charmap().map(c).is_some()
    }
}

static USER: RwLock<Option<PathBuf>> = RwLock::new(None);
static OPEN: Mutex<Option<HashMap<(String, u16), Arc<Face>>>> = Mutex::new(None);

/// The app's own font as a file.
pub fn own(weight: u16) -> Vec<u8> {
    OWN[0].cuts.iter().find(|c| c.0 == weight).map(|c| unpack(c.1)).unwrap_or_default()
}

/// Where the user's own fonts lie.
pub fn folder(p: PathBuf) {
    *USER.write().unwrap_or_else(|e| e.into_inner()) = Some(p);
}

/// Every font that can be chosen: ours, then the user's.
pub fn names() -> Vec<String> {
    let mut v: Vec<String> = OWN.iter().map(|o| o.name.to_string()).collect();
    if let Some(d) = &*USER.read().unwrap_or_else(|e| e.into_inner()) {
        let mut u: Vec<String> = std::fs::read_dir(d).into_iter().flatten().flatten().filter_map(|f| f.path().file_stem()?.to_str().map(String::from)).collect();
        u.sort();
        v.extend(u);
    }
    v
}
/// The weights a font really has.
pub fn weights(name: &str) -> Vec<u16> {
    OWN.iter().find(|o| o.name == name || name.is_empty() && o.name == OWN[0].name).map_or(vec![400], |o| o.cuts.iter().map(|c| c.0).collect())
}

/// Takes a font file of the user's into the app. Gives its name.
pub fn add(bytes: Vec<u8>, name: &str) -> Result<String, String> {
    let dir = USER.read().unwrap_or_else(|e| e.into_inner()).clone().ok_or("no folder")?;
    let own = Face::new(bytes.clone()).ok_or("not a font")?;
    let said = own.font().localized_strings(skrifa::string::StringId::FULL_NAME).english_or_first().map(|s| s.chars().collect::<String>()).unwrap_or_default();
    let mut n: String = (if said.trim().is_empty() { name } else { &said }).chars().filter(|c| c.is_alphanumeric() || matches!(c, ' ' | '-' | '_')).take(40).collect();
    n = n.trim().to_string();
    if n.is_empty() {
        n = "Font".into();
    }
    if OWN.iter().any(|o| o.name == n) {
        n += " 2";
    }
    std::fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
    std::fs::write(dir.join(format!("{n}.ttf")), bytes).map_err(|e| e.to_string())?;
    if let Some(o) = &mut *OPEN.lock().unwrap_or_else(|e| e.into_inner()) {
        o.retain(|k, _| k.0 != n);
    }
    Ok(n)
}

fn face(name: &str, weight: u16) -> Arc<Face> {
    let mut open = OPEN.lock().unwrap_or_else(|e| e.into_inner());
    let open = open.get_or_insert_with(HashMap::new);
    if let Some(f) = open.get(&(name.to_string(), weight)) {
        return f.clone();
    }
    let nearest = |o: &Own| o.cuts.iter().min_by_key(|c| (c.0 as i32 - weight as i32).abs()).and_then(|c| Face::new(unpack(c.1)));
    let made = OWN
        .iter()
        .find(|o| o.name == name)
        .and_then(nearest)
        .or_else(|| {
            if name.is_empty() || name.contains(['/', '\\']) || name.starts_with('.') {
                return None;
            }
            let d = USER.read().unwrap_or_else(|e| e.into_inner()).clone()?;
            Face::new(std::fs::read(d.join(format!("{name}.ttf"))).ok()?)
        })
        .or_else(|| nearest(&OWN[0]))
        .expect("our own font");
    let made = Arc::new(made);
    open.insert((name.to_string(), weight), made.clone());
    made
}

struct Pen {
    b: sk::PathBuilder,
    k: f32,
    x: f32,
    y: f32,
}
impl skrifa::outline::OutlinePen for Pen {
    fn move_to(&mut self, x: f32, y: f32) {
        self.b.move_to(self.x + x * self.k, self.y - y * self.k);
    }
    fn line_to(&mut self, x: f32, y: f32) {
        self.b.line_to(self.x + x * self.k, self.y - y * self.k);
    }
    fn quad_to(&mut self, a: f32, b: f32, x: f32, y: f32) {
        self.b.quad_to(self.x + a * self.k, self.y - b * self.k, self.x + x * self.k, self.y - y * self.k);
    }
    fn curve_to(&mut self, a: f32, b: f32, c: f32, d: f32, x: f32, y: f32) {
        self.b.cubic_to(self.x + a * self.k, self.y - b * self.k, self.x + c * self.k, self.y - d * self.k, self.x + x * self.k, self.y - y * self.k);
    }
    fn close(&mut self) {
        self.b.close();
    }
}

/// One letter with its place on the line, in the units of the text's size.
struct Sign {
    face: usize,
    glyph: u32,
    x: f32,
    y: f32,
}

struct Set {
    faces: [Arc<Face>; 2],
    k: [f32; 2],
    up: f32,
    step: f32,
    space: f32,
}

impl Set {
    fn new(t: &Type) -> Set {
        let faces = [face(t.font, t.weight), face("", t.weight)];
        let size = |f: &Arc<Face>| t.size / f.font().metrics(Size::unscaled(), LocationRef::default()).units_per_em as f32;
        let k = [size(&faces[0]), size(&faces[1])];
        let m = faces[0].font().metrics(Size::unscaled(), LocationRef::default());
        let high = (m.ascent - m.descent) * k[0];
        let step = high * t.lead.clamp(0.3, 4.0);
        Set { faces, k, up: m.ascent * k[0] + (step - high) / 2.0, step, space: t.space * t.size / 100.0 }
    }

    /// Shapes one line. Gives its letters and how wide it is.
    fn line(&self, row: &str) -> (Vec<Sign>, f32) {
        let (mut out, mut x) = (vec![], 0f32);
        let mut rest = row;
        while !rest.is_empty() {
            // letters the font does not have come from our own one; marks stay with the letter they stand on
            let which = |c: char| if self.faces[0].has(c) || !self.faces[1].has(c) { 0 } else { 1 };
            let f = which(rest.chars().next().unwrap());
            let end = rest.char_indices().find(|(_, c)| which(*c) != f && !mark(*c)).map_or(rest.len(), |(i, _)| i);
            let (run, more) = rest.split_at(end);
            rest = more;
            let mut b = harfrust::Buffer::new();
            b.push_str(run);
            b.guess_segment_properties();
            let _ = harfrust::shape(&harfrust::ShaperFont::new(&self.faces[f].shape), &mut b, harfrust::ShapeOptions::new());
            for (i, p) in b.glyph_infos().iter().zip(b.glyph_positions()) {
                out.push(Sign { face: f, glyph: i.glyph_id, x: x + p.x_offset as f32 * self.k[f], y: p.y_offset as f32 * self.k[f] });
                if p.x_advance != 0 {
                    x += p.x_advance as f32 * self.k[f] + self.space;
                }
            }
        }
        (out, (x - self.space).max(0.0))
    }
}

fn mark(c: char) -> bool {
    matches!(c, '\u{0e31}' | '\u{0e34}'..='\u{0e3a}' | '\u{0e47}'..='\u{0e4e}' | '\u{0300}'..='\u{036f}' | '\u{200b}'..='\u{200d}')
}

/// The words as one outline; the first line's top is at y = 0. Lines begin, end or have their middle at x = 0. Also gives width and height.
pub fn letters(text: &str, t: &Type) -> (Option<sk::Path>, f32, f32) {
    let s = Set::new(t);
    let fonts = [s.faces[0].font(), s.faces[1].font()];
    let glyphs = [fonts[0].outline_glyphs(), fonts[1].outline_glyphs()];
    let mut pen = Pen { b: sk::PathBuilder::new(), k: 1.0, x: 0.0, y: 0.0 };
    let (mut widest, mut rows) = (0f32, 0);
    for row in text.split('\n') {
        let (signs, wide) = s.line(row);
        widest = widest.max(wide);
        let x = match t.align {
            "left" => 0.0,
            "right" => -wide,
            _ => -wide / 2.0,
        };
        let base = s.up + rows as f32 * s.step;
        for g in signs {
            pen.k = s.k[g.face];
            pen.x = x + g.x;
            pen.y = base - g.y;
            if let Some(o) = glyphs[g.face].get(GlyphId::new(g.glyph)) {
                let _ = o.draw(DrawSettings::unhinted(Size::unscaled(), LocationRef::default()), &mut pen);
            }
        }
        rows += 1;
    }
    (pen.b.finish(), widest, rows.max(1) as f32 * s.step)
}

/// How far the foot of the first line lies below its top.
pub fn foot(t: &Type) -> f32 {
    Set::new(t).up
}

/// How far the words bring a line on: with the spaces at their end.
pub fn advance(text: &str, t: &Type) -> f32 {
    // a letter behind them, so that nothing at the end is left out
    let s = Set::new(t);
    s.line(&format!("{text}|")).1 - s.line("|").1 - s.space
}

pub fn width(text: &str, t: &Type) -> f32 {
    let s = Set::new(t);
    text.split('\n').map(|r| s.line(r).1).fold(0.0, f32::max)
}

/// One line that fits into `w`; what does not fit is replaced by three dots.
pub fn cut(text: &str, t: &Type, w: f32) -> String {
    let row: String = text.replace(['\n', '\r'], " ").replace('\u{200b}', "");
    let s = Set::new(t);
    if s.line(&row).1 <= w {
        return row;
    }
    let all: Vec<char> = row.chars().collect();
    let (mut lo, mut hi) = (0, all.len());
    let make = |n: usize| {
        let mut n = n;
        while n > 0 && n < all.len() && mark(all[n]) {
            n -= 1;
        }
        format!("{}…", all[..n].iter().collect::<String>().trim_end())
    };
    while lo + 1 < hi {
        let m = (lo + hi) / 2;
        if s.line(&make(m)).1 <= w { lo = m } else { hi = m }
    }
    make(lo)
}

/// Breaks the words into lines no wider than `w`, as many as fit into `h`. Thai words are kept together where U+200B stands between them.
pub fn lines(text: &str, t: &Type, w: f32, h: f32) -> String {
    let s = Set::new(t);
    let most = ((h / s.step + 0.15) as usize).max(1);
    let mut out: Vec<String> = vec![];
    for row in text.split('\n') {
        let mut line = String::new();
        let mut word = String::new();
        let mut take = |word: &mut String, out: &mut Vec<String>| {
            if s.line(&(line.clone() + word.trim_end())).1 > w && !line.is_empty() {
                out.push(std::mem::take(&mut line));
                *word = word.trim_start().into();
            }
            // one word wider than the box: broken anywhere
            while s.line(word.trim_end()).1 > w && word.chars().count() > 1 {
                let all: Vec<char> = word.chars().collect();
                let mut n = all.len() - 1;
                while n > 1 && (mark(all[n]) || s.line(&all[..n].iter().collect::<String>()).1 > w) {
                    n -= 1;
                }
                out.push(all[..n].iter().collect());
                *word = all[n..].iter().collect();
            }
            line += word;
            word.clear();
        };
        for c in row.chars() {
            match c {
                '\u{200b}' => take(&mut word, &mut out),
                ' ' => {
                    word.push(c);
                    take(&mut word, &mut out);
                }
                _ => word.push(c),
            }
        }
        take(&mut word, &mut out);
        out.push(line);
        if out.len() > most {
            break;
        }
    }
    if out.len() > most {
        out.truncate(most);
        let l = out.pop().unwrap_or_default();
        out.push(cut(&(l.trim_end().to_string() + " …………"), t, w).replace(" …", "…"));
    }
    out.iter().map(|l| l.trim_end()).collect::<Vec<_>>().join("\n")
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn writes_with_every_font() {
        for n in names() {
            let t = Type { font: &n, weight: 400, size: 100.0, space: 0.0, lead: 1.0, align: "left" };
            let (p, w, h) = letters("17:36 ปิ่นน้ำ", &t);
            let b = p.unwrap().bounds();
            assert!(w > 200.0 && w < 900.0 && h > 80.0 && b.left() > -12.0 && b.right() < w + 12.0, "{n} {w} {h} {b:?}");
        }
    }

    #[test]
    fn fits_words_into_a_box() {
        let t = Type::plain(20.0, 500);
        let long = "The quick brown fox jumps over the lazy dog";
        let one = cut(long, &t, 150.0);
        assert!(one.ends_with('…') && width(&one, &t) <= 150.0 && width(&one, &t) > 120.0, "{one}");
        assert_eq!(cut("Hi", &t, 150.0), "Hi");
        let three = lines(long, &t, 150.0, 1000.0);
        assert!(three.lines().count() >= 3 && three.lines().all(|l| width(l, &t) <= 150.0), "{three}");
        assert_eq!(three.replace('\n', " "), long);
        let two = lines(long, &t, 150.0, 60.0);
        assert!(two.lines().count() == 2 && two.ends_with('…') && two.lines().all(|l| width(l, &t) <= 150.0), "{two}");
        assert_eq!(lines("นัด\u{200b}ประชุม\u{200b}ทีม", &t, width("นัดประชุม", &t) + 1.0, 900.0).replace('\u{200b}', ""), "นัดประชุม\nทีม");
        assert!(lines("ก", &t, 1.0, 9.0) == "ก");
    }
}
