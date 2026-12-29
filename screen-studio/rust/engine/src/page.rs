//! Draws a whole project at one moment: background, then every layer from the back to the front.

use crate::{doc::{Doc, Ink, Layer, Place}, gpu::{Gpu, Quad, Tex}, model, raster};
use std::{collections::HashMap, hash::{Hash, Hasher}, path::{Path, PathBuf}, sync::Arc};

/// Page units to target pixels.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Eye { pub scale: f32, pub x: f32, pub y: f32 }
impl Eye {
    /// Fills the target; what does not fit is cut off evenly.
    pub fn cover(d: &Doc, w: f32, h: f32) -> Eye { let s = (w / d.w).max(h / d.h); Eye { scale: s, x: (w - d.w * s) / 2.0, y: (h - d.h * s) / 2.0 } }
    pub fn fit(d: &Doc, w: f32, h: f32) -> Eye { let s = (w / d.w).min(h / d.h); Eye { scale: s, x: (w - d.w * s) / 2.0, y: (h - d.h * s) / 2.0 } }
}

enum Kept {
    Still { sig: u64, scale: f32, pad: f32, tex: Tex },
    Film { sig: u64, tex: Vec<Tex> },
    Solid(Box<model::Shot>),
    Broken(u64),
}

pub struct Stage {
    pub dir: PathBuf,
    kept: HashMap<u32, Kept>,
    pub models: HashMap<String, Result<Arc<model::Model>, String>>,
    quads: Option<wgpu::Buffer>,
    /// layer that is being drawn on right now: its picture is kept up to date by the brush
    pub brush: Option<u32>,
}

fn sig(l: &Layer, text: &str) -> u64 {
    let mut h = std::collections::hash_map::DefaultHasher::new();
    (&l.kind, &l.src, &l.shape, text, l.fill.hex(), l.line.hex(), l.weight, l.strokes.len()).hash(&mut h);
    for v in [l.w, l.h, l.lw, l.round, l.size] { v.to_bits().hash(&mut h); }
    for f in &l.frames { f.0.hash(&mut h); }
    if let Some(s) = l.strokes.last() { (s.c.hex(), s.w.to_bits(), s.e).hash(&mut h); for v in &s.p { v.to_bits().hash(&mut h); } }
    h.finish()
}

/// Largest size a layer reaches, so its picture stays sharp.
fn biggest(l: &Layer) -> f32 {
    let m = |p: &str, b: f32| l.keys.get(p).map_or(b.abs(), |k| k.iter().fold(0f32, |a, q| a.max(q.1.abs())));
    m("sx", l.sx).max(m("sy", l.sy)).max(0.01)
}

fn step(v: f32) -> f32 { 2f32.powf((v.log2() * 2.0).ceil() / 2.0) }

fn quad(p: &Place, w: f32, h: f32, e: &Eye, tw: f32, th: f32, o: f32) -> Quad {
    let (s, c) = p.r.to_radians().sin_cos();
    let (w, h) = (w * p.sx * e.scale, h * p.sy * e.scale);
    let (kx, ky) = (2.0 / tw, -2.0 / th);
    Quad { m: [w * c * kx, -h * s * kx, w * s * ky, h * c * ky], at: [(p.x * e.scale + e.x) * kx - 1.0, (p.y * e.scale + e.y) * ky + 1.0], o, fade: 0.0,
        uv: [0.0, 0.0, 1.0, 1.0], c0: [0.0; 4], c1: [0.0; 4] }
}

fn pre(c: Ink) -> [f32; 4] { let a = c.3 as f32 / 255.0; [c.0 as f32 / 255.0 * a, c.1 as f32 / 255.0 * a, c.2 as f32 / 255.0 * a, a] }

impl Stage {
    pub fn new(dir: impl AsRef<Path>) -> Self { Stage { dir: dir.as_ref().into(), kept: HashMap::new(), models: HashMap::new(), quads: None, brush: None } }

    fn file(&self, name: &str) -> Result<Vec<u8>, String> {
        if name.contains("..") || name.starts_with('/') { return Err("bad name".into()); }
        std::fs::read(self.dir.join("assets").join(name)).map_err(|e| format!("{name}: {e}"))
    }

    pub fn model(&mut self, gpu: &Gpu, src: &str) -> Result<Arc<model::Model>, String> {
        if let Some(m) = self.models.get(src) { return m.clone(); }
        let m = self.file(src).and_then(|b| model::Model::load(gpu, &b)).map(Arc::new);
        if let Err(e) = &m { log::warn!("model {src}: {e}"); }
        self.models.insert(src.into(), m.clone()); m
    }

    pub fn forget(&mut self, id: u32) { self.kept.remove(&id); }

    fn prepare(&mut self, gpu: &Gpu, l: &Layer, text: &str, scale: f32) {
        let s = sig(l, text);
        match l.kind.as_str() {
            "image" => {
                if matches!(self.kept.get(&l.id), Some(Kept::Film { sig, .. } | Kept::Broken(sig)) if *sig == s) { return; }
                let names: Vec<&str> = if l.frames.is_empty() { vec![&l.src] } else { l.frames.iter().map(|f| f.0.as_str()).collect() };
                let k = biggest(l) * scale; let (mw, mh) = (((l.w * k) as u32).clamp(8, 4096), ((l.h * k) as u32).clamp(8, 4096));
                let read = |n: &&str| self.file(n).and_then(|b| raster::Pic::from_file(&b)).map(|p| p.shrink(mw, mh));
                let mut out: Vec<Result<raster::Pic, String>> = Vec::with_capacity(names.len());
                std::thread::scope(|sc| {
                    let jobs: Vec<_> = names.chunks(names.len().div_ceil(4)).map(|c| sc.spawn(move || c.iter().map(read).collect::<Vec<_>>())).collect();
                    for j in jobs { out.extend(j.join().unwrap_or_default()); }
                });
                let tex: Vec<Tex> = out.iter().filter_map(|p| p.as_ref().ok()).map(|p| gpu.tex(p)).collect();
                self.kept.insert(l.id, if tex.is_empty() { Kept::Broken(s) } else { Kept::Film { sig: s, tex } });
            }
            "model" => {
                let Some(m) = &l.model else { return };
                let k = step(biggest(l) * scale).min(2048.0 / l.w.max(l.h)); let (w, h) = ((l.w * k).round() as u32, (l.h * k).round() as u32);
                let ok = matches!(self.kept.get(&l.id), Some(Kept::Solid(x)) if x.fits(w, h, &m.src));
                if ok { return; }
                let made = self.model(gpu, &m.src).map(|x| model::Shot::new(gpu, x, &m.src, w, h));
                self.kept.insert(l.id, match made { Ok(x) => Kept::Solid(Box::new(x)), Err(_) => Kept::Broken(s) });
            }
            _ => {
                let k = step(biggest(l) * scale).min(4000.0 / l.w.max(l.h));
                match self.kept.get(&l.id) {
                    Some(Kept::Still { scale, .. }) if self.brush == Some(l.id) && *scale == k => return,
                    Some(Kept::Still { sig, scale, .. }) if *sig == s && (*scale == k || (*scale > k && *scale < k * 3.0)) => return,
                    Some(Kept::Broken(sig)) if *sig == s => return,
                    _ => {}
                }
                let kept = match raster::layer(l, text, k) { Some((p, pad)) => Kept::Still { sig: s, scale: k, pad: pad as f32 / k, tex: gpu.tex(&p) }, None => Kept::Broken(s) };
                self.kept.insert(l.id, kept);
            }
        }
    }

    /// Gets a drawing layer ready for the brush: its picture as it is now, how big it is drawn and the clear edge.
    pub fn begin(&mut self, gpu: &Gpu, l: &Layer, scale: f32) -> Option<(raster::Pic, f32, u32)> {
        self.brush = None; self.prepare(gpu, l, &l.text, scale); self.brush = Some(l.id);
        let Some(Kept::Still { scale, .. }) = self.kept.get(&l.id) else { return None }; let k = *scale; raster::layer(l, &l.text, k).map(|(p, pad)| (p, k, pad))
    }
    /// Lets the brush paint straight onto the kept picture.
    pub fn patch(&self, gpu: &Gpu, id: u32, p: &raster::Pic, x: u32, y: u32) { if let Some(Kept::Still { tex, .. }) = self.kept.get(&id) { gpu.patch(tex, p, x, y); } }
    /// The brush line is part of the layer now: its picture is already right.
    pub fn settle(&mut self, l: &Layer) { self.brush = None; if let Some(Kept::Still { sig: s, .. }) = self.kept.get_mut(&l.id) { *s = sig(l, &l.text); } }

    /// Draws everything. `ms` is how long the project has been playing, `now` the local time for clock texts.
    #[allow(clippy::too_many_arguments)]
    pub fn draw(&mut self, gpu: &Gpu, enc: &mut wgpu::CommandEncoder, target: &wgpu::TextureView, format: wgpu::TextureFormat, size: (u32, u32), d: &Doc, ms: i64, at: i32, eye: Eye, now: &[i32; 6], clear: Ink, clip: Option<[u32; 4]>) {
        let (tw, th) = (size.0 as f32, size.1 as f32);
        let mut quads: Vec<Quad> = Vec::with_capacity(d.layers.len() + 1);
        let mut order: Vec<Option<(u32, usize)>> = Vec::with_capacity(d.layers.len() + 1);
        if let Some(a) = d.bg.first().filter(|c| c.3 > 0) {
            let b = d.bg.get(1).unwrap_or(a);
            let p = Place { x: d.w / 2.0, y: d.h / 2.0, sx: 1.0, sy: 1.0, r: 0.0, o: 1.0 };
            quads.push(Quad { fade: 1.0, c0: pre(*a), c1: pre(*b), ..quad(&p, d.w, d.h, &eye, tw, th, 1.0) }); order.push(None);
        }
        let mut seen = Vec::with_capacity(d.layers.len());
        for l in &d.layers {
            seen.push(l.id);
            if !l.on { continue; }
            let p = l.place(at);
            if p.o <= 0.003 || p.sx == 0.0 || p.sy == 0.0 { continue; }
            let text; let words = if l.live.is_empty() { l.text.as_str() } else { text = raster::live_text(&l.live, now); &text };
            self.prepare(gpu, l, words, eye.scale);
            let (pad, i) = match self.kept.get_mut(&l.id) {
                Some(Kept::Still { pad, .. }) => (*pad, 0),
                Some(Kept::Film { tex, .. }) => (0.0, l.frame(ms).min(tex.len() - 1)),
                Some(Kept::Solid(shot)) => { shot.draw(gpu, enc, l, at, ms); (0.0, 0) }
                _ => continue,
            };
            quads.push(quad(&p, l.w + pad * 2.0, l.h + pad * 2.0, &eye, tw, th, p.o.clamp(0.0, 1.0))); order.push(Some((l.id, i)));
        }
        self.kept.retain(|k, _| seen.contains(k));
        if !quads.is_empty() {
            let bytes: &[u8] = bytemuck::cast_slice(&quads);
            if self.quads.as_ref().is_none_or(|b| b.size() < bytes.len() as u64) {
                self.quads = Some(gpu.device.create_buffer(&wgpu::BufferDescriptor { label: None, size: (bytes.len() as u64).next_power_of_two().max(4096), usage: wgpu::BufferUsages::VERTEX | wgpu::BufferUsages::COPY_DST, mapped_at_creation: false }));
            }
            gpu.queue.write_buffer(self.quads.as_ref().unwrap(), 0, bytes);
        }
        let c = pre(clear);
        let mut pass = enc.begin_render_pass(&wgpu::RenderPassDescriptor { label: Some("page"), color_attachments: &[Some(wgpu::RenderPassColorAttachment { view: target, depth_slice: None, resolve_target: None,
            ops: wgpu::Operations { load: wgpu::LoadOp::Clear(wgpu::Color { r: c[0] as f64, g: c[1] as f64, b: c[2] as f64, a: c[3] as f64 }), store: wgpu::StoreOp::Store } })], ..Default::default() });
        if quads.is_empty() { return; }
        if let Some([x, y, w, h]) = clip { if w == 0 || h == 0 { return; } pass.set_scissor_rect(x, y, w, h); }
        pass.set_pipeline(gpu.quad_pipe(format)); pass.set_vertex_buffer(0, self.quads.as_ref().unwrap().slice(..));
        for (i, o) in order.iter().enumerate() {
            let tex = match o.and_then(|(id, n)| self.kept.get(&id).map(|k| (k, n))) {
                None => &gpu.white,
                Some((Kept::Still { tex, .. }, _)) => tex,
                Some((Kept::Film { tex, .. }, n)) => &tex[n],
                Some((Kept::Solid(s), _)) => &s.out,
                Some((Kept::Broken(_), _)) => continue,
            };
            pass.set_bind_group(0, &tex.bind, &[]); pass.draw(0..4, i as u32..i as u32 + 1);
        }
    }
}

/// One still picture of a project.
pub fn picture(gpu: &Gpu, dir: &Path, d: &Doc, w: u32, h: u32, ms: i64, now: &[i32; 6]) -> Result<raster::Pic, String> {
    let mut s = Stage::new(dir); let t = gpu.canvas(w, h);
    let mut e = gpu.device.create_command_encoder(&Default::default());
    s.draw(gpu, &mut e, &t.v, crate::gpu::FORMAT, (w, h), d, ms, d.wrap(ms), Eye::cover(d, w as f32, h as f32), now, Ink(0, 0, 0, 0), None);
    gpu.queue.submit([e.finish()]);
    gpu.read(&t)
}
