//! What Android calls. A mistake in here is written to the log and never closes the app.

use crate::{
    app::App,
    doc::{Doc, Ink},
    gpu::{FORMAT, Gpu},
    page::{self, Eye, Stage},
};
use jni::{
    JNIEnv,
    objects::{JByteBuffer, JIntArray, JObject, JString},
    sys::{jboolean, jdouble, jfloat, jint, jlong, jstring},
};
use ndk::native_window::NativeWindow;
use raw_window_handle::{AndroidDisplayHandle, HasWindowHandle, RawDisplayHandle};
use std::{
    panic::{AssertUnwindSafe, catch_unwind},
    path::{Path, PathBuf},
    sync::{
        Arc, Mutex,
        atomic::{AtomicBool, Ordering},
    },
};

static GPU: Mutex<Option<Arc<Gpu>>> = Mutex::new(None);
static GL: AtomicBool = AtomicBool::new(false);

/// One graphics device for everything: pages, wallpaper, small pictures.
fn gpu() -> Result<Arc<Gpu>, String> {
    let mut g = GPU.lock().unwrap_or_else(|e| e.into_inner());
    if let Some(x) = &*g
        && !x.lost.load(Ordering::Relaxed)
    {
        return Ok(x.clone());
    }
    let x = Arc::new(Gpu::open(Gpu::instance(GL.load(Ordering::Relaxed)), None)?);
    log::info!("graphics: {}", x.name());
    *g = Some(x.clone());
    Ok(x)
}

/// A window we draw into. It keeps Android's window alive for as long as it exists. Until it is [ready], every picture starts with another try to set it up.
struct Screen {
    surface: wgpu::Surface<'static>,
    conf: wgpu::SurfaceConfiguration,
    ready: bool,
    _window: NativeWindow,
}

impl Screen {
    fn new(g: &Gpu, window: NativeWindow, w: u32, h: u32) -> Result<Screen, String> {
        let raw = window.window_handle().map_err(|e| e.to_string())?.as_raw();
        // sound: the window outlives the surface, both live in this struct and the surface is dropped first
        let surface = unsafe {
            g.instance.create_surface_unsafe(wgpu::SurfaceTargetUnsafe::RawHandle {
                raw_display_handle: Some(RawDisplayHandle::Android(AndroidDisplayHandle::new())),
                raw_window_handle: raw,
            })
        }
        .map_err(|e| e.to_string())?;
        let caps = surface.get_capabilities(&g.adapter);
        let format = if caps.formats.contains(&FORMAT) { FORMAT } else { caps.formats.iter().copied().find(|f| !f.is_srgb()).ok_or("no picture format")? };
        let alpha = [wgpu::CompositeAlphaMode::Opaque, wgpu::CompositeAlphaMode::Inherit]
            .into_iter()
            .find(|a| caps.alpha_modes.contains(a))
            .unwrap_or(wgpu::CompositeAlphaMode::Auto);
        let conf = wgpu::SurfaceConfiguration {
            usage: wgpu::TextureUsages::RENDER_ATTACHMENT,
            format,
            color_space: Default::default(),
            width: w.max(1),
            height: h.max(1),
            present_mode: wgpu::PresentMode::Fifo,
            desired_maximum_frame_latency: 2,
            alpha_mode: alpha,
            view_formats: vec![],
        };
        let ready = g.window(&surface, &conf);
        Ok(Screen { surface, conf, ready, _window: window })
    }
    fn size(&mut self, w: u32, h: u32) {
        if (w, h) != (self.conf.width, self.conf.height) {
            self.conf.width = w.max(1);
            self.conf.height = h.max(1);
            self.ready = false;
        }
    }

    fn draw<R>(&mut self, g: &Gpu, f: impl FnOnce(&wgpu::TextureView) -> R) -> Option<R> {
        use wgpu::CurrentSurfaceTexture as C;
        for _ in 0..2 {
            if !self.ready {
                self.ready = g.window(&self.surface, &self.conf);
                if !self.ready {
                    return None;
                }
            }
            match self.surface.get_current_texture() {
                C::Success(t) | C::Suboptimal(t) => {
                    let v = t.texture.create_view(&Default::default());
                    let r = f(&v);
                    g.queue.present(t);
                    return Some(r);
                }
                C::Outdated | C::Lost => self.ready = false,
                _ => return None,
            }
        }
        None
    }
}

/// The pages of the app with the window they are shown in.
struct Pages {
    app: Option<App>,
    screen: Option<Screen>,
    files: PathBuf,
    words: String,
    icons: String,
    early: Vec<String>,
    scroll: Option<(Vec<PathBuf>, f32)>,
}

/// One playing project: the wallpaper, a measuring run or the side by side view.
#[derive(Default)]
struct Paper {
    gpu: Option<Arc<Gpu>>,
    screen: Option<Screen>,
    now: Option<Play>,
    before: Option<Play>,
}
struct Play {
    dir: PathBuf,
    stamp: u64,
    doc: Doc,
    stage: Stage,
}

fn safe<R>(name: &str, bad: R, f: impl FnOnce() -> Result<R, String>) -> R {
    match catch_unwind(AssertUnwindSafe(f)) {
        Ok(Ok(r)) => r,
        Ok(Err(e)) => {
            log::error!("{name}: {e}");
            bad
        }
        Err(p) => {
            let m = p.downcast_ref::<String>().cloned().or_else(|| p.downcast_ref::<&str>().map(|s| s.to_string())).unwrap_or_default();
            log::error!("{name} stopped: {m}");
            bad
        }
    }
}
fn text(env: &mut JNIEnv, s: &JString) -> Result<String, String> {
    env.get_string(s).map(Into::into).map_err(|e| e.to_string())
}
fn clock(env: &JNIEnv, a: &JIntArray) -> [i32; 6] {
    let mut n = [0; 6];
    let _ = env.get_int_array_region(a, 0, &mut n);
    n
}
fn window(env: &JNIEnv, s: &JObject) -> Option<NativeWindow> {
    if s.is_null() {
        return None;
    }
    unsafe { NativeWindow::from_surface(env.get_native_interface(), s.as_raw()) }
}
/// Android gives back the number we gave it; each object is only ever used by one thread.
fn at<'a, T>(p: jlong) -> Result<&'a mut T, String> {
    unsafe { (p as *mut T).as_mut() }.ok_or_else(|| "gone".into())
}

macro_rules! call { ($name:ident ( $($a:ident : $t:ty),* ) $(-> $r:ty)?, |$env:ident| $b:block) => {
    #[unsafe(no_mangle)] pub extern "system" fn $name<'l>(#[allow(unused_mut, unused_variables)] mut $env: JNIEnv<'l>, _this: JObject<'l>, $($a: $t),*) $(-> $r)? $b
} }

call!(Java_app_saltpaper_rust_Native_start(gl: jboolean) -> jboolean, |env| {
    android_logger::init_once(android_logger::Config::default().with_max_level(log::LevelFilter::Info).with_tag("Saltpaper"));
    std::panic::set_hook(Box::new(|i| log::error!("{i}"))); GL.store(gl != 0, Ordering::Relaxed); safe("start", 0, || gpu().map(|_| 1))
});
call!(Java_app_saltpaper_rust_Native_name() -> jstring, |env| { let n = safe("name", String::new(), || Ok(gpu()?.name())); env.new_string(n).map_or(std::ptr::null_mut(), |s| s.into_raw()) });

call!(Java_app_saltpaper_rust_Native_app(files: JString<'l>, words: JString<'l>, icons: JString<'l>) -> jlong, |env| { safe("app", 0, || {
    let p = Pages { app: None, screen: None, files: text(&mut env, &files)?.into(), words: text(&mut env, &words)?, icons: text(&mut env, &icons)?, early: vec![], scroll: None }; Ok(Box::into_raw(Box::new(p)) as jlong) }) });
call!(Java_app_saltpaper_rust_Native_appSurface(p: jlong, s: JObject<'l>, w: jint, h: jint, density: jfloat, top: jfloat, bottom: jfloat) -> jboolean, |env| { safe("surface", 0, || {
    let p: &mut Pages = at(p)?; if s.is_null() { p.screen = None; return Ok(1); }
    let g = gpu()?; if p.app.as_ref().is_some_and(|a| !Arc::ptr_eq(&a.gpu, &g)) { p.app = None; p.screen = None; }
    match &mut p.screen { Some(x) => x.size(w as u32, h as u32), None => p.screen = Some(Screen::new(&g, window(&env, &s).ok_or("no window")?, w as u32, h as u32)?) }
    let f = p.screen.as_ref().unwrap().conf.format; let a = p.app.get_or_insert_with(|| App::new(g, f, p.files.clone(), &p.words, &p.icons));
    (a.size, a.density, a.top, a.bottom) = ((w as u32, h as u32), density, top, bottom); if let Some(s) = p.scroll.take() { a.scroll = Some(s); } for e in p.early.drain(..) { a.event(&e); } Ok(1) }) });
call!(Java_app_saltpaper_rust_Native_appTouch(p: jlong, id: jint, phase: jint, held: jint, x: jfloat, y: jfloat), |env| { safe("touch", (), || { if let Some(a) = &mut at::<Pages>(p)?.app { a.touch(id, phase, held, x, y); } Ok(()) }) });
call!(Java_app_saltpaper_rust_Native_appEvent(p: jlong, json: JString<'l>), |env| { safe("event", (), || { let j = text(&mut env, &json)?; let p: &mut Pages = at(p)?; match &mut p.app { Some(a) => a.event(&j), None => p.early.push(j) } Ok(()) }) });
// gives the seconds until the next picture is wanted; less than nothing means the graphics card went away
call!(Java_app_saltpaper_rust_Native_appFrame(p: jlong, now: jdouble) -> jdouble, |env| { safe("frame", 0.1, || { let p: &mut Pages = at(p)?; let (Some(a), Some(s)) = (&mut p.app, &mut p.screen) else { return Ok(f64::INFINITY) }; let g = a.gpu.clone();
    if g.lost.load(Ordering::Relaxed) { p.app = None; p.screen = None; return Ok(-1.0); } Ok(s.draw(&g, |v| a.frame(v, now)).unwrap_or(0.05)) }) });
call!(Java_app_saltpaper_rust_Native_appSay(p: jlong) -> jstring, |env| { let s = safe("say", None, || Ok(at::<Pages>(p)?.app.as_mut().and_then(|a| a.out.pop_front()))); s.and_then(|s| env.new_string(s).ok()).map_or(std::ptr::null_mut(), |s| s.into_raw()) });
call!(Java_app_saltpaper_rust_Native_appScroll(p: jlong, pics: JString<'l>, y: jfloat), |env| { safe("scroll", (), || { let l = text(&mut env, &pics)?; let p: &mut Pages = at(p)?;
    match (&mut p.app, l.is_empty()) { (Some(a), true) => if let Some(s) = &mut a.scroll { s.1 = y; }, (_, true) => {} (_, false) => p.scroll = Some((l.lines().map(PathBuf::from).collect(), y)) } Ok(()) }) });
call!(Java_app_saltpaper_rust_Native_appEnd(p: jlong), |env| { safe("end", (), || { if p != 0 { drop(unsafe { Box::from_raw(p as *mut Pages) }); } Ok(()) }) });

call!(Java_app_saltpaper_rust_Native_paper() -> jlong, |env| { Box::into_raw(Box::new(Paper::default())) as jlong });
call!(Java_app_saltpaper_rust_Native_paperSurface(p: jlong, s: JObject<'l>, w: jint, h: jint) -> jboolean, |env| { safe("paper surface", 0, || { let p: &mut Paper = at(p)?; if s.is_null() { p.screen = None; return Ok(1); } let g = gpu()?;
    if p.gpu.as_ref().is_some_and(|o| !Arc::ptr_eq(o, &g)) { p.screen = None; p.now = None; p.before = None; } p.gpu = Some(g.clone()); p.screen = None; p.screen = Some(Screen::new(&g, window(&env, &s).ok_or("no window")?, w as u32, h as u32)?); Ok(1) }) });
call!(Java_app_saltpaper_rust_Native_paperLoad(p: jlong, dir: JString<'l>) -> jboolean, |env| { safe("load", 0, || { let dir = PathBuf::from(text(&mut env, &dir)?); let p: &mut Paper = at(p)?; let f = dir.join("project.json"); let stamp = crate::app::changed(&f);
    // the last two designs stay ready, so home and lock screen can change over at once
    if p.before.as_ref().is_some_and(|b| b.dir == dir && b.stamp == stamp) { std::mem::swap(&mut p.now, &mut p.before); }
    if p.now.as_ref().is_none_or(|n| n.dir != dir || n.stamp != stamp) { let doc = Doc::parse(&std::fs::read_to_string(&f).map_err(|e| e.to_string())?)?; let new = Play { stage: Stage::new(&dir), dir, stamp, doc }; if let Some(o) = p.now.replace(new) && o.dir != p.now.as_ref().unwrap().dir { p.before = Some(o); } }
    Ok(p.now.as_ref().is_some_and(|n| n.doc.moves()) as jboolean) }) });
call!(Java_app_saltpaper_rust_Native_paperFrame(p: jlong, ms: jlong, now: JIntArray<'l>) -> jint, |env| { safe("paper frame", 0, || { let n = clock(&env, &now); let p: &mut Paper = at(p)?; let (Some(g), Some(s), Some(d)) = (&p.gpu, &mut p.screen, &mut p.now) else { return Ok(0) };
    if g.lost.load(Ordering::Relaxed) { p.screen = None; p.now = None; p.before = None; return Ok(-1); } let (size, f) = ((s.conf.width, s.conf.height), s.conf.format);
    Ok(s.draw(g, |v| { let mut e = g.device.create_command_encoder(&Default::default()); let eye = Eye::cover(&d.doc, size.0 as f32, size.1 as f32); d.stage.draw(g, &mut e, v, f, size, &d.doc, ms, d.doc.wrap(ms), eye, &n, Ink(255, 255, 255, 255), None); g.submit([e.finish()]); }).is_some() as jint) }) });
call!(Java_app_saltpaper_rust_Native_paperEnd(p: jlong), |env| { safe("paper end", (), || { if p != 0 { drop(unsafe { Box::from_raw(p as *mut Paper) }); } Ok(()) }) });

call!(Java_app_saltpaper_rust_Native_picture(dir: JString<'l>, doc: JString<'l>, w: jint, h: jint, ms: jlong, now: JIntArray<'l>, out: JByteBuffer<'l>) -> jboolean, |env| { safe("picture", 0, || { let n = clock(&env, &now); let d = Doc::parse(&text(&mut env, &doc)?)?; let dir = text(&mut env, &dir)?;
    let p = page::picture(&*gpu()?, Path::new(&dir), &d, w as u32, h as u32, ms, &n)?; let (a, len) = (env.get_direct_buffer_address(&out).map_err(|e| e.to_string())?, env.get_direct_buffer_capacity(&out).map_err(|e| e.to_string())?);
    if len < p.px.len() { return Err("small buffer".into()); } unsafe { std::ptr::copy_nonoverlapping(p.px.as_ptr(), a, p.px.len()); } Ok(1) }) });
