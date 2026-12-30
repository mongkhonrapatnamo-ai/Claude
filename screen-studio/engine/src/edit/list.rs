//! The list of layers: from the front to the back, folders with everything that lies in them.

use super::*;

/// What a row of the list stands for.
#[derive(Clone, Copy, PartialEq)]
enum Of {
    Layer(u32),
    Band(u32),
}
/// What a button in the list does.
#[derive(Clone, Copy, PartialEq)]
enum Act {
    Pick,
    Fold,
    Delete,
    Down,
    Up,
    Eye,
    Double,
    Name,
    Lock,
    Folder,
    Out,
    Join,
    One,
}

pub(super) fn icon_of(l: &Layer) -> &str {
    match l.kind.as_str() {
        "shape" => match l.shape.as_str() {
            "rect" | "oval" | "star" | "line" => l.shape.as_str(),
            "ring" => "oval",
            "path" => "pen",
            _ => "shape",
        },
        "text" => "text",
        "image" if l.frames.len() > 1 => "moving",
        "image" => "picture",
        "clip" | "lottie" => "moving",
        "svg" => "vector",
        "scene" => "sun",
        "moon" => "moon",
        "month" | "dots" => "clock",
        "model" => "cube",
        _ => "brush",
    }
}

impl Editor {
    pub(super) fn layers(&mut self, ui: &mut Ui, app: &mut App) {
        let k = app.kit.clone();
        gathered(&mut self.doc.layers);
        let mut act: Option<(Of, Act)> = None;
        // from the front to the back
        let mut rows: Vec<(Of, bool)> = vec![];
        for l in self.doc.layers.iter().rev() {
            if l.band > 0 && !rows.contains(&(Of::Band(l.band), false)) {
                rows.push((Of::Band(l.band), false));
            }
            if l.band == 0 || !self.folded.contains(&l.band) {
                rows.push((Of::Layer(l.id), l.band > 0));
            }
        }
        down(ui, "layers", |ui| {
            if rows.is_empty() {
                k.say(ui, k.w("empty"), 14.0, 400, SOFT);
            }
            for (of, inner) in rows {
                let (icon, name, on, lock, chosen) = match of {
                    Of::Layer(i) => {
                        let l = self.doc.layers.iter().find(|l| l.id == i).unwrap();
                        (icon_of(l).to_string(), l.name.clone(), l.on, l.lock, self.sel == Some(i))
                    }
                    Of::Band(b) => {
                        let mut all = self.doc.layers.iter().filter(|l| l.band == b);
                        (
                            "folder".into(),
                            self.doc.bands.get(&b).cloned().unwrap_or_else(|| plain(&k, "folder")),
                            all.clone().any(|l| l.on),
                            all.all(|l| l.lock),
                            self.band == Some(b),
                        )
                    }
                };
                let (r, a) = ui.allocate_exact_size(vec2(ui.available_width(), 46.0), Sense::click());
                if chosen {
                    ui.painter().rect_filled(r.expand2(vec2(8.0, 0.0)), radius(14.0), FOAM);
                }
                let mut x = r.min.x + if inner { 18.0 } else { 0.0 };
                if let Of::Band(b) = of {
                    let shut = self.folded.contains(&b);
                    if k.tap(ui, pos2(x + 8.0, r.center().y), if shut { "next" } else { "down" }, 17.0, SOFT, &format!("fold {name}")) {
                        act = Some((of, Act::Fold));
                    }
                    x += 26.0;
                }
                k.icon(ui.painter(), &icon, pos2(x + 12.0, r.center().y), 21.0, if on { SEA } else { SOFT });
                x += 34.0;
                if lock {
                    k.icon(ui.painter(), "lock", pos2(x + 6.0, r.center().y), 14.0, SOFT);
                    x += 18.0;
                }
                let g = short(ui.painter(), &name, font(15.0, if matches!(of, Of::Band(_)) { 600 } else { 500 }), if on { INK } else { SOFT }, r.max.x - 182.0 - x);
                ui.painter().galley(pos2(x, r.center().y - g.size().y / 2.0), g, INK);
                named(&a, &name);
                if a.clicked() {
                    act = Some((of, Act::Pick));
                }
                let four = [("trash", "delete", Act::Delete), ("down", "down", Act::Down), ("up", "up", Act::Up), (if on { "eye" } else { "eyeoff" }, "show", Act::Eye)];
                for (n, (icon, word, what)) in four.into_iter().enumerate() {
                    if k.tap(ui, pos2(r.max.x - 14.0 - 42.0 * n as f32, r.center().y), icon, 20.0, INK, &format!("{} {name}", k.w(word))) {
                        act = Some((of, what));
                    }
                }
                if !chosen {
                    continue;
                }
                let still = if lock { ("unlock", "let_go", Act::Lock) } else { ("lock", "keep_still", Act::Lock) };
                let all = match of {
                    Of::Layer(_) => vec![
                        ("copy", "double", Act::Double),
                        ("text", "name", Act::Name),
                        still,
                        if inner { ("close", "take_out", Act::Out) } else { ("folder", "new_folder", Act::Folder) },
                        ("merge", "merge_down", Act::Join),
                    ],
                    Of::Band(_) => {
                        vec![("copy", "double", Act::Double), ("text", "name", Act::Name), still, ("close", "take_out", Act::Out), ("merge", "merge", Act::One)]
                    }
                };
                let v: Vec<(&str, &str)> = all.iter().map(|a| (a.0, k.w(a.1))).collect();
                if let Some(n) = ui.push_id("more", |ui| k.strip(ui, &v)).inner {
                    act = Some((of, all[n].2));
                }
            }
            ui.add_space(12.0);
        });
        let Some((of, what)) = act else { return };
        match (of, what) {
            (Of::Layer(i), _) => self.act(app, i, what),
            (Of::Band(b), _) => self.act_band(app, b, what),
        }
        self.sweep();
        if self.work.is_none() {
            self.commit();
        }
    }

    fn act(&mut self, app: &mut App, i: u32, what: Act) {
        let Some(n) = self.doc.layers.iter().position(|l| l.id == i) else { return };
        match what {
            Act::Pick => {
                self.pick(Some(i));
                self.tool = Tool::Move;
            }
            Act::Delete => self.drop_layer(i),
            Act::Down | Act::Up => shove(&mut self.doc.layers, n, what == Act::Up),
            Act::Eye => self.doc.layers[n].on ^= true,
            Act::Lock => self.doc.layers[n].lock ^= true,
            Act::Double => self.double(i),
            Act::Name => {
                self.typing = Some(Typing::Layer(i));
                app.cmd(json!({"do": "type", "text": self.doc.layers[n].name, "one": true, "all": true}));
            }
            Act::Folder => {
                let name = plain(&app.kit, "folder");
                self.doc.layers[n].band = self.doc.new_band(&name);
            }
            Act::Out => {
                // it lies on top of the folder then
                let b = self.doc.layers[n].band;
                let last = self.doc.layers.iter().rposition(|l| l.band == b).unwrap_or(n);
                self.doc.layers[n].band = 0;
                self.doc.layers[n..=last].rotate_left(1);
            }
            Act::Join => self.merge_down(app, i),
            Act::Fold | Act::One => {}
        }
    }

    fn act_band(&mut self, app: &mut App, b: u32, what: Act) {
        let ids: Vec<u32> = self.doc.layers.iter().filter(|l| l.band == b).map(|l| l.id).collect();
        let mine = |l: &&mut Layer| l.band == b;
        match what {
            Act::Pick => {
                self.pick_band(b);
                self.tool = Tool::Move;
            }
            Act::Fold => {
                if !self.folded.remove(&b) {
                    self.folded.insert(b);
                }
            }
            Act::Delete => {
                self.doc.layers.retain(|l| l.band != b);
                self.band = None;
            }
            Act::Down | Act::Up => shove_band(&mut self.doc.layers, b, what == Act::Up),
            Act::Eye => {
                let on = !self.doc.layers.iter().any(|l| l.band == b && l.on);
                self.doc.layers.iter_mut().filter(mine).for_each(|l| l.on = on);
            }
            Act::Lock => {
                let lock = self.doc.layers.iter().any(|l| l.band == b && !l.lock);
                self.doc.layers.iter_mut().filter(mine).for_each(|l| l.lock = lock);
            }
            Act::Double => self.double_band(b),
            Act::Name => {
                self.typing = Some(Typing::Band(b));
                app.cmd(json!({"do": "type", "text": self.doc.bands.get(&b).cloned().unwrap_or_default(), "one": true, "all": true}));
            }
            Act::Out => {
                self.doc.layers.iter_mut().filter(mine).for_each(|l| l.band = 0);
                self.band = None;
            }
            Act::One => {
                let name = self.doc.bands.get(&b).cloned().unwrap_or_default();
                self.merge(app, &ids, &name);
            }
            Act::Folder | Act::Join => {}
        }
    }

    pub(super) fn drop_layer(&mut self, i: u32) {
        self.doc.layers.retain(|l| l.id != i);
        if self.sel == Some(i) {
            self.pick(None);
        }
        self.sweep();
    }
    /// The same layer once more, a little beside the first.
    pub(super) fn double(&mut self, i: u32) {
        let Some(n) = self.doc.layers.iter().position(|l| l.id == i) else { return };
        let mut l = self.doc.layers[n].clone();
        l.id = self.doc.next_id();
        l.name = again(&l.name);
        let d = self.doc.w.min(self.doc.h) * 0.04;
        l.shift(d, d);
        let to = l.id;
        self.doc.layers.insert(n + 1, l);
        self.pick(Some(to));
    }
    pub(super) fn double_band(&mut self, b: u32) {
        let mut new: Vec<Layer> = self.doc.layers.iter().filter(|l| l.band == b).cloned().collect();
        let name = again(self.doc.bands.get(&b).map_or("", |n| n));
        let (to, first, d) = (self.doc.new_band(&name), self.doc.next_id(), self.doc.w.min(self.doc.h) * 0.04);
        for (n, l) in new.iter_mut().enumerate() {
            (l.id, l.band) = (first + n as u32, to);
            l.shift(d, d);
        }
        let at = self.doc.layers.iter().rposition(|l| l.band == b).map_or(self.doc.layers.len(), |n| n + 1);
        self.doc.layers.splice(at..at, new);
        self.pick_band(to);
    }

    /// Names of folders that nothing lies in any more are forgotten.
    fn sweep(&mut self) {
        let used: BTreeSet<u32> = self.doc.layers.iter().map(|l| l.band).collect();
        self.doc.bands.retain(|b, _| used.contains(b));
        self.folded.retain(|b| used.contains(b));
        if self.band.is_some_and(|b| !used.contains(&b)) {
            self.band = None;
        }
    }
}

/// "Fish" → "Fish 2" → "Fish 3".
fn again(name: &str) -> String {
    let (base, n) = name.rsplit_once(' ').and_then(|(a, n)| Some((a, n.parse::<u32>().ok()?))).unwrap_or((name, 1));
    format!("{} {}", base.chars().take(36).collect::<String>(), n + 1)
}

/// The layers of a folder always lie together: those that don't go to the topmost of them.
fn gathered(v: &mut Vec<Layer>) {
    let mut i = v.len();
    while i > 0 {
        i -= 1;
        let b = v[i].band;
        if b == 0 {
            continue;
        }
        // everything of this folder further back comes to right below the ones above
        let mut to = i;
        for j in (0..i).rev() {
            if v[j].band == b {
                to -= 1;
                v[j..=to].rotate_left(1);
            }
        }
        i = to;
    }
}

/// One place towards the front or the back. At the edge of its folder a layer leaves it first, and beside a folder it goes into it.
fn shove(v: &mut [Layer], n: usize, up: bool) {
    let m = if up { n + 1 } else { n.wrapping_sub(1) };
    let (b, next) = (v[n].band, v.get(m).map(|l| l.band));
    match next {
        _ if b > 0 && next != Some(b) => v[n].band = 0,
        None => {}
        Some(c) if b == 0 && c > 0 => v[n].band = c,
        _ => v.swap(n, m),
    }
}
/// A whole folder changes places with the layer or the folder beside it.
fn shove_band(v: &mut [Layer], b: u32, up: bool) {
    let (Some(a), Some(z)) = (v.iter().position(|l| l.band == b), v.iter().rposition(|l| l.band == b)) else { return };
    if up {
        let Some(c) = v.get(z + 1).map(|l| l.band) else { return };
        let mut e = z + 1;
        while c > 0 && v.get(e + 1).is_some_and(|l| l.band == c) {
            e += 1;
        }
        v[a..=e].rotate_left(z - a + 1);
    } else if a > 0 {
        let (c, mut s) = (v[a - 1].band, a - 1);
        while c > 0 && s > 0 && v[s - 1].band == c {
            s -= 1;
        }
        v[s..=z].rotate_left(a - s);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn all(b: &[u32]) -> Vec<Layer> {
        b.iter().enumerate().map(|(i, b)| Layer { band: *b, ..Layer::new(i as u32 + 1, "shape", "", 0.0, 0.0, 1.0, 1.0) }).collect()
    }
    fn ids(v: &[Layer]) -> Vec<(u32, u32)> {
        v.iter().map(|l| (l.id, l.band)).collect()
    }

    #[test]
    fn layers_go_in_and_out_of_folders() {
        let mut v = all(&[0, 7, 7, 0]);
        shove(&mut v, 0, true); // goes into the folder, at its back
        assert_eq!(ids(&v), [(1, 7), (2, 7), (3, 7), (4, 0)]);
        shove(&mut v, 0, true);
        shove(&mut v, 1, true);
        assert_eq!(ids(&v), [(2, 7), (3, 7), (1, 7), (4, 0)]);
        shove(&mut v, 2, true); // leaves it at its front
        assert_eq!(ids(&v), [(2, 7), (3, 7), (1, 0), (4, 0)]);
        shove(&mut v, 2, true);
        assert_eq!(ids(&v), [(2, 7), (3, 7), (4, 0), (1, 0)]);
        shove(&mut v, 3, true); // nothing above
        shove(&mut v, 0, false); // out at the back
        assert_eq!(ids(&v), [(2, 0), (3, 7), (4, 0), (1, 0)]);
    }

    #[test]
    fn folders_change_places_as_a_whole() {
        let mut v = all(&[0, 7, 7, 8, 8, 0]);
        shove_band(&mut v, 7, true);
        assert_eq!(ids(&v), [(1, 0), (4, 8), (5, 8), (2, 7), (3, 7), (6, 0)]);
        shove_band(&mut v, 7, true);
        shove_band(&mut v, 7, true);
        assert_eq!(ids(&v), [(1, 0), (4, 8), (5, 8), (6, 0), (2, 7), (3, 7)]);
        shove_band(&mut v, 8, false);
        shove_band(&mut v, 8, false);
        assert_eq!(ids(&v), [(4, 8), (5, 8), (1, 0), (6, 0), (2, 7), (3, 7)]);
        shove_band(&mut v, 7, false);
        shove_band(&mut v, 7, false);
        shove_band(&mut v, 7, false);
        assert_eq!(ids(&v), [(2, 7), (3, 7), (4, 8), (5, 8), (1, 0), (6, 0)]);
        assert_eq!(again("Fish"), "Fish 2");
        assert_eq!(again("Fish 2"), "Fish 3");
    }

    #[test]
    fn what_belongs_together_lies_together() {
        let mut v = all(&[7, 0, 7, 0, 8]);
        gathered(&mut v);
        assert_eq!(ids(&v), [(2, 0), (1, 7), (3, 7), (4, 0), (5, 8)]);
        gathered(&mut v);
        assert_eq!(ids(&v), [(2, 0), (1, 7), (3, 7), (4, 0), (5, 8)]);
    }
}
