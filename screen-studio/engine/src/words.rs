//! Every word of the app in English and Thai, and its icons. Thai has no spaces between words: invisible marks (U+200B) in ready.tsv say where a line may end (tools/Breaks.java puts them there).

use std::{collections::HashMap, sync::LazyLock};

static WORDS: LazyLock<HashMap<&'static str, [&'static str; 2]>> = LazyLock::new(|| {
    let row = |l: &'static str| {
        let mut p = l.split('\t');
        Some((p.next()?, [p.next()?, p.next()?]))
    };
    include_str!("../words/ready.tsv").lines().filter_map(row).collect()
});

pub fn get(k: &str, thai: bool) -> &str {
    let w = WORDS.get(k);
    debug_assert!(w.is_some() || k.is_empty() || !k.bytes().all(|b| b.is_ascii_lowercase() || b == b'_'), "no word for {k}");
    w.map_or(k, |w| w[thai as usize])
}
/// In the chosen language and without the marks, for places that break lines by themselves.
pub fn plain(k: &str) -> String {
    get(k, crate::state::thai()).replace('\u{200b}', "")
}
static GLYPHS: LazyLock<HashMap<&'static str, &'static str>> = LazyLock::new(|| include_str!("../words/glyphs.tsv").lines().filter_map(|l| l.split_once('\t')).collect());
/// The outline of one of the line drawings for apps and widgets, on a sheet of 24 × 24.
pub fn glyph(k: &str) -> Option<&'static str> {
    GLYPHS.get(k).copied()
}
/// All of them in the order of the list.
pub fn glyphs() -> impl Iterator<Item = &'static str> {
    include_str!("../words/glyphs.tsv").lines().filter_map(|l| Some(l.split_once('\t')?.0))
}
/// Which drawing fits an app, going by the name of its package.
pub fn glyph_for(pkg: &str) -> Option<&'static str> {
    static ALL: LazyLock<Vec<(&'static str, &'static str)>> = LazyLock::new(|| include_str!("../words/apps.tsv").lines().filter_map(|l| l.split_once('\t')).collect());
    let p = pkg.to_ascii_lowercase();
    ALL.iter().find(|(k, _)| p.contains(k)).map(|a| a.1)
}

/// Name and outline of every icon, on a sheet of 24 × 24.
pub fn icons() -> impl Iterator<Item = (&'static str, &'static str)> {
    include_str!("../words/icons.tsv").lines().filter_map(|l| l.split_once('\t'))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn all_words_are_marked() {
        // after a change in words.tsv: java tools/Breaks.java engine/words/words.tsv engine/words/ready.tsv
        let a = include_str!("../words/words.tsv").trim();
        assert_eq!(a, include_str!("../words/ready.tsv").replace('\u{200b}', "").trim());
        assert_eq!(a.lines().count(), WORDS.len());
    }

    #[test]
    fn every_app_has_a_drawing() {
        for g in glyphs() {
            assert!(crate::raster::path_data(glyph(g).unwrap(), 1.0, 1.0).is_some_and(|p| p.bounds().left() >= 1.5 && p.bounds().right() <= 22.5 && p.bounds().top() >= 1.5 && p.bounds().bottom() <= 22.5), "{g}");
        }
        for l in include_str!("../words/apps.tsv").lines() {
            assert!(glyph(l.split_once('\t').unwrap().1).is_some(), "{l}");
        }
        for (p, g) in [("jp.naver.line.android", "chat"), ("com.google.android.apps.youtube.music", "note"), ("com.instagram.android", "camera"), ("com.scb.phone", "bank"), ("com.sec.android.gallery3d", "photo"), ("app.mewander.cat", "paw")] {
            assert_eq!(glyph_for(p), Some(g), "{p}");
        }
        assert_eq!(glyph_for("com.example.zzz"), None);
    }

    #[test]
    fn every_word_and_icon_exists() {
        let mut missing = vec![];
        let icons: std::collections::HashSet<_> = icons().map(|i| i.0).collect();
        let all = ["/src", "/src/edit"].map(|d| std::fs::read_dir(format!("{}{d}", env!("CARGO_MANIFEST_DIR"))).unwrap().flatten());
        for f in all.into_iter().flatten().filter(|f| f.path().is_file()) {
            let s = std::fs::read_to_string(f.path()).unwrap();
            for (call, icon) in [(".w(\"", false), ("title(ui, \"", false), ("section(ui, \"", false), ("words::plain(\"", false), ("tell(\"", false), (".icon(p, \"", true), (".icon(ui.painter(), \"", true)] {
                for p in s.split(call).skip(1) {
                    let k = p.split('"').next().unwrap();
                    if if icon { !icons.contains(k) } else { !WORDS.contains_key(k) } {
                        missing.push(format!("{k} ({})", f.file_name().to_string_lossy()));
                    }
                }
            }
        }
        missing.retain(|m| !m.contains("words.rs"));
        assert!(missing.is_empty(), "{missing:?}");
    }
}
