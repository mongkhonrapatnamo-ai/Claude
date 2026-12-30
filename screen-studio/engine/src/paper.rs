//! The live wallpaper: which design is to be seen, getting the next one ready out of sight, and going over to it softly.

use crate::{
    doc::{Doc, Ink, Place},
    gpu::{Gpu, Tex},
    live::{self, Facts},
    page::{Eye, Stage, Target, over},
    raster::Pic,
    state, store,
};
use std::path::{Path, PathBuf};

/// What the phone says about this moment.
#[derive(Clone, Copy, Debug, Default)]
pub struct See {
    pub locked: bool,
    /// since the phone was started, ms
    pub up: i64,
    /// the phone saves power: everything stands still
    pub saver: bool,
}

/// When the next picture is wanted.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Next {
    In(i64),
    /// not before something changes
    Sleep,
}

const FADE: i64 = 400;
/// No more than 30 pictures a second.
const STEP: i64 = 33;

struct Play {
    id: String,
    stamp: u64,
    doc: Doc,
    stage: Stage,
    /// how long it has been playing
    ms: i64,
}
impl Play {
    fn open(files: &Path, id: &str, stamp: u64) -> Result<Play, String> {
        let doc = store::load(files, id)?;
        let mut stage = Stage::new(store::dir(files, id));
        stage.lazy = true;
        Ok(Play { id: id.into(), stamp, doc, stage, ms: 0 })
    }
    fn draw(&mut self, gpu: &Gpu, enc: &mut wgpu::CommandEncoder, to: &Target, f: &Facts) {
        let eye = Eye::cover(&self.doc, to.size.0 as f32, to.size.1 as f32);
        self.stage.draw(gpu, enc, to, &self.doc, self.ms, self.doc.wrap(self.ms), eye, f);
    }
}

pub struct Paper {
    files: PathBuf,
    now: Option<Play>,
    /// is being got ready
    next: Option<Play>,
    /// the one before stays ready, so that home and lock screen can change places at once
    before: Option<Play>,
    /// when `before` began to fade away
    fade: Option<i64>,
    last: i64,
    /// the small picture of the first design, until it is ready itself
    small: Option<Tex>,
    /// for getting things ready and for the fade
    beside: Option<(Tex, Tex)>,
    pub hidden: bool,
}

/// How long until the design can look different by itself; None = it stands still.
pub fn wait(d: &Doc, f: &Facts, saver: bool) -> Option<i64> {
    let pace = if saver { None } else { d.pace() };
    if pace.is_some_and(|p| p <= STEP) {
        return Some(STEP);
    }
    let mut n: Option<i64> = None;
    let mut soon = |every: i64| {
        // just after the clock has jumped
        let t = if every <= STEP { STEP } else { every - f.now.millis().rem_euclid(every) + 4 };
        n = Some(n.map_or(t, |o: i64| o.min(t)));
    };
    if let Some(p) = pace {
        soon(p);
    }
    for l in d.layers.iter().filter(|l| l.lives()) {
        if !l.live.is_empty() && l.kind != "month" {
            soon(live::next(&l.live));
        } else {
            soon(60_000);
        }
        for b in l.bind.values() {
            soon(match b.src.as_str() {
                "sweep" if !saver => STEP,
                "sweep" | "second" => 1000,
                "minute" => 5000,
                "song" if f.song.as_ref().is_some_and(|s| s.on) => 1000,
                _ => 60_000,
            });
        }
    }
    n
}

impl Paper {
    pub fn new(files: impl Into<PathBuf>) -> Paper {
        Paper { files: files.into(), now: None, next: None, before: None, fade: None, last: 0, small: None, beside: None, hidden: false }
    }

    /// The design that belongs here now.
    pub fn wanted(files: &Path, locked: bool, now: i64) -> Option<String> {
        let s = state::get();
        let id = s.behind(locked, now);
        if store::has(files, id) {
            return Some(id.into());
        }
        // it is gone: something else from the library
        [s.home.as_str(), "sea", "calm"].into_iter().find(|i| store::has(files, i)).map(String::from).or_else(|| {
            store::Lib::default().list(files).into_iter().find(|i| i.kind == "paper").map(|i| i.id)
        })
    }

    /// Sees to it that the right design is shown or being got ready.
    fn choose(&mut self, locked: bool, f: &Facts) {
        let Some(id) = Self::wanted(&self.files, locked, f.now.millis()) else { return };
        let stamp = store::changed(&store::dir(&self.files, &id).join("project.json"));
        let same = |p: &Option<Play>| p.as_ref().is_some_and(|p| p.id == id && p.stamp == stamp);
        if same(&self.now) {
            self.next = None;
            return;
        }
        if same(&self.next) {
            return;
        }
        self.next = if same(&self.before) && self.fade.is_none() {
            self.before.take()
        } else {
            match Play::open(&self.files, &id, stamp) {
                Ok(p) => Some(p),
                Err(e) => {
                    log::warn!("wallpaper {id}: {e}");
                    None
                }
            }
        };
    }
    fn beside(&mut self, gpu: &Gpu, size: (u32, u32)) -> (Tex, Tex) {
        match self.beside.take() {
            Some(b) if (b.0.w, b.0.h) == size => b,
            _ => (gpu.canvas(size.0, size.1), gpu.canvas(size.0, size.1)),
        }
    }

    /// Draws this moment.
    pub fn frame(&mut self, gpu: &Gpu, to: &Target, see: See, f: &Facts) -> Next {
        // after a pause it goes on where it was
        let gone = (see.up - self.last).clamp(0, 100);
        let slept = see.up - self.last > 1000 || self.last == 0;
        self.last = see.up;
        self.choose(see.locked, f);
        let step = if see.saver { 0 } else { gone };
        for p in [&mut self.now, &mut self.next, &mut self.before].into_iter().flatten() {
            p.ms += step;
        }
        let mut enc = gpu.device.create_command_encoder(&Default::default());
        if self.next.is_some() {
            // out of sight, until everything in it has been read
            let b = self.beside(gpu, to.size);
            let n = self.next.as_mut().unwrap();
            // a model takes a while to read; when nothing else could be shown meanwhile the thread may as well wait for it
            n.draw(gpu, &mut enc, &Target { clear: Ink::WHITE, ..Target::canvas(&b.1) }, f);
            self.beside = Some(b);
            if !n.stage.waiting() {
                let old = std::mem::replace(&mut self.now, self.next.take());
                let shown = old.is_some() || self.small.is_some();
                self.before = old.or(self.before.take());
                self.fade = (shown && !slept).then_some(see.up);
                if self.fade.is_none() {
                    self.small = None;
                }
            }
        }
        let fading = self.fade.map(|t| (see.up - t) as f32 / FADE as f32).filter(|k| *k < 1.0);
        if fading.is_none() && self.fade.take().is_some() {
            self.small = None;
        }
        let some = match (&mut self.now, fading) {
            (Some(n), Some(k)) => {
                let k = k * k * (3.0 - 2.0 * k);
                let b = match self.beside.take() {
                    Some(b) => b,
                    None => (gpu.canvas(to.size.0, to.size.1), gpu.canvas(to.size.0, to.size.1)),
                };
                n.draw(gpu, &mut enc, &Target { clear: Ink::WHITE, ..Target::canvas(&b.1) }, f);
                match (&self.small, &mut self.before) {
                    (Some(s), _) => over(gpu, &mut enc, to, &[(s, 1.0), (&b.1, k)]),
                    (None, Some(o)) => {
                        o.draw(gpu, &mut enc, &Target { clear: Ink::WHITE, ..Target::canvas(&b.0) }, f);
                        over(gpu, &mut enc, to, &[(&b.0, 1.0), (&b.1, k)]);
                    }
                    _ => over(gpu, &mut enc, to, &[(&b.1, 1.0)]),
                }
                self.beside = Some(b);
                true
            }
            (Some(n), None) => {
                n.draw(gpu, &mut enc, to, f);
                true
            }
            (None, _) => {
                if self.small.is_none()
                    && let Some(n) = &self.next
                {
                    let t = store::dir(&self.files, &n.id).join("thumb.png");
                    self.small = std::fs::read(t).ok().and_then(|b| Pic::from_file(&b).ok()).map(|p| gpu.tex(&p));
                }
                let pics: Vec<(&Tex, f32)> = self.small.iter().map(|s| (s, 1.0)).collect();
                over(gpu, &mut enc, to, &pics);
                false
            }
        };
        gpu.submit([enc.finish()]);
        if fading.is_none() && self.next.is_none() {
            // the two big canvases are only needed now and then
            self.beside = None;
        }
        if !some && self.next.is_none() {
            return Next::Sleep;
        }
        if fading.is_some() || self.next.is_some() {
            return Next::In(STEP);
        }
        let now = f.now.millis();
        let turn = state::get().next(now).max(1000);
        let n = self.now.as_ref().and_then(|n| if n.stage.waiting() { Some(STEP) } else { wait(&n.doc, f, see.saver) });
        match n {
            Some(n) => Next::In(n.min(turn)),
            None if turn < 24 * 3_600_000 => Next::In(turn),
            None => Next::Sleep,
        }
    }

    /// Nobody sees the wallpaper: what will be wanted next is got ready.
    pub fn ahead(&mut self, gpu: &Gpu, size: (u32, u32), locked: bool, f: &Facts) -> bool {
        self.fade = None;
        self.choose(locked, f);
        if self.next.is_none() {
            return true;
        }
        let b = self.beside(gpu, size);
        let mut enc = gpu.device.create_command_encoder(&Default::default());
        let n = self.next.as_mut().unwrap();
        n.draw(gpu, &mut enc, &Target { clear: Ink::WHITE, ..Target::canvas(&b.1) }, f);
        gpu.submit([enc.finish()]);
        if n.stage.waiting() {
            self.beside = Some(b);
            return false;
        }
        self.before = std::mem::replace(&mut self.now, self.next.take());
        self.small = None;
        true
    }
    /// It has been out of sight for a while: decoders are given back to the phone.
    pub fn rest(&mut self) {
        for p in [&mut self.now, &mut self.before].into_iter().flatten() {
            p.stage.rest();
        }
        self.beside = None;
    }
    /// The window went away or changed its size.
    pub fn again(&mut self) {
        self.beside = None;
        self.fade = None;
    }
    /// Which design is shown.
    pub fn shown(&self) -> Option<&str> {
        self.now.as_ref().map(|n| n.id.as_str())
    }
}

/// Where a whole picture lies on the target.
pub fn whole(w: f32, h: f32) -> Place {
    Place { x: w / 2.0, y: h / 2.0, sx: 1.0, sy: 1.0, r: 0.0, o: 1.0, ax: 0.5, ay: 0.5 }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::doc::Layer;

    #[test]
    fn knows_when_it_changes() {
        let f = Facts { now: live::Now { y: 2026, mo: 12, d: 30, wd: 3, h: 9, mi: 5, s: 20, ms: 250 }, ..Default::default() };
        let mut d = Doc::new("", "paper", 100.0, 100.0);
        assert_eq!(wait(&d, &f, false), None);
        let mut l = Layer::new(1, "text", "", 0.0, 0.0, 10.0, 10.0);
        l.live = "HH:mm".into();
        d.layers.push(l);
        assert_eq!(wait(&d, &f, false), Some(39_754));
        d.layers[0].live = "HH:mm:ss".into();
        assert_eq!(wait(&d, &f, false), Some(754));
        d.layers[0].set("r", 0, 0.0, true);
        d.layers[0].set("r", 500, 90.0, true);
        assert_eq!((wait(&d, &f, false), wait(&d, &f, true)), (Some(33), Some(754)));
        d.layers[0].on = false;
        assert_eq!(wait(&d, &f, false), None);
    }
}
