//! 3D models (.glb / .gltf): loading, poses, bones, shape keys, and drawing with soft studio light.

use crate::{
    doc::{Ink, Layer},
    gpu::{FORMAT, Gpu, Tex},
};
use glam::{EulerRot, Mat3, Mat4, Quat, Vec3, Vec4};
use std::{collections::HashMap, sync::Arc};

const LIGHT: &[u8] = include_bytes!("../light.bin");
const BONES: usize = 256;
const SAMPLES: u32 = 4;

pub struct Node {
    pub name: String,
    parent: Option<usize>,
    t: Vec3,
    r: Quat,
    s: Vec3,
    pub mesh: bool,
    skin: Option<usize>,
    weights: Vec<f32>,
}
pub struct Clip {
    pub name: String,
    pub dur: f32,
    tracks: Vec<Track>,
}
struct Track {
    node: usize,
    path: u8,
    times: Vec<f32>,
    vals: Vec<f32>,
    wide: usize,
    how: u8,
}
pub struct Mat {
    pub name: String,
    pub base: [f32; 4],
    pub metal: f32,
    pub rough: f32,
    emit: [f32; 3],
    blend: bool,
    cut: f32,
    double: bool,
    unlit: bool,
    uv: [f32; 6],
    normal: f32,
    occ: f32,
    bind: wgpu::BindGroup,
}
struct Skin {
    joints: Vec<usize>,
    inv: Vec<Mat4>,
}
struct Morph {
    base: Vec<Vert>,
    moves: Vec<(Vec<Vec3>, Vec<Vec3>)>,
}
struct Prim {
    node: usize,
    mat: usize,
    verts: wgpu::Buffer,
    idx: wgpu::Buffer,
    n: u32,
    morph: Option<Morph>,
}

pub struct Model {
    pub nodes: Vec<Node>,
    order: Vec<usize>,
    pub mats: Vec<Mat>,
    pub clips: Vec<Clip>,
    skins: Vec<Skin>,
    prims: Vec<Prim>,
    pub centre: Vec3,
    pub radius: f32,
    pub tris: usize,
}

#[repr(C)]
#[derive(Clone, Copy, bytemuck::Pod, bytemuck::Zeroable)]
struct Vert {
    p: [f32; 3],
    n: [f32; 3],
    uv: [f32; 2],
    c: [u8; 4],
    j: [u16; 4],
    w: [u16; 4],
}

#[repr(C)]
#[derive(Clone, Copy, bytemuck::Pod, bytemuck::Zeroable)]
struct Frame {
    vp: [f32; 16],
    eye: [f32; 4],
    sun: [f32; 4],
    amb: [f32; 4],
    sh: [[f32; 4]; 9],
}

#[repr(C)]
#[derive(Clone, Copy, bytemuck::Pod, bytemuck::Zeroable)]
struct Draw {
    m: [f32; 16],
    n: [f32; 16],
    base: [f32; 4],
    emit: [f32; 4],
    mr: [f32; 4],
    flags: [f32; 4],
    uv0: [f32; 4],
    uv1: [f32; 4],
}

const SHADER: &str = r#"
struct Frame { vp: mat4x4f, eye: vec4f, sun: vec4f, amb: vec4f, sh: array<vec4f, 9> }
struct Draw { m: mat4x4f, n: mat4x4f, base: vec4f, emit: vec4f, mr: vec4f, flags: vec4f, uv0: vec4f, uv1: vec4f }
@group(0) @binding(0) var<uniform> f: Frame;
@group(0) @binding(1) var env: texture_cube<f32>;
@group(0) @binding(2) var env_s: sampler;
@group(1) @binding(0) var<uniform> d: Draw;
@group(1) @binding(1) var<uniform> bones: array<mat4x4f, 256>;
@group(2) @binding(0) var t_base: texture_2d<f32>;
@group(2) @binding(1) var t_mr: texture_2d<f32>;
@group(2) @binding(2) var t_n: texture_2d<f32>;
@group(2) @binding(3) var t_emit: texture_2d<f32>;
@group(2) @binding(4) var t_s: sampler;

struct V { @builtin(position) p: vec4f, @location(0) w: vec3f, @location(1) n: vec3f, @location(2) uv: vec2f, @location(3) c: vec4f }

@vertex fn vs(@location(0) p: vec3f, @location(1) n: vec3f, @location(2) uv: vec2f, @location(3) c: vec4f, @location(4) j: vec4u, @location(5) w: vec4f) -> V {
  var o: V; var m = d.m; var k = d.n;
  if (d.flags.x > 0.5) { m = bones[j.x] * w.x + bones[j.y] * w.y + bones[j.z] * w.z + bones[j.w] * w.w; k = m; }
  let q = m * vec4f(p, 1.0);
  o.p = f.vp * q; o.w = q.xyz; o.n = (k * vec4f(n, 0.0)).xyz; o.c = c;
  o.uv = vec2f(d.uv0.x * uv.x + d.uv0.y * uv.y + d.uv0.z, d.uv1.x * uv.x + d.uv1.y * uv.y + d.uv1.z);
  return o;
}

fn neutral(c0: vec3f) -> vec3f {
  let x = min(c0.r, min(c0.g, c0.b)); let off = select(0.04, x - 6.25 * x * x, x < 0.08);
  let c = c0 - off; let peak = max(c.r, max(c.g, c.b));
  if (peak < 0.76) { return c; }
  let np = 1.0 - 0.0576 / (peak - 0.52); let g = 1.0 - 1.0 / (0.15 * (peak - np) + 1.0);
  return mix(c * (np / peak), vec3f(np), g);
}
fn encode(c: vec3f) -> vec3f { let v = clamp(c, vec3f(0.0), vec3f(1.0)); return select(1.055 * pow(v, vec3f(1.0 / 2.4)) - 0.055, v * 12.92, v <= vec3f(0.0031308)); }
fn spin(v: vec3f) -> vec3f { return vec3f(f.amb.z * v.x - f.amb.y * v.z, v.y, f.amb.y * v.x + f.amb.z * v.z); }

@fragment fn fs(v: V, @builtin(front_facing) front: bool) -> @location(0) vec4f {
  let tb = textureSample(t_base, t_s, v.uv); let tm = textureSample(t_mr, t_s, v.uv); let te = textureSample(t_emit, t_s, v.uv); let tn = textureSample(t_n, t_s, v.uv).xyz * 2.0 - 1.0;
  let dp1 = dpdx(v.w); let dp2 = dpdy(v.w); let du1 = dpdx(v.uv); let du2 = dpdy(v.uv);
  let base = d.base * tb * v.c;
  if (d.emit.w > 0.0 && base.a < d.emit.w) { discard; }
  let alpha = select(1.0, base.a, d.flags.z > 0.5);
  if (d.flags.y > 0.5) { return vec4f(encode(base.rgb) * alpha, alpha); }
  var n = normalize(v.n); if (!front) { n = -n; }
  if (d.flags.w > 0.5) {
    let a = cross(dp2, n); let b = cross(n, dp1); let t = a * du1.x + b * du2.x; let u = a * du1.y + b * du2.y;
    let s = inverseSqrt(max(dot(t, t), max(dot(u, u), 1e-20)));
    n = normalize(t * s * tn.x * d.mr.w + u * s * tn.y * d.mr.w + n * tn.z);
  }
  let metal = clamp(d.mr.x * tm.b, 0.0, 1.0); let pr = clamp(d.mr.y * tm.g, 0.06, 1.0); let ao = mix(1.0, tm.r, d.mr.z);
  let e = normalize(f.eye.xyz - v.w); let nv = max(dot(n, e), 1e-3);
  let diff = base.rgb * (1.0 - metal); let f0 = mix(vec3f(0.04), base.rgb, metal);
  let l = f.sun.xyz; let nl = clamp(dot(n, l), 0.0, 1.0);
  let h = normalize(l + e); let nh = clamp(dot(n, h), 0.0, 1.0); let lh = clamp(dot(l, h), 0.0, 1.0);
  let a = pr * pr; let a2 = a * a; let q = nh * nh * (a2 - 1.0) + 1.0;
  let D = a2 / (3.14159265 * q * q);
  let G = 0.5 / max(nl * sqrt(nv * nv * (1.0 - a2) + a2) + nv * sqrt(nl * nl * (1.0 - a2) + a2), 1e-5);
  let F = f0 + (vec3f(1.0) - f0) * pow(1.0 - lh, 5.0);
  var c = (diff / 3.14159265 + F * min(D * G, 60.0)) * nl * f.sun.w;
  let m = spin(n);
  let sh = max(f.sh[0].rgb + f.sh[1].rgb * m.y + f.sh[2].rgb * m.z + f.sh[3].rgb * m.x + f.sh[4].rgb * m.y * m.x + f.sh[5].rgb * m.y * m.z
    + f.sh[6].rgb * (3.0 * m.z * m.z - 1.0) + f.sh[7].rgb * m.z * m.x + f.sh[8].rgb * (m.x * m.x - m.y * m.y), vec3f(0.0));
  let r = spin(reflect(-e, n)); let spec = textureSampleLevel(env, env_s, r, f.amb.w * pr * (2.0 - pr)).rgb;
  let k = pr * vec4f(-1.0, -0.0275, -0.572, 0.022) + vec4f(1.0, 0.0425, 1.04, -0.04);
  let y = min(k.x * k.x, exp2(-9.28 * nv)) * k.x + k.y; let ab = vec2f(-1.04, 1.04) * y + k.zw;
  c += (diff * sh + spec * (f0 * ab.x + ab.y)) * f.amb.x * ao;
  c += d.emit.rgb * te.rgb;
  return vec4f(encode(neutral(c)) * alpha, alpha);
}"#;

pub struct Pipes {
    pipes: [wgpu::RenderPipeline; 4],
    g0: wgpu::BindGroupLayout,
    g1: wgpu::BindGroupLayout,
    g2: wgpu::BindGroupLayout,
    env: wgpu::TextureView,
    sh: [[f32; 4]; 9],
    levels: u32,
    trilinear: wgpu::Sampler,
}

fn pipes(gpu: &Gpu) -> &Pipes {
    gpu.three.get_or_init(|| {
        let d = &gpu.device;
        let ub = |b, size, dynamic| wgpu::BindGroupLayoutEntry {
            binding: b,
            visibility: wgpu::ShaderStages::VERTEX_FRAGMENT,
            count: None,
            ty: wgpu::BindingType::Buffer { ty: wgpu::BufferBindingType::Uniform, has_dynamic_offset: dynamic, min_binding_size: std::num::NonZeroU64::new(size) },
        };
        let tx = |b, dim| wgpu::BindGroupLayoutEntry {
            binding: b,
            visibility: wgpu::ShaderStages::FRAGMENT,
            count: None,
            ty: wgpu::BindingType::Texture { sample_type: wgpu::TextureSampleType::Float { filterable: true }, view_dimension: dim, multisampled: false },
        };
        let sm = |b| wgpu::BindGroupLayoutEntry {
            binding: b,
            visibility: wgpu::ShaderStages::FRAGMENT,
            count: None,
            ty: wgpu::BindingType::Sampler(wgpu::SamplerBindingType::Filtering),
        };
        let lay = |e: &[wgpu::BindGroupLayoutEntry]| d.create_bind_group_layout(&wgpu::BindGroupLayoutDescriptor { label: None, entries: e });
        let g0 = lay(&[ub(0, size_of::<Frame>() as u64, false), tx(1, wgpu::TextureViewDimension::Cube), sm(2)]);
        let g1 = lay(&[ub(0, size_of::<Draw>() as u64, true), ub(1, (BONES * 64) as u64, true)]);
        let two = wgpu::TextureViewDimension::D2;
        let g2 = lay(&[tx(0, two), tx(1, two), tx(2, two), tx(3, two), sm(4)]);
        let m = d.create_shader_module(wgpu::ShaderModuleDescriptor { label: Some("model"), source: wgpu::ShaderSource::Wgsl(SHADER.into()) });
        let l = d.create_pipeline_layout(&wgpu::PipelineLayoutDescriptor { label: None, bind_group_layouts: &[Some(&g0), Some(&g1), Some(&g2)], immediate_size: 0 });
        let pipe = |blend: bool, both: bool| {
            d.create_render_pipeline(&wgpu::RenderPipelineDescriptor {
                label: Some("model"),
                layout: Some(&l),
                vertex: wgpu::VertexState {
                    module: &m,
                    entry_point: Some("vs"),
                    compilation_options: Default::default(),
                    buffers: &[Some(wgpu::VertexBufferLayout {
                        array_stride: size_of::<Vert>() as u64,
                        step_mode: wgpu::VertexStepMode::Vertex,
                        attributes: &wgpu::vertex_attr_array![0 => Float32x3, 1 => Float32x3, 2 => Float32x2, 3 => Unorm8x4, 4 => Uint16x4, 5 => Unorm16x4],
                    })],
                },
                primitive: wgpu::PrimitiveState { cull_mode: if both { None } else { Some(wgpu::Face::Back) }, ..Default::default() },
                depth_stencil: Some(wgpu::DepthStencilState {
                    format: wgpu::TextureFormat::Depth24Plus,
                    depth_write_enabled: Some(!blend),
                    depth_compare: Some(wgpu::CompareFunction::LessEqual),
                    stencil: Default::default(),
                    bias: Default::default(),
                }),
                multisample: wgpu::MultisampleState { count: SAMPLES, ..Default::default() },
                fragment: Some(wgpu::FragmentState {
                    module: &m,
                    entry_point: Some("fs"),
                    compilation_options: Default::default(),
                    targets: &[Some(wgpu::ColorTargetState {
                        format: FORMAT,
                        blend: Some(wgpu::BlendState::PREMULTIPLIED_ALPHA_BLENDING),
                        write_mask: wgpu::ColorWrites::ALL,
                    })],
                }),
                multiview_mask: None,
                cache: None,
            })
        };
        let num = |i: usize| u32::from_le_bytes(LIGHT[i..i + 4].try_into().unwrap());
        let (size, levels) = (num(4), num(8));
        let mut sh = [[0f32; 4]; 9];
        for i in 0..27 {
            sh[i / 3][i % 3] = f32::from_bits(num(12 + i * 4));
        }
        let env = d.create_texture(&wgpu::TextureDescriptor {
            label: Some("light"),
            size: wgpu::Extent3d { width: size, height: size, depth_or_array_layers: 6 },
            mip_level_count: levels,
            sample_count: 1,
            dimension: wgpu::TextureDimension::D2,
            format: wgpu::TextureFormat::Rg11b10Ufloat,
            usage: wgpu::TextureUsages::TEXTURE_BINDING | wgpu::TextureUsages::COPY_DST,
            view_formats: &[],
        });
        let mut at = 12 + 27 * 4;
        for lv in 0..levels {
            let n = size >> lv;
            for face in 0..6 {
                gpu.queue.write_texture(
                    wgpu::TexelCopyTextureInfo { texture: &env, mip_level: lv, origin: wgpu::Origin3d { x: 0, y: 0, z: face }, aspect: wgpu::TextureAspect::All },
                    &LIGHT[at..at + (n * n * 4) as usize],
                    wgpu::TexelCopyBufferLayout { offset: 0, bytes_per_row: Some(n * 4), rows_per_image: None },
                    wgpu::Extent3d { width: n, height: n, depth_or_array_layers: 1 },
                );
                at += (n * n * 4) as usize;
            }
        }
        let env = env.create_view(&wgpu::TextureViewDescriptor { dimension: Some(wgpu::TextureViewDimension::Cube), ..Default::default() });
        let trilinear = d.create_sampler(&wgpu::SamplerDescriptor {
            mag_filter: wgpu::FilterMode::Linear,
            min_filter: wgpu::FilterMode::Linear,
            mipmap_filter: wgpu::MipmapFilterMode::Linear,
            ..Default::default()
        });
        Pipes { pipes: [pipe(false, false), pipe(false, true), pipe(true, false), pipe(true, true)], g0, g1, g2, env, sh, levels, trilinear }
    })
}

fn base64(s: &str) -> Vec<u8> {
    let (mut out, mut acc, mut n) = (Vec::with_capacity(s.len() * 3 / 4), 0u32, 0);
    for b in s.bytes() {
        let v = match b {
            b'A'..=b'Z' => b - b'A',
            b'a'..=b'z' => b - b'a' + 26,
            b'0'..=b'9' => b - b'0' + 52,
            b'+' | b'-' => 62,
            b'/' | b'_' => 63,
            _ => continue,
        };
        acc = acc << 6 | v as u32;
        n += 6;
        if n >= 8 {
            n -= 8;
            out.push((acc >> n) as u8);
            acc &= (1 << n) - 1;
        }
    }
    out
}
fn uri(u: &str) -> Result<Vec<u8>, String> {
    u.strip_prefix("data:").and_then(|r| r.split_once(',')).map(|(_, d)| base64(d)).ok_or_else(|| "loose".into())
}

/// Same rule in both prototypes: unnamed things get a number, repeated names a counter.
fn names<'a>(all: impl Iterator<Item = Option<&'a str>>, word: &str) -> Vec<String> {
    let mut used: HashMap<String, u32> = HashMap::new();
    all.enumerate()
        .map(|(i, n)| {
            let b = n.map(|s| s.trim().replace(':', " ")).filter(|s| !s.is_empty()).unwrap_or_else(|| format!("{word} {}", i + 1));
            let c = used.entry(b.clone()).or_insert(0);
            *c += 1;
            if *c == 1 { b } else { format!("{b} {c}") }
        })
        .collect()
}

fn mips(gpu: &Gpu, mut p: image::RgbaImage, srgb: bool) -> wgpu::TextureView {
    if p.width() > 2048 || p.height() > 2048 {
        let f = 2048.0 / p.width().max(p.height()) as f32;
        p = image::imageops::resize(&p, (p.width() as f32 * f) as u32, (p.height() as f32 * f) as u32, image::imageops::FilterType::Triangle);
    }
    let n = 32 - p.width().max(p.height()).leading_zeros();
    let t = gpu.device.create_texture(&wgpu::TextureDescriptor {
        label: None,
        size: wgpu::Extent3d { width: p.width(), height: p.height(), depth_or_array_layers: 1 },
        mip_level_count: n,
        sample_count: 1,
        dimension: wgpu::TextureDimension::D2,
        format: if srgb { wgpu::TextureFormat::Rgba8UnormSrgb } else { wgpu::TextureFormat::Rgba8Unorm },
        usage: wgpu::TextureUsages::TEXTURE_BINDING | wgpu::TextureUsages::COPY_DST,
        view_formats: &[],
    });
    for lv in 0..n {
        gpu.queue.write_texture(
            wgpu::TexelCopyTextureInfo { texture: &t, mip_level: lv, origin: wgpu::Origin3d::ZERO, aspect: wgpu::TextureAspect::All },
            p.as_raw(),
            wgpu::TexelCopyBufferLayout { offset: 0, bytes_per_row: Some(p.width() * 4), rows_per_image: None },
            wgpu::Extent3d { width: p.width(), height: p.height(), depth_or_array_layers: 1 },
        );
        if lv + 1 < n {
            p = image::imageops::resize(&p, (p.width() / 2).max(1), (p.height() / 2).max(1), image::imageops::FilterType::Triangle);
        }
    }
    t.create_view(&Default::default())
}

/// Opens the file and everything it is made of.
fn open(bytes: &[u8]) -> Result<(gltf::Gltf, Vec<Vec<u8>>), String> {
    let g = gltf::Gltf::from_slice(bytes).map_err(|e| {
        let t = e.to_string();
        // Draco and meshopt files say so here
        if t.contains("extension") || t.contains("Unsupported") { "packed".to_string() } else { t }
    })?;
    let mut bufs = Vec::new();
    for b in g.buffers() {
        let v = match b.source() {
            gltf::buffer::Source::Bin => g.blob.clone().ok_or("empty file")?,
            gltf::buffer::Source::Uri(u) => uri(u)?,
        };
        if v.len() < b.length() {
            return Err("The file is cut off.".into());
        }
        bufs.push(v);
    }
    Ok((g, bufs))
}
/// Whether this is a model that can be shown.
pub fn check(bytes: &[u8]) -> Result<(), String> {
    let (g, _) = open(bytes).map_err(|e| if e == "packed" || e == "loose" { e } else { "bad_file".into() })?;
    if g.meshes().next().is_none() { Err("no_shape".into()) } else { Ok(()) }
}

impl Model {
    pub fn load(gpu: &Gpu, bytes: &[u8]) -> Result<Model, String> {
        let (g, bufs) = open(bytes)?;
        let get = |b: gltf::Buffer| bufs.get(b.index()).map(|v| v.as_slice());
        let p = pipes(gpu);
        let nn = names(g.nodes().map(|n| n.name()), "Part");
        let mut nodes: Vec<Node> = g
            .nodes()
            .map(|n| {
                let (t, r, s) = n.transform().decomposed();
                Node {
                    name: nn[n.index()].clone(),
                    parent: None,
                    t: t.into(),
                    r: Quat::from_array(r).normalize(),
                    s: s.into(),
                    mesh: n.mesh().is_some(),
                    skin: n.skin().map(|s| s.index()),
                    weights: n.weights().or(n.mesh().and_then(|m| m.weights())).map(|w| w.to_vec()).unwrap_or_default(),
                }
            })
            .collect();
        for n in g.nodes() {
            for c in n.children() {
                nodes[c.index()].parent = Some(n.index());
            }
        }
        let mut order = Vec::new();
        let mut todo: Vec<usize> = match g.default_scene().or(g.scenes().next()) {
            Some(s) => s.nodes().map(|n| n.index()).collect(),
            None => (0..nodes.len()).filter(|i| nodes[*i].parent.is_none()).collect(),
        };
        let kids: Vec<Vec<usize>> = g.nodes().map(|n| n.children().map(|c| c.index()).collect()).collect();
        while let Some(i) = todo.pop() {
            if order.len() > nodes.len() {
                return Err("The parts are linked in a circle.".into());
            }
            order.push(i);
            todo.extend(&kids[i]);
        }

        let mut pics: HashMap<(usize, bool), wgpu::TextureView> = HashMap::new();
        let plain = |c: [u8; 4], srgb| mips(gpu, image::RgbaImage::from_pixel(1, 1, image::Rgba(c)), srgb);
        let (white, white_l, flat) = (plain([255; 4], true), plain([255; 4], false), plain([128, 128, 255, 255], false));
        let mut tex = |t: Option<gltf::Texture>, srgb: bool| -> Option<wgpu::TextureView> {
            let i = t?.source();
            let key = (i.index(), srgb);
            if let Some(v) = pics.get(&key) {
                return Some(v.clone());
            }
            let raw = match i.source() {
                gltf::image::Source::View { view, .. } => bufs[view.buffer().index()].get(view.offset()..view.offset() + view.length())?.to_vec(),
                gltf::image::Source::Uri { uri: u, .. } => uri(u).ok()?,
            };
            let v = mips(gpu, image::load_from_memory(&raw).ok()?.into_rgba8(), srgb);
            pics.insert(key, v.clone());
            Some(v)
        };
        let wrap = |w: gltf::texture::WrappingMode| match w {
            gltf::texture::WrappingMode::ClampToEdge => wgpu::AddressMode::ClampToEdge,
            gltf::texture::WrappingMode::MirroredRepeat => wgpu::AddressMode::MirrorRepeat,
            _ => wgpu::AddressMode::Repeat,
        };
        let mn = names(g.materials().map(|m| m.name()), "Colour");
        let mut mats = Vec::new();
        for m in g.materials().map(Some).chain([None]) {
            let bind = |a: Option<wgpu::TextureView>, b: Option<wgpu::TextureView>, c: Option<wgpu::TextureView>, e: Option<wgpu::TextureView>, s: &wgpu::Sampler| {
                gpu.device.create_bind_group(&wgpu::BindGroupDescriptor {
                    label: None,
                    layout: &p.g2,
                    entries: &[
                        wgpu::BindGroupEntry { binding: 0, resource: wgpu::BindingResource::TextureView(a.as_ref().unwrap_or(&white)) },
                        wgpu::BindGroupEntry { binding: 1, resource: wgpu::BindingResource::TextureView(b.as_ref().unwrap_or(&white_l)) },
                        wgpu::BindGroupEntry { binding: 2, resource: wgpu::BindingResource::TextureView(c.as_ref().unwrap_or(&flat)) },
                        wgpu::BindGroupEntry { binding: 3, resource: wgpu::BindingResource::TextureView(e.as_ref().unwrap_or(&white)) },
                        wgpu::BindGroupEntry { binding: 4, resource: wgpu::BindingResource::Sampler(s) },
                    ],
                })
            };
            let Some(m) = m else {
                mats.push(Mat {
                    name: String::new(),
                    base: [1.0; 4],
                    metal: 0.0,
                    rough: 0.7,
                    emit: [0.0; 3],
                    blend: false,
                    cut: 0.0,
                    double: true,
                    unlit: false,
                    uv: [1.0, 0.0, 0.0, 0.0, 1.0, 0.0],
                    normal: 0.0,
                    occ: 0.0,
                    bind: bind(None, None, None, None, &p.trilinear),
                });
                continue;
            };
            let b = m.pbr_metallic_roughness();
            let info = b.base_color_texture().or(b.metallic_roughness_texture()).or(m.emissive_texture());
            let uv = info.as_ref().and_then(|i| i.texture_transform()).map_or([1.0, 0.0, 0.0, 0.0, 1.0, 0.0], |x| {
                let (s, c) = x.rotation().sin_cos();
                let ([ox, oy], [sx, sy]) = (x.offset(), x.scale());
                [c * sx, s * sy, ox, -s * sx, c * sy, oy]
            });
            let smp = info.as_ref().map(|i| {
                let s = i.texture().sampler();
                let near = matches!(s.mag_filter(), Some(gltf::texture::MagFilter::Nearest));
                gpu.device.create_sampler(&wgpu::SamplerDescriptor {
                    address_mode_u: wrap(s.wrap_s()),
                    address_mode_v: wrap(s.wrap_t()),
                    mag_filter: if near { wgpu::FilterMode::Nearest } else { wgpu::FilterMode::Linear },
                    min_filter: wgpu::FilterMode::Linear,
                    mipmap_filter: wgpu::MipmapFilterMode::Linear,
                    ..Default::default()
                })
            });
            let nt = m.normal_texture();
            let normal = nt.as_ref().map_or(0.0, |n| n.scale());
            let occ = m
                .occlusion_texture()
                .filter(|o| b.metallic_roughness_texture().is_some_and(|r| r.texture().source().index() == o.texture().source().index()))
                .map_or(0.0, |o| o.strength());
            let strong = m.emissive_strength().unwrap_or(1.0);
            let [r, gg, bb] = m.emissive_factor();
            let views = (
                tex(b.base_color_texture().map(|t| t.texture()), true),
                tex(b.metallic_roughness_texture().map(|t| t.texture()), false),
                tex(nt.map(|t| t.texture()), false),
                tex(m.emissive_texture().map(|t| t.texture()), true),
            );
            mats.push(Mat {
                name: mn[m.index().unwrap_or(0)].clone(),
                base: b.base_color_factor(),
                metal: b.metallic_factor(),
                rough: b.roughness_factor(),
                emit: [r * strong, gg * strong, bb * strong],
                blend: m.alpha_mode() == gltf::material::AlphaMode::Blend,
                cut: if m.alpha_mode() == gltf::material::AlphaMode::Mask { m.alpha_cutoff().unwrap_or(0.5) } else { 0.0 },
                double: m.double_sided(),
                unlit: m.unlit(),
                uv,
                normal,
                occ,
                bind: bind(views.0, views.1, views.2, views.3, smp.as_ref().unwrap_or(&p.trilinear)),
            });
        }

        let mut skins = Vec::new();
        for s in g.skins() {
            let joints: Vec<usize> = s.joints().map(|j| j.index()).collect();
            if joints.len() > BONES {
                return Err(format!("Too many bones ({}). The limit is {BONES}.", joints.len()));
            }
            let inv = s
                .reader(get)
                .read_inverse_bind_matrices()
                .map(|m| m.map(|m| Mat4::from_cols_array_2d(&m)).collect())
                .unwrap_or_else(|| vec![Mat4::IDENTITY; joints.len()]);
            skins.push(Skin { joints, inv });
        }

        let mut prims = Vec::new();
        let (mut tris, mut verts_all) = (0, 0);
        let mut boxes: Vec<(usize, Vec3, Vec3)> = Vec::new();
        for n in g.nodes() {
            let Some(mesh) = n.mesh() else { continue };
            for pr in mesh.primitives() {
                if pr.mode() != gltf::mesh::Mode::Triangles {
                    continue;
                }
                let rd = pr.reader(get);
                let Some(pos) = rd.read_positions() else { continue };
                let pos: Vec<[f32; 3]> = pos.collect();
                let count = pos.len();
                verts_all += count;
                if verts_all > 3_000_000 {
                    return Err("The model is too big for a phone (over 3 million points).".into());
                }
                let mut idx: Vec<u32> = rd.read_indices().map(|i| i.into_u32().collect()).unwrap_or_else(|| (0..count as u32).collect());
                idx.truncate(idx.len() / 3 * 3);
                idx.retain(|i| (*i as usize) < count);
                idx.truncate(idx.len() / 3 * 3);
                let mut v: Vec<Vert> = pos.iter().map(|p| Vert { p: *p, n: [0.0; 3], uv: [0.0; 2], c: [255; 4], j: [0; 4], w: [65535, 0, 0, 0] }).collect();
                if let Some(t) = rd.read_tex_coords(0) {
                    for (a, b) in v.iter_mut().zip(t.into_f32()) {
                        a.uv = b;
                    }
                }
                if let Some(t) = rd.read_colors(0) {
                    for (a, b) in v.iter_mut().zip(t.into_rgba_f32()) {
                        a.c = b.map(|x| (x.clamp(0.0, 1.0) * 255.0) as u8);
                    }
                }
                if let (Some(j), Some(w)) = (rd.read_joints(0), rd.read_weights(0)) {
                    for ((a, j), w) in v.iter_mut().zip(j.into_u16()).zip(w.into_f32()) {
                        let s = w.iter().sum::<f32>().max(1e-6);
                        a.j = j;
                        a.w = w.map(|x| (x / s * 65535.0).round() as u16);
                    }
                }
                let mut moves: Vec<(Vec<Vec3>, Vec<Vec3>)> = rd
                    .read_morph_targets()
                    .map(|(p, n, _)| (p.map(|i| i.map(Vec3::from).collect()).unwrap_or_default(), n.map(|i| i.map(Vec3::from).collect()).unwrap_or_default()))
                    .collect();
                match rd.read_normals() {
                    Some(n) => {
                        for (a, b) in v.iter_mut().zip(n) {
                            a.n = b;
                        }
                    }
                    None => {
                        // no normals in the file: one per face, as the format asks
                        v = idx.iter().map(|i| v[*i as usize]).collect();
                        for m in &mut moves {
                            m.0 = idx.iter().map(|i| m.0.get(*i as usize).copied().unwrap_or_default()).collect();
                            m.1.clear();
                        }
                        for t in v.chunks_exact_mut(3) {
                            let [a, b, c] = [0, 1, 2].map(|i| Vec3::from(t[i].p));
                            let n = (b - a).cross(c - a).normalize_or_zero();
                            for q in t {
                                q.n = n.into();
                            }
                        }
                        idx = (0..v.len() as u32).collect();
                    }
                }
                let (lo, hi) = pos.iter().fold((Vec3::INFINITY, Vec3::NEG_INFINITY), |(l, h), p| (l.min((*p).into()), h.max((*p).into())));
                boxes.push((n.index(), lo, hi));
                tris += idx.len() / 3;
                prims.push(Prim {
                    node: n.index(),
                    mat: pr.material().index().unwrap_or(mats.len() - 1),
                    n: idx.len() as u32,
                    idx: gpu.buffer(bytemuck::cast_slice(&idx), wgpu::BufferUsages::INDEX),
                    verts: gpu.buffer(bytemuck::cast_slice(&v), wgpu::BufferUsages::VERTEX | wgpu::BufferUsages::COPY_DST),
                    morph: if moves.is_empty() { None } else { Some(Morph { base: v, moves }) },
                });
            }
        }
        if prims.is_empty() {
            return Err("There is no solid shape in this file.".into());
        }

        let mut clips = Vec::new();
        let an = names(g.animations().map(|a| a.name()), "Pose");
        for a in g.animations() {
            let (mut tracks, mut dur) = (Vec::new(), 0f32);
            for c in a.channels() {
                let r = c.reader(get);
                let (Some(times), Some(out)) = (r.read_inputs(), r.read_outputs()) else { continue };
                let times: Vec<f32> = times.collect();
                if times.is_empty() {
                    continue;
                }
                dur = dur.max(*times.last().unwrap());
                let how = match c.sampler().interpolation() {
                    gltf::animation::Interpolation::Step => 0,
                    gltf::animation::Interpolation::Linear => 1,
                    gltf::animation::Interpolation::CubicSpline => 2,
                };
                use gltf::animation::util::ReadOutputs as O;
                let (path, vals): (u8, Vec<f32>) = match out {
                    O::Translations(i) => (0, i.flatten().collect()),
                    O::Rotations(i) => (1, i.into_f32().flatten().collect()),
                    O::Scales(i) => (2, i.flatten().collect()),
                    O::MorphTargetWeights(i) => (3, i.into_f32().collect()),
                };
                let wide = vals.len() / times.len() / if how == 2 { 3 } else { 1 };
                if wide == 0 {
                    continue;
                }
                tracks.push(Track { node: c.target().node().index(), path, times, vals, wide, how });
            }
            clips.push(Clip { name: an[a.index()].clone(), dur: dur.max(0.001), tracks });
        }

        let mut m = Model { nodes, order, mats, clips, skins, prims, centre: Vec3::ZERO, radius: 1.0, tris };
        let g0 = m.globals(None, 0.0, None).0;
        let (mut lo, mut hi) = (Vec3::INFINITY, Vec3::NEG_INFINITY);
        for (n, a, b) in boxes {
            let t = match m.nodes[n].skin {
                Some(s) if !m.skins[s].joints.is_empty() => g0[m.skins[s].joints[0]] * m.skins[s].inv[0],
                _ => g0[n],
            };
            for i in 0..8 {
                let c = Vec3::new(if i & 1 > 0 { a.x } else { b.x }, if i & 2 > 0 { a.y } else { b.y }, if i & 4 > 0 { a.z } else { b.z });
                let q = t.transform_point3(c);
                lo = lo.min(q);
                hi = hi.max(q);
            }
        }
        m.centre = (lo + hi) / 2.0;
        m.radius = ((hi - lo).length() / 2.0).max(1e-4);
        Ok(m)
    }

    /// Where every part is at `t` seconds of a pose, plus the user's own changes; and shape-key amounts.
    fn globals(&self, clip: Option<&Clip>, t: f32, own: Option<(&Layer, i32)>) -> (Vec<Mat4>, Vec<Vec<f32>>) {
        let mut trs: Vec<(Vec3, Quat, Vec3)> = self.nodes.iter().map(|n| (n.t, n.r, n.s)).collect();
        let mut w: Vec<Vec<f32>> = self.nodes.iter().map(|n| n.weights.clone()).collect();
        if let Some(c) = clip {
            let t = t.rem_euclid(c.dur);
            for k in &c.tracks {
                let i = k.times.partition_point(|x| *x <= t).saturating_sub(1);
                let j = (i + 1).min(k.times.len() - 1);
                let gap = k.times[j] - k.times[i];
                let f = if gap > 0.0 { ((t - k.times[i]) / gap).clamp(0.0, 1.0) } else { 0.0 };
                let at = |a: usize, slot: usize| {
                    let p = if k.how == 2 { (a * 3 + slot) * k.wide } else { a * k.wide };
                    &k.vals[p..p + k.wide]
                };
                let mix = |x: usize| match k.how {
                    0 => at(i, 0)[x],
                    2 => {
                        let (f2, f3) = (f * f, f * f * f);
                        at(i, 1)[x] * (2.0 * f3 - 3.0 * f2 + 1.0)
                            + at(i, 2)[x] * gap * (f3 - 2.0 * f2 + f)
                            + at(j, 1)[x] * (3.0 * f2 - 2.0 * f3)
                            + at(j, 0)[x] * gap * (f3 - f2)
                    }
                    _ => at(i, 0)[x] * (1.0 - f) + at(j, 0)[x] * f,
                };
                match k.path {
                    0 => trs[k.node].0 = Vec3::new(mix(0), mix(1), mix(2)),
                    2 => trs[k.node].2 = Vec3::new(mix(0), mix(1), mix(2)),
                    1 => {
                        trs[k.node].1 = if k.how == 1 {
                            let q = |a: &[f32]| Quat::from_xyzw(a[0], a[1], a[2], a[3]);
                            q(at(i, 0)).slerp(q(at(j, 0)), f).normalize()
                        } else {
                            Quat::from_xyzw(mix(0), mix(1), mix(2), mix(3)).normalize()
                        }
                    }
                    _ => w[k.node] = (0..k.wide).map(mix).collect(),
                }
            }
        }
        let mut g = vec![Mat4::IDENTITY; self.nodes.len()];
        for &i in &self.order {
            let (mut t, mut r, mut s) = trs[i];
            if let Some((l, at)) = own {
                let n = &self.nodes[i].name;
                let md = l.model.as_ref();
                let touched = md.is_some_and(|m| m.parts.contains_key(n))
                    || l.keys.keys().any(|k| k.strip_prefix("p:").and_then(|k| k.rsplit_once(':')).is_some_and(|(p, _)| p == n));
                if touched {
                    let v = |f: &str| l.val(&format!("p:{n}:{f}"), at);
                    t += Vec3::new(v("tx"), v("ty"), v("tz")) * self.radius / 100.0;
                    r *= Quat::from_euler(EulerRot::XYZ, v("rx").to_radians(), v("ry").to_radians(), v("rz").to_radians());
                    s *= v("s").max(0.001);
                }
            }
            let local = Mat4::from_scale_rotation_translation(s, r, t);
            g[i] = match self.nodes[i].parent {
                Some(p) => g[p] * local,
                None => local,
            };
        }
        (g, w)
    }
}

pub fn towards(yaw: f32, pitch: f32) -> Vec3 {
    let (sy, cy) = yaw.to_radians().sin_cos();
    let (sp, cp) = pitch.to_radians().sin_cos();
    Vec3::new(sy * cp, sp, cy * cp)
}

/// Camera distance that shows the whole model.
pub fn away(radius: f32, fov: f32, dist: f32, aspect: f32) -> f32 {
    radius * 0.86 / (fov.to_radians() / 2.0).sin() * dist.max(0.05) / aspect.min(1.0)
}

fn linear(c: u8) -> f32 {
    let v = c as f32 / 255.0;
    if v <= 0.04045 { v / 12.92 } else { ((v + 0.055) / 1.055).powf(2.4) }
}

/// One model layer on the card: its picture, and what is needed to draw it again.
pub struct Shot {
    model: Arc<Model>,
    src: String,
    pub out: Tex,
    msaa: wgpu::TextureView,
    depth: wgpu::TextureView,
    frame: wgpu::Buffer,
    draws: wgpu::Buffer,
    bones: wgpu::Buffer,
    b0: wgpu::BindGroup,
    b1: wgpu::BindGroup,
    last: Vec<Vec<f32>>,
    done: Option<u64>,
}

impl Shot {
    pub fn new(gpu: &Gpu, model: Arc<Model>, src: &str, w: u32, h: u32) -> Shot {
        let p = pipes(gpu);
        let d = &gpu.device;
        let (w, h) = (w.max(1), h.max(1));
        let out = gpu.canvas(w, h);
        let t = |format, usage| {
            d.create_texture(&wgpu::TextureDescriptor {
                label: None,
                size: wgpu::Extent3d { width: w, height: h, depth_or_array_layers: 1 },
                mip_level_count: 1,
                sample_count: SAMPLES,
                dimension: wgpu::TextureDimension::D2,
                format,
                usage,
                view_formats: &[],
            })
            .create_view(&Default::default())
        };
        let keep = wgpu::TextureUsages::RENDER_ATTACHMENT | wgpu::TextureUsages::TRANSIENT_ATTACHMENT;
        let buf = |size: usize| {
            d.create_buffer(&wgpu::BufferDescriptor {
                label: None,
                size: size as u64,
                usage: wgpu::BufferUsages::UNIFORM | wgpu::BufferUsages::COPY_DST,
                mapped_at_creation: false,
            })
        };
        let (frame, draws, bones) = (buf(size_of::<Frame>()), buf(256 * model.prims.len().max(1)), buf(BONES * 64 * model.skins.len().max(1)));
        let b0 = d.create_bind_group(&wgpu::BindGroupDescriptor {
            label: None,
            layout: &p.g0,
            entries: &[
                wgpu::BindGroupEntry { binding: 0, resource: frame.as_entire_binding() },
                wgpu::BindGroupEntry { binding: 1, resource: wgpu::BindingResource::TextureView(&p.env) },
                wgpu::BindGroupEntry { binding: 2, resource: wgpu::BindingResource::Sampler(&p.trilinear) },
            ],
        });
        let part = |b: &'_ wgpu::Buffer, size: usize| {
            wgpu::BindingResource::Buffer(wgpu::BufferBinding {
                buffer: unsafe { &*(b as *const wgpu::Buffer) },
                offset: 0,
                size: std::num::NonZeroU64::new(size as u64),
            })
        };
        let b1 = d.create_bind_group(&wgpu::BindGroupDescriptor {
            label: None,
            layout: &p.g1,
            entries: &[
                wgpu::BindGroupEntry { binding: 0, resource: part(&draws, size_of::<Draw>()) },
                wgpu::BindGroupEntry { binding: 1, resource: part(&bones, BONES * 64) },
            ],
        });
        Shot {
            msaa: t(FORMAT, keep),
            depth: t(wgpu::TextureFormat::Depth24Plus, keep),
            last: vec![vec![]; model.prims.len()],
            model,
            src: src.into(),
            out,
            frame,
            draws,
            bones,
            b0,
            b1,
            done: None,
        }
    }

    pub fn fits(&self, w: u32, h: u32, src: &str) -> bool {
        self.out.w == w.max(1) && self.out.h == h.max(1) && self.src == src
    }

    pub fn draw(&mut self, gpu: &Gpu, enc: &mut wgpu::CommandEncoder, l: &Layer, at: i32, ms: i64) {
        let Some(md) = &l.model else { return };
        let m = self.model.clone();
        let p = pipes(gpu);
        let v = |k: &str| l.val(k, at);
        let clip = usize::try_from(md.clip).ok().and_then(|i| m.clips.get(i));
        let secs = if clip.is_some() { ms as f32 / 1000.0 * md.speed } else { 0.0 };
        let sig = {
            use std::hash::{Hash, Hasher};
            let mut h = std::collections::hash_map::DefaultHasher::new();
            (at, secs.to_bits(), md.clip, format!("{:?}{:?}", md.mats, md.parts)).hash(&mut h);
            for k in ["yaw", "pitch", "dist", "fov", "lyaw", "lpitch", "lpower", "amb"] {
                v(k).to_bits().hash(&mut h);
            }
            if !l.keys.is_empty() {
                format!("{:?}", l.keys).hash(&mut h);
            }
            h.finish()
        };
        if self.done == Some(sig) {
            return;
        }
        self.done = Some(sig);
        let (g, w) = m.globals(clip, secs, Some((l, at)));
        let aspect = self.out.w as f32 / self.out.h as f32;
        let fov = v("fov").clamp(5.0, 100.0);
        let far = away(m.radius, fov, v("dist"), aspect);
        let yaw = v("yaw");
        let eye = m.centre + towards(yaw, v("pitch").clamp(-89.0, 89.0)) * far;
        let (n, z) = ((far - m.radius * 3.0).max(far * 0.02), far + m.radius * 3.0);
        let f = 1.0 / (fov.to_radians() / 2.0).tan();
        let proj = Mat4::from_cols(
            Vec4::new(f / aspect, 0.0, 0.0, 0.0),
            Vec4::new(0.0, f, 0.0, 0.0),
            Vec4::new(0.0, 0.0, z / (n - z), -1.0),
            Vec4::new(0.0, 0.0, n * z / (n - z), 0.0),
        );
        let back = (eye - m.centre).normalize();
        let right = Vec3::Y.cross(back).normalize();
        let up = back.cross(right);
        let view = Mat4::from_cols(
            Vec4::new(right.x, up.x, back.x, 0.0),
            Vec4::new(right.y, up.y, back.y, 0.0),
            Vec4::new(right.z, up.z, back.z, 0.0),
            Vec4::new(-right.dot(eye), -up.dot(eye), -back.dot(eye), 1.0),
        );
        let sun = towards(yaw + v("lyaw"), v("lpitch"));
        let (sy, cy) = yaw.to_radians().sin_cos();
        let fr = Frame {
            vp: (proj * view).to_cols_array(),
            eye: eye.extend(1.0).to_array(),
            sun: [sun.x, sun.y, sun.z, 2.6 * v("lpower")],
            amb: [0.62 * v("amb"), sy, cy, (p.levels - 1) as f32],
            sh: p.sh,
        };
        gpu.queue.write_buffer(&self.frame, 0, bytemuck::bytes_of(&fr));
        for (i, s) in m.skins.iter().enumerate() {
            let j: Vec<[f32; 16]> = s.joints.iter().zip(&s.inv).map(|(j, inv)| (g[*j] * *inv).to_cols_array()).collect();
            gpu.queue.write_buffer(&self.bones, (i * BONES * 64) as u64, bytemuck::cast_slice(&j));
        }
        let shown = |mut i: usize| loop {
            if md.parts.get(&m.nodes[i].name).is_some_and(|p| !p.on) {
                return false;
            }
            match m.nodes[i].parent {
                Some(p) => i = p,
                None => return true,
            }
        };
        let mut order: Vec<(bool, f32, usize)> = Vec::with_capacity(m.prims.len());
        let mut bytes = vec![0u8; 256 * m.prims.len()];
        for (i, q) in m.prims.iter().enumerate() {
            if !shown(q.node) {
                continue;
            }
            let a = &m.mats[q.mat];
            let own = md.mats.get(&a.name);
            let mut base = a.base;
            if let Some(Ink(r, gg, b, _)) = own.and_then(|o| o.c) {
                base = [linear(r), linear(gg), linear(b), a.base[3]];
            }
            let t = g[q.node];
            let nm = Mat3::from_mat4(t).inverse().transpose();
            let dr = Draw {
                m: t.to_cols_array(),
                n: Mat4::from_mat3(nm).to_cols_array(),
                base,
                emit: [a.emit[0], a.emit[1], a.emit[2], a.cut],
                mr: [own.and_then(|o| o.m).unwrap_or(a.metal), own.and_then(|o| o.r).unwrap_or(a.rough), a.occ, a.normal],
                flags: [m.nodes[q.node].skin.is_some() as u8 as f32, a.unlit as u8 as f32, a.blend as u8 as f32, (a.normal > 0.0) as u8 as f32],
                uv0: [a.uv[0], a.uv[1], a.uv[2], 0.0],
                uv1: [a.uv[3], a.uv[4], a.uv[5], 0.0],
            };
            bytes[i * 256..i * 256 + size_of::<Draw>()].copy_from_slice(bytemuck::bytes_of(&dr));
            order.push((a.blend, -(t.w_axis.truncate() - eye).length(), i));
            if let Some(mo) = &q.morph {
                let k = &w[q.node];
                if self.last[i] != *k {
                    self.last[i] = k.clone();
                    let mut o = mo.base.clone();
                    for (amount, (dp, dn)) in k.iter().zip(&mo.moves) {
                        if *amount == 0.0 {
                            continue;
                        }
                        for (a, b) in o.iter_mut().zip(dp) {
                            a.p = (Vec3::from(a.p) + *b * *amount).into();
                        }
                        for (a, b) in o.iter_mut().zip(dn) {
                            a.n = (Vec3::from(a.n) + *b * *amount).into();
                        }
                    }
                    gpu.queue.write_buffer(&q.verts, 0, bytemuck::cast_slice(&o));
                }
            }
        }
        gpu.queue.write_buffer(&self.draws, 0, &bytes);
        order.sort_by(|a, b| a.0.cmp(&b.0).then(if a.0 { a.1.total_cmp(&b.1) } else { a.2.cmp(&b.2) }));
        let mut ps = enc.begin_render_pass(&wgpu::RenderPassDescriptor {
            label: Some("model"),
            color_attachments: &[Some(wgpu::RenderPassColorAttachment {
                view: &self.msaa,
                depth_slice: None,
                resolve_target: Some(&self.out.v),
                ops: wgpu::Operations { load: wgpu::LoadOp::Clear(wgpu::Color::TRANSPARENT), store: wgpu::StoreOp::Discard },
            })],
            depth_stencil_attachment: Some(wgpu::RenderPassDepthStencilAttachment {
                view: &self.depth,
                depth_ops: Some(wgpu::Operations { load: wgpu::LoadOp::Clear(1.0), store: wgpu::StoreOp::Discard }),
                stencil_ops: None,
            }),
            ..Default::default()
        });
        ps.set_bind_group(0, &self.b0, &[]);
        for (blend, _, i) in order {
            let q = &m.prims[i];
            let a = &m.mats[q.mat];
            let both = a.double || g[q.node].determinant() < 0.0;
            ps.set_pipeline(&p.pipes[(blend as usize) * 2 + both as usize]);
            ps.set_bind_group(1, &self.b1, &[(i * 256) as u32, (m.nodes[q.node].skin.unwrap_or(0) * BONES * 64) as u32]);
            ps.set_bind_group(2, &a.bind, &[]);
            ps.set_vertex_buffer(0, q.verts.slice(..));
            ps.set_index_buffer(q.idx.slice(..), wgpu::IndexFormat::Uint32);
            ps.draw_indexed(0..q.n, 0, 0..1);
        }
    }
}
