//! The graphics card: opening it, flat pictures, and reading a finished picture back.

use crate::raster::Pic;
use wgpu::util::DeviceExt;

pub const FORMAT: wgpu::TextureFormat = wgpu::TextureFormat::Rgba8Unorm;

pub struct Gpu {
    pub instance: wgpu::Instance,
    pub adapter: wgpu::Adapter,
    pub device: wgpu::Device,
    pub queue: wgpu::Queue,
    pub smooth: wgpu::Sampler,
    /// keeps the corners of big pixels
    pub sharp: wgpu::Sampler,
    pub white: Tex,
    pub three: std::sync::OnceLock<crate::model::Pipes>,
    /// itself, for work on other threads
    pub me: std::sync::OnceLock<std::sync::Weak<Gpu>>,
    /// set when the phone took the graphics card away: everything has to be made again
    pub lost: std::sync::Arc<std::sync::atomic::AtomicBool>,
    quad: [[std::sync::OnceLock<wgpu::RenderPipeline>; 5]; 2],
    quad_layout: wgpu::BindGroupLayout,
    video: std::sync::OnceLock<wgpu::RenderPipeline>,
    /// shared by everyone who hands work over, held alone while a window is set up
    turn: std::sync::RwLock<()>,
}

pub struct Tex {
    pub t: wgpu::Texture,
    pub v: wgpu::TextureView,
    pub bind: wgpu::BindGroup,
    pub w: u32,
    pub h: u32,
}

/// One flat picture (or a colour fade) somewhere on the target, already in clip space.
#[repr(C)]
#[derive(Clone, Copy, bytemuck::Pod, bytemuck::Zeroable)]
pub struct Quad {
    pub m: [f32; 4],
    pub at: [f32; 2],
    pub o: f32,
    /// 1 = no picture but a fade from c0 to c1
    pub fade: f32,
    pub uv: [f32; 4],
    pub c0: [f32; 4],
    pub c1: [f32; 4],
    /// width, height and round corners in pixels of the target (corners below 0 = the picture has its own soft edge), and the number of the way it is mixed
    pub size: [f32; 4],
    /// from a place on the target to a place on the mask
    pub mm: [f32; 4],
    /// the rest of that, then 1 + how round its corners are when there is a mask (else 0), as a part of its width, and of its height
    pub ma: [f32; 4],
}

/// How a quad is put on what is already there. The first four are done by the graphics card itself, `Read` needs a copy of what lies behind.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Mix {
    Over,
    Add,
    Multiply,
    Screen,
    Read,
}
/// Every way of mixing, in the order of their numbers in the shader (1 = the first).
pub const MIXES: [&str; 16] =
    ["multiply", "screen", "add", "overlay", "darken", "lighten", "dodge", "burn", "hard", "soft", "difference", "exclusion", "hue", "saturation", "color", "luminosity"];

const QUAD: &str = r#"
struct V {
  @builtin(position) p: vec4f, @location(0) uv: vec2f, @location(1) c: vec4f, @location(2) k: vec2f,
  @location(3) q: vec2f, @location(4) @interpolate(flat) size: vec4f, @location(5) mu: vec4f
}
@vertex fn vs(@builtin(vertex_index) i: u32, @location(0) m: vec4f, @location(1) at: vec4f, @location(2) uv: vec4f, @location(3) c0: vec4f, @location(4) c1: vec4f,
  @location(5) size: vec4f, @location(6) mm: vec4f, @location(7) ma: vec4f) -> V {
  let q = vec2f(f32(i & 1u), f32(i >> 1u)); let u = q - 0.5; var o: V;
  o.p = vec4f(m.x * u.x + m.y * u.y + at.x, m.z * u.x + m.w * u.y + at.y, 0.0, 1.0);
  o.uv = mix(uv.xy, uv.zw, q); o.c = mix(c0, c1, q.y); o.k = at.zw; o.q = u; o.size = size;
  o.mu = vec4f(mm.x * o.p.x + mm.y * o.p.y + ma.x, mm.z * o.p.x + mm.w * o.p.y + ma.y, ma.z, ma.w);
  return o;
}
@group(0) @binding(0) var t: texture_2d<f32>; @group(0) @binding(1) var s: sampler;
@group(1) @binding(0) var tm: texture_2d<f32>; @group(1) @binding(1) var sm: sampler;
fn shade(v: V) -> vec4f {
  let a = textureSample(t, s, v.uv) * v.k.x;
  let n = fract(52.9829189 * fract(dot(v.p.xy, vec2f(0.06711056, 0.00583715)))) - 0.5;
  let c = clamp(v.c + vec4f(n / 255.0) * step(0.001, v.c.a), vec4f(0.0), vec4f(1.0));
  var o = select(a, vec4f(min(c.rgb, vec3f(c.a)), c.a), v.k.y > 0.5);
  let mask = textureSample(tm, sm, v.mu.xy).a;
  let mr = max(vec2f(v.mu.z - 1.0, v.mu.w), vec2f(1e-5));
  let md = length(max(abs(v.mu.xy - 0.5) - 0.5 + mr, vec2f(0.0)) / mr) - 1.0; let mw = max(fwidth(md), 1e-5);
  if (v.mu.z > 0.5) { let i = step(vec2f(0.0), v.mu.xy) * step(v.mu.xy, vec2f(1.0)); o *= mask * i.x * i.y * clamp(0.5 - md / mw, 0.0, 1.0); }
  if (v.size.z >= 0.0) {
    let h = v.size.xy * 0.5; let r = min(v.size.z, min(h.x, h.y));
    let p = abs(v.q * (v.size.xy + 2.0)) - h + r;
    o *= clamp(0.5 - (length(max(p, vec2f(0.0))) + min(max(p.x, p.y), 0.0) - r), 0.0, 1.0);
  }
  return o;
}
@fragment fn fs(v: V) -> @location(0) vec4f { return shade(v); }

@group(2) @binding(0) var tb: texture_2d<f32>; @group(2) @binding(1) var sb: sampler;
fn lum(c: vec3f) -> f32 { return dot(c, vec3f(0.3, 0.59, 0.11)); }
fn sat(c: vec3f) -> f32 { return max(c.r, max(c.g, c.b)) - min(c.r, min(c.g, c.b)); }
fn with_lum(c: vec3f, l: f32) -> vec3f {
  let d = c + (l - lum(c)); let y = lum(d); let lo = min(d.r, min(d.g, d.b)); let hi = max(d.r, max(d.g, d.b)); var o = d;
  if (lo < 0.0) { o = y + (o - y) * y / max(y - lo, 1e-5); }
  if (hi > 1.0) { o = y + (o - y) * (1.0 - y) / max(hi - y, 1e-5); }
  return o;
}
fn with_sat(c: vec3f, s: f32) -> vec3f { let lo = min(c.r, min(c.g, c.b)); return (c - lo) * s / max(sat(c), 1e-5); }
fn hard(b: f32, s: f32) -> f32 { return select(1.0 - 2.0 * (1.0 - b) * (1.0 - s), 2.0 * b * s, s <= 0.5); }
fn soft(b: f32, s: f32) -> f32 {
  let d = select(sqrt(b), ((16.0 * b - 12.0) * b + 4.0) * b, b <= 0.25);
  return select(b + (2.0 * s - 1.0) * (d - b), b - (1.0 - 2.0 * s) * b * (1.0 - b), s <= 0.5);
}
fn dodge(b: f32, s: f32) -> f32 { if (b <= 0.0) { return 0.0; } if (s >= 1.0) { return 1.0; } return min(1.0, b / (1.0 - s)); }
fn burn(b: f32, s: f32) -> f32 { if (b >= 1.0) { return 1.0; } if (s <= 0.0) { return 0.0; } return 1.0 - min(1.0, (1.0 - b) / s); }
fn both(m: i32, b: vec3f, s: vec3f) -> vec3f {
  switch m {
    case 1: { return b * s; }
    case 2: { return b + s - b * s; }
    case 3: { return min(b + s, vec3f(1.0)); }
    case 4: { return vec3f(hard(s.r, b.r), hard(s.g, b.g), hard(s.b, b.b)); }
    case 5: { return min(b, s); }
    case 6: { return max(b, s); }
    case 7: { return vec3f(dodge(b.r, s.r), dodge(b.g, s.g), dodge(b.b, s.b)); }
    case 8: { return vec3f(burn(b.r, s.r), burn(b.g, s.g), burn(b.b, s.b)); }
    case 9: { return vec3f(hard(b.r, s.r), hard(b.g, s.g), hard(b.b, s.b)); }
    case 10: { return vec3f(soft(b.r, s.r), soft(b.g, s.g), soft(b.b, s.b)); }
    case 11: { return abs(b - s); }
    case 12: { return b + s - 2.0 * b * s; }
    case 13: { return with_lum(with_sat(s, sat(b)), lum(b)); }
    case 14: { return with_lum(with_sat(b, sat(s)), lum(b)); }
    case 15: { return with_lum(s, lum(b)); }
    case 16: { return with_lum(b, lum(s)); }
    default: { return s; }
  }
}
@fragment fn mixed(v: V) -> @location(0) vec4f {
  let s = shade(v); let b = textureLoad(tb, vec2i(v.p.xy), 0);
  let cs = s.rgb / max(s.a, 1e-4); let cb = b.rgb / max(b.a, 1e-4);
  let c = (1.0 - b.a) * s.rgb + (1.0 - s.a) * b.rgb + s.a * b.a * both(i32(v.size.w + 0.5), clamp(cb, vec3f(0.0), vec3f(1.0)), clamp(cs, vec3f(0.0), vec3f(1.0)));
  return vec4f(c, s.a + b.a * (1.0 - s.a));
}"#;

/// The picture of a clip: brightness and colours as the decoder gives them, turned into an ordinary picture in one go.
pub struct Video {
    y: wgpu::Texture,
    uv: wgpu::Texture,
    ubo: wgpu::Buffer,
    bind: wgpu::BindGroup,
    size: (u32, u32),
    turn: u32,
    look: crate::clip::Look,
    pub out: Tex,
}
impl Video {
    pub fn fits(&self, f: &crate::clip::Frame, turn: u32) -> bool {
        self.size == (f.w, f.h) && self.turn == turn
    }
}

const VIDEO: &str = r#"
struct U { r: vec4f, g: vec4f, b: vec4f, k: vec4f }
@group(0) @binding(0) var ty: texture_2d<f32>; @group(0) @binding(1) var tc: texture_2d<f32>;
@group(0) @binding(2) var s: sampler; @group(0) @binding(3) var<uniform> u: U;
struct V { @builtin(position) p: vec4f, @location(0) q: vec2f }
@vertex fn vs(@builtin(vertex_index) i: u32) -> V {
  let q = vec2f(f32(i & 1u), f32(i >> 1u)); let t = i32(u.k.y + 0.5); var o: V;
  o.p = vec4f(q.x * 2.0 - 1.0, 1.0 - q.y * 2.0, 0.0, 1.0); o.q = q;
  if (t == 1) { o.q = vec2f(q.y, 1.0 - q.x); }
  if (t == 2) { o.q = vec2f(1.0) - q; }
  if (t == 3) { o.q = vec2f(1.0 - q.y, q.x); }
  return o;
}
fn pq(e: vec3f) -> vec3f {
  let p = pow(e, vec3f(1.0 / 78.84375));
  return pow(max(p - vec3f(0.8359375), vec3f(0.0)) / (vec3f(18.8515625) - 18.6875 * p), vec3f(1.0 / 0.1593017578125)) * (10000.0 / 203.0);
}
fn hlg(e: vec3f) -> vec3f {
  let l = select((exp((e - vec3f(0.55991073)) / 0.17883277) + vec3f(0.28466892)) / 12.0, e * e / 3.0, e <= vec3f(0.5));
  return l * pow(max(dot(l, vec3f(0.2627, 0.6780, 0.0593)), 1e-4), 0.2) * (1000.0 / 203.0);
}
@fragment fn fs(v: V) -> @location(0) vec4f {
  let c = vec4f(textureSample(ty, s, v.q).r, textureSample(tc, s, v.q).rg, 1.0);
  var o = clamp(vec3f(dot(u.r, c), dot(u.g, c), dot(u.b, c)), vec3f(0.0), vec3f(1.0));
  if (u.k.x > 0.5) {
    var l = select(hlg(o), pq(o), u.k.x > 1.5);
    l = max(vec3f(dot(l, vec3f(1.6605, -0.5876, -0.0728)), dot(l, vec3f(-0.1246, 1.1329, -0.0083)), dot(l, vec3f(-0.0182, -0.1006, 1.1187))), vec3f(0.0));
    let m = max(l.r, max(l.g, l.b));
    if (m > 0.6) { l *= (0.6 + 0.4 * (1.0 - exp(-(m - 0.6) / 0.4))) / m; }
    o = select(1.055 * pow(l, vec3f(1.0 / 2.4)) - vec3f(0.055), 12.92 * l, l <= vec3f(0.0031308));
  }
  return vec4f(o, 1.0);
}"#;

/// The numbers that turn brightness and colour into red, green and blue.
pub fn mixing(l: crate::clip::Look, turn: u32) -> [f32; 16] {
    let (r, b) = [(0.299f32, 0.114f32), (0.2126, 0.0722), (0.2627, 0.0593)][l.matrix.min(2) as usize];
    let g = 1.0 - r - b;
    let (yk, yo, ck, co) = if l.full { (1.0, 0.0, 1.0, -128.0 / 255.0) } else { (255.0 / 219.0, -16.0 / 219.0, 255.0 / 224.0, -128.0 / 224.0) };
    let (rv, bu) = (2.0 * (1.0 - r), 2.0 * (1.0 - b));
    let (gu, gv) = (bu * b / g, rv * r / g);
    #[rustfmt::skip]
    let m = [
        yk, 0.0, rv * ck, yo + rv * co,
        yk, -gu * ck, -gv * ck, yo - (gu + gv) * co,
        yk, bu * ck, 0.0, yo + bu * co,
        l.curve as f32, (turn / 90 % 4) as f32, 0.0, 0.0,
    ];
    m
}

/// A drawing mistake must not close the app: it is written down and the frame goes on.
fn log_error(e: &str) {
    log::error!("graphics: {e}");
    if cfg!(not(target_os = "android")) {
        eprintln!("graphics: {e}");
    }
}

fn backends(gl: bool) -> wgpu::Backends {
    if gl { wgpu::Backends::GL } else { wgpu::Backends::VULKAN }
}

impl Gpu {
    pub fn instance(gl: bool) -> wgpu::Instance {
        wgpu::Instance::new(wgpu::InstanceDescriptor {
            backends: backends(gl),
            flags: wgpu::InstanceFlags::empty(),
            ..wgpu::InstanceDescriptor::new_without_display_handle()
        })
    }

    pub fn open(instance: wgpu::Instance, surface: Option<&wgpu::Surface<'_>>) -> Result<Gpu, String> {
        let adapter = pollster::block_on(instance.request_adapter(&wgpu::RequestAdapterOptions {
            power_preference: wgpu::PowerPreference::None,
            compatible_surface: surface,
            ..Default::default()
        }))
        .map_err(|e| e.to_string())?;
        let has = adapter.limits();
        let mut lim = wgpu::Limits::downlevel_defaults().using_resolution(has.clone());
        lim.max_texture_dimension_2d = has.max_texture_dimension_2d.min(8192);
        lim.max_buffer_size = has.max_buffer_size;
        let (device, queue) = pollster::block_on(adapter.request_device(&wgpu::DeviceDescriptor {
            label: None,
            required_limits: lim,
            memory_hints: wgpu::MemoryHints::MemoryUsage,
            ..Default::default()
        }))
        .map_err(|e| e.to_string())?;
        device.on_uncaptured_error(std::sync::Arc::new(|e| log_error(&e.to_string())));
        let lost = std::sync::Arc::new(std::sync::atomic::AtomicBool::new(false));
        let l = lost.clone();
        device.set_device_lost_callback(move |r, m| {
            if r != wgpu::DeviceLostReason::Destroyed {
                l.store(true, std::sync::atomic::Ordering::Relaxed);
                log_error(&format!("lost: {r:?} {m}"))
            }
        });
        let smooth = device.create_sampler(&wgpu::SamplerDescriptor { mag_filter: wgpu::FilterMode::Linear, min_filter: wgpu::FilterMode::Linear, ..Default::default() });
        let sharp = device.create_sampler(&Default::default());
        let quad_layout = device.create_bind_group_layout(&wgpu::BindGroupLayoutDescriptor {
            label: None,
            entries: &[
                wgpu::BindGroupLayoutEntry {
                    binding: 0,
                    visibility: wgpu::ShaderStages::FRAGMENT,
                    count: None,
                    ty: wgpu::BindingType::Texture {
                        sample_type: wgpu::TextureSampleType::Float { filterable: true },
                        view_dimension: wgpu::TextureViewDimension::D2,
                        multisampled: false,
                    },
                },
                wgpu::BindGroupLayoutEntry {
                    binding: 1,
                    visibility: wgpu::ShaderStages::FRAGMENT,
                    count: None,
                    ty: wgpu::BindingType::Sampler(wgpu::SamplerBindingType::Filtering),
                },
            ],
        });
        let white = make(&device, &queue, &quad_layout, &smooth, 1, 1, Some(&[255; 4]), wgpu::TextureUsages::empty());
        Ok(Gpu {
            instance,
            adapter,
            device,
            queue,
            smooth,
            sharp,
            white,
            me: Default::default(),
            lost,
            three: Default::default(),
            quad: Default::default(),
            quad_layout,
            video: Default::default(),
            turn: Default::default(),
        })
    }

    /// The same, for everyone to share: long work such as reading a model can then go on beside the drawing.
    pub fn shared(self) -> std::sync::Arc<Gpu> {
        let g = std::sync::Arc::new(self);
        let _ = g.me.set(std::sync::Arc::downgrade(&g));
        g
    }

    /// All work goes to the graphics card through here, from whichever thread.
    pub fn submit(&self, work: impl IntoIterator<Item = wgpu::CommandBuffer>) {
        let _t = self.turn.read().unwrap_or_else(|e| e.into_inner());
        self.queue.submit(work);
    }

    /// Sets a window up for drawing. wgpu refuses that when another thread hands work over at the same moment (the app's page while the wallpaper starts), so those wait.
    /// False: it did not work, nothing may be drawn there, but it can be tried again.
    pub fn window(&self, s: &wgpu::Surface<'_>, c: &wgpu::SurfaceConfiguration) -> bool {
        let _t = self.turn.write().unwrap_or_else(|e| e.into_inner());
        let errors = self.device.push_error_scope(wgpu::ErrorFilter::Validation);
        s.configure(&self.device, c);
        pollster::block_on(errors.pop()).inspect(|e| log_error(&e.to_string())).is_none()
    }

    pub fn name(&self) -> String {
        let i = self.adapter.get_info();
        format!("{} ({:?})", i.name, i.backend)
    }

    pub fn tex(&self, p: &Pic) -> Tex {
        make(&self.device, &self.queue, &self.quad_layout, &self.smooth, p.w, p.h, Some(&p.px), wgpu::TextureUsages::empty())
    }

    /// A picture whose pixels stay square when it is drawn larger.
    pub fn tex_sharp(&self, p: &Pic) -> Tex {
        make(&self.device, &self.queue, &self.quad_layout, &self.sharp, p.w, p.h, Some(&p.px), wgpu::TextureUsages::empty())
    }

    /// An empty picture that can be drawn on.
    pub fn canvas(&self, w: u32, h: u32) -> Tex {
        make(&self.device, &self.queue, &self.quad_layout, &self.smooth, w.max(1), h.max(1), None, wgpu::TextureUsages::RENDER_ATTACHMENT | wgpu::TextureUsages::COPY_SRC)
    }

    /// Puts a small picture into a bigger one.
    pub fn patch(&self, t: &Tex, p: &Pic, x: u32, y: u32) {
        if p.w == 0 || p.h == 0 || x + p.w > t.w || y + p.h > t.h {
            return;
        }
        self.queue.write_texture(
            wgpu::TexelCopyTextureInfo { texture: &t.t, mip_level: 0, origin: wgpu::Origin3d { x, y, z: 0 }, aspect: wgpu::TextureAspect::All },
            &p.px,
            wgpu::TexelCopyBufferLayout { offset: 0, bytes_per_row: Some(p.w * 4), rows_per_image: None },
            wgpu::Extent3d { width: p.w, height: p.h, depth_or_array_layers: 1 },
        );
    }

    pub fn quad_pipe(&self, format: wgpu::TextureFormat, mix: Mix) -> &wgpu::RenderPipeline {
        self.quad[(format != FORMAT) as usize][mix as usize].get_or_init(|| {
            use wgpu::{BlendComponent as C, BlendFactor as F, BlendOperation::Add as Plus};
            let d = &self.device;
            let m = d.create_shader_module(wgpu::ShaderModuleDescriptor { label: Some("quad"), source: wgpu::ShaderSource::Wgsl(QUAD.into()) });
            let one = Some(&self.quad_layout);
            let two = [one, one, one];
            let l = d.create_pipeline_layout(&wgpu::PipelineLayoutDescriptor { label: None, bind_group_layouts: if mix == Mix::Read { &two } else { &two[..2] }, immediate_size: 0 });
            let c = |s, d| C { src_factor: s, dst_factor: d, operation: Plus };
            let over = c(F::One, F::OneMinusSrcAlpha);
            let blend = match mix {
                Mix::Over => Some(wgpu::BlendState { color: over, alpha: over }),
                Mix::Add => Some(wgpu::BlendState { color: c(F::One, F::One), alpha: over }),
                Mix::Multiply => Some(wgpu::BlendState { color: c(F::Dst, F::OneMinusSrcAlpha), alpha: over }),
                Mix::Screen => Some(wgpu::BlendState { color: c(F::One, F::OneMinusSrc), alpha: over }),
                Mix::Read => None,
            };
            d.create_render_pipeline(&wgpu::RenderPipelineDescriptor {
                label: Some("quad"),
                layout: Some(&l),
                vertex: wgpu::VertexState {
                    module: &m,
                    entry_point: Some("vs"),
                    compilation_options: Default::default(),
                    buffers: &[Some(wgpu::VertexBufferLayout {
                        array_stride: std::mem::size_of::<Quad>() as u64,
                        step_mode: wgpu::VertexStepMode::Instance,
                        attributes: &wgpu::vertex_attr_array![0 => Float32x4, 1 => Float32x4, 2 => Float32x4, 3 => Float32x4, 4 => Float32x4, 5 => Float32x4, 6 => Float32x4, 7 => Float32x4],
                    })],
                },
                primitive: wgpu::PrimitiveState { topology: wgpu::PrimitiveTopology::TriangleStrip, ..Default::default() },
                depth_stencil: None,
                multisample: Default::default(),
                fragment: Some(wgpu::FragmentState {
                    module: &m,
                    entry_point: Some(if mix == Mix::Read { "mixed" } else { "fs" }),
                    compilation_options: Default::default(),
                    targets: &[Some(wgpu::ColorTargetState { format, blend, write_mask: wgpu::ColorWrites::ALL })],
                }),
                multiview_mask: None,
                cache: None,
            })
        })
    }

    fn video_pipe(&self) -> &wgpu::RenderPipeline {
        self.video.get_or_init(|| {
            let m = self.device.create_shader_module(wgpu::ShaderModuleDescriptor { label: Some("video"), source: wgpu::ShaderSource::Wgsl(VIDEO.into()) });
            self.device.create_render_pipeline(&wgpu::RenderPipelineDescriptor {
                label: Some("video"),
                layout: None,
                vertex: wgpu::VertexState { module: &m, entry_point: Some("vs"), compilation_options: Default::default(), buffers: &[] },
                primitive: wgpu::PrimitiveState { topology: wgpu::PrimitiveTopology::TriangleStrip, ..Default::default() },
                depth_stencil: None,
                multisample: Default::default(),
                fragment: Some(wgpu::FragmentState {
                    module: &m,
                    entry_point: Some("fs"),
                    compilation_options: Default::default(),
                    targets: &[Some(wgpu::ColorTargetState { format: FORMAT, blend: None, write_mask: wgpu::ColorWrites::ALL })],
                }),
                multiview_mask: None,
                cache: None,
            })
        })
    }

    /// Room for the pictures of a clip that look like this one.
    pub fn video(&self, f: &crate::clip::Frame, turn: u32) -> Video {
        let tex = |w: u32, h: u32, format| {
            self.device.create_texture(&wgpu::TextureDescriptor {
                label: None,
                size: wgpu::Extent3d { width: w.max(1), height: h.max(1), depth_or_array_layers: 1 },
                mip_level_count: 1,
                sample_count: 1,
                dimension: wgpu::TextureDimension::D2,
                format,
                usage: wgpu::TextureUsages::TEXTURE_BINDING | wgpu::TextureUsages::COPY_DST,
                view_formats: &[],
            })
        };
        let (y, uv) = (tex(f.w, f.h, wgpu::TextureFormat::R8Unorm), tex(f.w / 2, f.h / 2, wgpu::TextureFormat::Rg8Unorm));
        let ubo = self.buffer(bytemuck::cast_slice(&mixing(f.look, turn)), wgpu::BufferUsages::UNIFORM | wgpu::BufferUsages::COPY_DST);
        let bind = self.device.create_bind_group(&wgpu::BindGroupDescriptor {
            label: None,
            layout: &self.video_pipe().get_bind_group_layout(0),
            entries: &[
                wgpu::BindGroupEntry { binding: 0, resource: wgpu::BindingResource::TextureView(&y.create_view(&Default::default())) },
                wgpu::BindGroupEntry { binding: 1, resource: wgpu::BindingResource::TextureView(&uv.create_view(&Default::default())) },
                wgpu::BindGroupEntry { binding: 2, resource: wgpu::BindingResource::Sampler(&self.smooth) },
                wgpu::BindGroupEntry { binding: 3, resource: ubo.as_entire_binding() },
            ],
        });
        let (w, h) = if turn % 180 == 90 { (f.h, f.w) } else { (f.w, f.h) };
        Video { y, uv, ubo, bind, size: (f.w, f.h), turn, look: f.look, out: self.canvas(w, h) }
    }

    /// Shows the next picture of a clip.
    pub fn feed(&self, enc: &mut wgpu::CommandEncoder, v: &mut Video, f: &crate::clip::Frame) {
        if f.y.len() < (f.w * f.h) as usize || f.uv.len() < (f.w / 2 * (f.h / 2) * 2) as usize || v.size != (f.w, f.h) {
            return;
        }
        if v.look != f.look {
            v.look = f.look;
            self.queue.write_buffer(&v.ubo, 0, bytemuck::cast_slice(&mixing(f.look, v.turn)));
        }
        let put = |t: &wgpu::Texture, px: &[u8], w: u32, h: u32, row: u32| {
            self.queue.write_texture(
                wgpu::TexelCopyTextureInfo { texture: t, mip_level: 0, origin: wgpu::Origin3d::ZERO, aspect: wgpu::TextureAspect::All },
                px,
                wgpu::TexelCopyBufferLayout { offset: 0, bytes_per_row: Some(row), rows_per_image: None },
                wgpu::Extent3d { width: w, height: h, depth_or_array_layers: 1 },
            )
        };
        put(&v.y, &f.y, f.w, f.h, f.w);
        put(&v.uv, &f.uv, f.w / 2, f.h / 2, f.w / 2 * 2);
        let mut p = enc.begin_render_pass(&wgpu::RenderPassDescriptor {
            label: Some("video"),
            color_attachments: &[Some(wgpu::RenderPassColorAttachment {
                view: &v.out.v,
                depth_slice: None,
                resolve_target: None,
                ops: wgpu::Operations { load: wgpu::LoadOp::Clear(wgpu::Color::BLACK), store: wgpu::StoreOp::Store },
            })],
            ..Default::default()
        });
        p.set_pipeline(self.video_pipe());
        p.set_bind_group(0, &v.bind, &[]);
        p.draw(0..4, 0..1);
    }

    /// Reads a canvas back as a picture (for thumbnails and widgets).
    pub fn read(&self, t: &Tex) -> Result<Pic, String> {
        let row = (t.w * 4).div_ceil(256) * 256;
        let buf = self.device.create_buffer(&wgpu::BufferDescriptor {
            label: None,
            size: (row * t.h) as u64,
            usage: wgpu::BufferUsages::COPY_DST | wgpu::BufferUsages::MAP_READ,
            mapped_at_creation: false,
        });
        let mut e = self.device.create_command_encoder(&Default::default());
        e.copy_texture_to_buffer(
            wgpu::TexelCopyTextureInfo { texture: &t.t, mip_level: 0, origin: wgpu::Origin3d::ZERO, aspect: wgpu::TextureAspect::All },
            wgpu::TexelCopyBufferInfo { buffer: &buf, layout: wgpu::TexelCopyBufferLayout { offset: 0, bytes_per_row: Some(row), rows_per_image: None } },
            wgpu::Extent3d { width: t.w, height: t.h, depth_or_array_layers: 1 },
        );
        self.submit([e.finish()]);
        let (tx, rx) = std::sync::mpsc::channel();
        buf.slice(..).map_async(wgpu::MapMode::Read, move |r| {
            let _ = tx.send(r);
        });
        self.device.poll(wgpu::PollType::wait_indefinitely()).map_err(|e| e.to_string())?;
        rx.recv().map_err(|e| e.to_string())?.map_err(|e| e.to_string())?;
        let all = buf.slice(..).get_mapped_range().map_err(|e| e.to_string())?;
        let mut px = Vec::with_capacity((t.w * t.h * 4) as usize);
        for y in 0..t.h {
            let a = (y * row) as usize;
            px.extend_from_slice(&all[a..a + (t.w * 4) as usize]);
        }
        Ok(Pic { w: t.w, h: t.h, px })
    }

    pub fn buffer(&self, bytes: &[u8], usage: wgpu::BufferUsages) -> wgpu::Buffer {
        self.device.create_buffer_init(&wgpu::util::BufferInitDescriptor { label: None, contents: bytes, usage })
    }
}

#[allow(clippy::too_many_arguments)]
fn make(d: &wgpu::Device, q: &wgpu::Queue, l: &wgpu::BindGroupLayout, s: &wgpu::Sampler, w: u32, h: u32, px: Option<&[u8]>, more: wgpu::TextureUsages) -> Tex {
    let desc = wgpu::TextureDescriptor {
        label: None,
        size: wgpu::Extent3d { width: w, height: h, depth_or_array_layers: 1 },
        mip_level_count: 1,
        sample_count: 1,
        dimension: wgpu::TextureDimension::D2,
        format: FORMAT,
        usage: wgpu::TextureUsages::TEXTURE_BINDING | wgpu::TextureUsages::COPY_DST | more,
        view_formats: &[],
    };
    let t = match px {
        Some(p) => d.create_texture_with_data(q, &desc, wgpu::util::TextureDataOrder::LayerMajor, p),
        None => d.create_texture(&desc),
    };
    let v = t.create_view(&Default::default());
    let bind = d.create_bind_group(&wgpu::BindGroupDescriptor {
        label: None,
        layout: l,
        entries: &[
            wgpu::BindGroupEntry { binding: 0, resource: wgpu::BindingResource::TextureView(&v) },
            wgpu::BindGroupEntry { binding: 1, resource: wgpu::BindingResource::Sampler(s) },
        ],
    });
    Tex { t, v, bind, w, h }
}
