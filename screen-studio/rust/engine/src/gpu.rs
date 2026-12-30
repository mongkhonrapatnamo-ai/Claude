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
    pub white: Tex,
    pub three: std::sync::OnceLock<crate::model::Pipes>,
    /// set when the phone took the graphics card away: everything has to be made again
    pub lost: std::sync::Arc<std::sync::atomic::AtomicBool>,
    quad: [std::sync::OnceLock<wgpu::RenderPipeline>; 2],
    quad_layout: wgpu::BindGroupLayout,
    /// shared by everyone who hands work over, held alone while a window is set up
    turn: std::sync::RwLock<()>,
}

pub struct Tex { pub t: wgpu::Texture, pub v: wgpu::TextureView, pub bind: wgpu::BindGroup, pub w: u32, pub h: u32 }

/// One flat picture (or a colour fade) somewhere on the target, already in clip space.
#[repr(C)]
#[derive(Clone, Copy, bytemuck::Pod, bytemuck::Zeroable)]
pub struct Quad { pub m: [f32; 4], pub at: [f32; 2], pub o: f32, pub fade: f32, pub uv: [f32; 4], pub c0: [f32; 4], pub c1: [f32; 4] }

const QUAD: &str = r#"
struct V { @builtin(position) p: vec4f, @location(0) uv: vec2f, @location(1) c: vec4f, @location(2) k: vec2f }
@vertex fn vs(@builtin(vertex_index) i: u32, @location(0) m: vec4f, @location(1) at: vec4f, @location(2) uv: vec4f, @location(3) c0: vec4f, @location(4) c1: vec4f) -> V {
  let q = vec2f(f32(i & 1u), f32(i >> 1u)); let u = q - 0.5; var o: V;
  o.p = vec4f(m.x * u.x + m.y * u.y + at.x, m.z * u.x + m.w * u.y + at.y, 0.0, 1.0);
  o.uv = mix(uv.xy, uv.zw, q); o.c = mix(c0, c1, q.y); o.k = at.zw; return o;
}
@group(0) @binding(0) var t: texture_2d<f32>; @group(0) @binding(1) var s: sampler;
@fragment fn fs(v: V) -> @location(0) vec4f {
  let a = textureSample(t, s, v.uv) * v.k.x;
  let n = fract(52.9829189 * fract(dot(v.p.xy, vec2f(0.06711056, 0.00583715)))) - 0.5;
  let c = clamp(v.c + vec4f(n / 255.0) * step(0.001, v.c.a), vec4f(0.0), vec4f(1.0));
  return select(a, vec4f(min(c.rgb, vec3f(c.a)), c.a), v.k.y > 0.5);
}"#;

/// A drawing mistake must not close the app: it is written down and the frame goes on.
fn log_error(e: &str) { log::error!("graphics: {e}"); if cfg!(not(target_os = "android")) { eprintln!("graphics: {e}"); } }

fn backends(gl: bool) -> wgpu::Backends { if gl { wgpu::Backends::GL } else { wgpu::Backends::VULKAN } }

impl Gpu {
    pub fn instance(gl: bool) -> wgpu::Instance {
        wgpu::Instance::new(wgpu::InstanceDescriptor { backends: backends(gl), flags: wgpu::InstanceFlags::empty(), ..wgpu::InstanceDescriptor::new_without_display_handle() })
    }

    pub fn open(instance: wgpu::Instance, surface: Option<&wgpu::Surface<'_>>) -> Result<Gpu, String> {
        let adapter = pollster::block_on(instance.request_adapter(&wgpu::RequestAdapterOptions {
            power_preference: wgpu::PowerPreference::None, compatible_surface: surface, ..Default::default() })).map_err(|e| e.to_string())?;
        let has = adapter.limits();
        let mut lim = wgpu::Limits::downlevel_defaults().using_resolution(has.clone());
        lim.max_texture_dimension_2d = has.max_texture_dimension_2d.min(8192);
        lim.max_buffer_size = has.max_buffer_size;
        let (device, queue) = pollster::block_on(adapter.request_device(&wgpu::DeviceDescriptor {
            label: None, required_limits: lim, memory_hints: wgpu::MemoryHints::MemoryUsage, ..Default::default() })).map_err(|e| e.to_string())?;
        device.on_uncaptured_error(std::sync::Arc::new(|e| log_error(&e.to_string())));
        let lost = std::sync::Arc::new(std::sync::atomic::AtomicBool::new(false)); let l = lost.clone();
        device.set_device_lost_callback(move |r, m| if r != wgpu::DeviceLostReason::Destroyed { l.store(true, std::sync::atomic::Ordering::Relaxed); log_error(&format!("lost: {r:?} {m}")) });
        let smooth = device.create_sampler(&wgpu::SamplerDescriptor { mag_filter: wgpu::FilterMode::Linear, min_filter: wgpu::FilterMode::Linear, ..Default::default() });
        let quad_layout = device.create_bind_group_layout(&wgpu::BindGroupLayoutDescriptor { label: None, entries: &[
            wgpu::BindGroupLayoutEntry { binding: 0, visibility: wgpu::ShaderStages::FRAGMENT, count: None,
                ty: wgpu::BindingType::Texture { sample_type: wgpu::TextureSampleType::Float { filterable: true }, view_dimension: wgpu::TextureViewDimension::D2, multisampled: false } },
            wgpu::BindGroupLayoutEntry { binding: 1, visibility: wgpu::ShaderStages::FRAGMENT, count: None, ty: wgpu::BindingType::Sampler(wgpu::SamplerBindingType::Filtering) }] });
        let white = make(&device, &queue, &quad_layout, &smooth, 1, 1, Some(&[255; 4]), wgpu::TextureUsages::empty());
        Ok(Gpu { instance, adapter, device, queue, smooth, white, lost, three: Default::default(), quad: Default::default(), quad_layout, turn: Default::default() })
    }

    /// All work goes to the graphics card through here, from whichever thread.
    pub fn submit(&self, work: impl IntoIterator<Item = wgpu::CommandBuffer>) { let _t = self.turn.read().unwrap_or_else(|e| e.into_inner()); self.queue.submit(work); }

    /// Sets a window up for drawing. wgpu refuses that when another thread hands work over at the same moment (the app's page while the wallpaper starts), so those wait.
    /// False: it did not work, nothing may be drawn there, but it can be tried again.
    pub fn window(&self, s: &wgpu::Surface<'_>, c: &wgpu::SurfaceConfiguration) -> bool {
        let _t = self.turn.write().unwrap_or_else(|e| e.into_inner()); let errors = self.device.push_error_scope(wgpu::ErrorFilter::Validation); s.configure(&self.device, c);
        pollster::block_on(errors.pop()).inspect(|e| log_error(&e.to_string())).is_none()
    }

    pub fn name(&self) -> String { let i = self.adapter.get_info(); format!("{} ({:?})", i.name, i.backend) }

    pub fn tex(&self, p: &Pic) -> Tex { make(&self.device, &self.queue, &self.quad_layout, &self.smooth, p.w, p.h, Some(&p.px), wgpu::TextureUsages::empty()) }

    /// An empty picture that can be drawn on.
    pub fn canvas(&self, w: u32, h: u32) -> Tex {
        make(&self.device, &self.queue, &self.quad_layout, &self.smooth, w.max(1), h.max(1), None, wgpu::TextureUsages::RENDER_ATTACHMENT | wgpu::TextureUsages::COPY_SRC)
    }

    /// Puts a small picture into a bigger one.
    pub fn patch(&self, t: &Tex, p: &Pic, x: u32, y: u32) {
        if p.w == 0 || p.h == 0 || x + p.w > t.w || y + p.h > t.h { return; }
        self.queue.write_texture(wgpu::TexelCopyTextureInfo { texture: &t.t, mip_level: 0, origin: wgpu::Origin3d { x, y, z: 0 }, aspect: wgpu::TextureAspect::All },
            &p.px, wgpu::TexelCopyBufferLayout { offset: 0, bytes_per_row: Some(p.w * 4), rows_per_image: None }, wgpu::Extent3d { width: p.w, height: p.h, depth_or_array_layers: 1 });
    }

    pub fn quad_pipe(&self, format: wgpu::TextureFormat) -> &wgpu::RenderPipeline {
        self.quad[(format != FORMAT) as usize].get_or_init(|| {
            let d = &self.device;
            let m = d.create_shader_module(wgpu::ShaderModuleDescriptor { label: Some("quad"), source: wgpu::ShaderSource::Wgsl(QUAD.into()) });
            let l = d.create_pipeline_layout(&wgpu::PipelineLayoutDescriptor { label: None, bind_group_layouts: &[Some(&self.quad_layout)], immediate_size: 0 });
            d.create_render_pipeline(&wgpu::RenderPipelineDescriptor { label: Some("quad"), layout: Some(&l),
                vertex: wgpu::VertexState { module: &m, entry_point: Some("vs"), compilation_options: Default::default(), buffers: &[Some(wgpu::VertexBufferLayout {
                    array_stride: std::mem::size_of::<Quad>() as u64, step_mode: wgpu::VertexStepMode::Instance,
                    attributes: &wgpu::vertex_attr_array![0 => Float32x4, 1 => Float32x4, 2 => Float32x4, 3 => Float32x4, 4 => Float32x4] })] },
                primitive: wgpu::PrimitiveState { topology: wgpu::PrimitiveTopology::TriangleStrip, ..Default::default() }, depth_stencil: None, multisample: Default::default(),
                fragment: Some(wgpu::FragmentState { module: &m, entry_point: Some("fs"), compilation_options: Default::default(),
                    targets: &[Some(wgpu::ColorTargetState { format, blend: Some(wgpu::BlendState::PREMULTIPLIED_ALPHA_BLENDING), write_mask: wgpu::ColorWrites::ALL })] }),
                multiview_mask: None, cache: None })
        })
    }

    /// Reads a canvas back as a picture (for thumbnails and widgets).
    pub fn read(&self, t: &Tex) -> Result<Pic, String> {
        let row = (t.w * 4).div_ceil(256) * 256;
        let buf = self.device.create_buffer(&wgpu::BufferDescriptor { label: None, size: (row * t.h) as u64, usage: wgpu::BufferUsages::COPY_DST | wgpu::BufferUsages::MAP_READ, mapped_at_creation: false });
        let mut e = self.device.create_command_encoder(&Default::default());
        e.copy_texture_to_buffer(wgpu::TexelCopyTextureInfo { texture: &t.t, mip_level: 0, origin: wgpu::Origin3d::ZERO, aspect: wgpu::TextureAspect::All },
            wgpu::TexelCopyBufferInfo { buffer: &buf, layout: wgpu::TexelCopyBufferLayout { offset: 0, bytes_per_row: Some(row), rows_per_image: None } },
            wgpu::Extent3d { width: t.w, height: t.h, depth_or_array_layers: 1 });
        self.submit([e.finish()]);
        let (tx, rx) = std::sync::mpsc::channel();
        buf.slice(..).map_async(wgpu::MapMode::Read, move |r| { let _ = tx.send(r); });
        self.device.poll(wgpu::PollType::wait_indefinitely()).map_err(|e| e.to_string())?;
        rx.recv().map_err(|e| e.to_string())?.map_err(|e| e.to_string())?;
        let all = buf.slice(..).get_mapped_range().map_err(|e| e.to_string())?;
        let mut px = Vec::with_capacity((t.w * t.h * 4) as usize);
        for y in 0..t.h { let a = (y * row) as usize; px.extend_from_slice(&all[a..a + (t.w * 4) as usize]); }
        Ok(Pic { w: t.w, h: t.h, px })
    }

    pub fn buffer(&self, bytes: &[u8], usage: wgpu::BufferUsages) -> wgpu::Buffer {
        self.device.create_buffer_init(&wgpu::util::BufferInitDescriptor { label: None, contents: bytes, usage })
    }
}

#[allow(clippy::too_many_arguments)]
fn make(d: &wgpu::Device, q: &wgpu::Queue, l: &wgpu::BindGroupLayout, s: &wgpu::Sampler, w: u32, h: u32, px: Option<&[u8]>, more: wgpu::TextureUsages) -> Tex {
    let desc = wgpu::TextureDescriptor { label: None, size: wgpu::Extent3d { width: w, height: h, depth_or_array_layers: 1 }, mip_level_count: 1, sample_count: 1,
        dimension: wgpu::TextureDimension::D2, format: FORMAT, usage: wgpu::TextureUsages::TEXTURE_BINDING | wgpu::TextureUsages::COPY_DST | more, view_formats: &[] };
    let t = match px { Some(p) => d.create_texture_with_data(q, &desc, wgpu::util::TextureDataOrder::LayerMajor, p), None => d.create_texture(&desc) };
    let v = t.create_view(&Default::default());
    let bind = d.create_bind_group(&wgpu::BindGroupDescriptor { label: None, layout: l, entries: &[
        wgpu::BindGroupEntry { binding: 0, resource: wgpu::BindingResource::TextureView(&v) }, wgpu::BindGroupEntry { binding: 1, resource: wgpu::BindingResource::Sampler(s) }] });
    Tex { t, v, bind, w, h }
}
