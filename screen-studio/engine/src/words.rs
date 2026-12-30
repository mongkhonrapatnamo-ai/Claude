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
    WORDS.get(k).map_or(k, |w| w[thai as usize])
}
/// In the chosen language and without the marks, for places that break lines by themselves.
pub fn plain(k: &str) -> String {
    get(k, crate::state::thai()).replace('\u{200b}', "")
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
    fn every_word_and_icon_exists() {
        let mut missing = vec![];
        let icons: std::collections::HashSet<_> = icons().map(|i| i.0).collect();
        for f in std::fs::read_dir(concat!(env!("CARGO_MANIFEST_DIR"), "/src")).unwrap().flatten() {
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
