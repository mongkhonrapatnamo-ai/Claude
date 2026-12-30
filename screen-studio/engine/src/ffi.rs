//! What Android calls. A mistake in here is written to the log and never closes the app.

use crate::{
    app::App,
    ask,
    doc::Ink,
    gpu::{FORMAT, Gpu},
    live,
    page::Target,
    paper::{Next, Paper, See},
};
use jni::{
    JNIEnv,
    objects::{JByteBuffer, JObject, JString},
    sys::{jboolean, jdouble, jfloat, jint, jlong, jstring},
};
use ndk::native_window::NativeWindow;
use raw_window_handle::{AndroidDisplayHandle, HasWindowHandle, RawDisplayHandle};
use std::{
    panic::{AssertUnwindSafe, catch_unwind},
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
    let x = Gpu::open(Gpu::instance(GL.load(Ordering::Relaxed)), None)?.shared();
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
#[derive(Default)]
struct Pages {
    app: Option<App>,
    screen: Option<Screen>,
    /// what was told before there was a window
    early: Vec<String>,
}

/// The wallpaper with its window.
struct Wall {
    gpu: Option<Arc<Gpu>>,
    screen: Option<Screen>,
    paper: Paper,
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
fn give(env: &mut JNIEnv, s: Option<String>) -> jstring {
    s.and_then(|s| env.new_string(s).ok()).map_or(std::ptr::null_mut(), |s| s.into_raw())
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
    std::panic::set_hook(Box::new(|i| log::error!("{i}")));
    GL.store(gl != 0, Ordering::Relaxed);
    1
});
// opening the graphics card takes a moment: it is done when somebody first needs it, or here
call!(Java_app_saltpaper_rust_Native_name() -> jstring, |env| {
    let n = safe("name", None, || Ok(Some(gpu()?.name())));
    give(&mut env, n)
});

// a question on a slip of JSON, the answer on another; {"error": …} when it did not work out
call!(Java_app_saltpaper_rust_Native_talk(json: JString<'l>) -> jstring, |env| {
    let a = safe("ask", None, || {
        let q: serde_json::Value = serde_json::from_str(&text(&mut env, &json)?).map_err(|e| e.to_string())?;
        Ok(Some(match ask::ask(&gpu, &q) {
            Ok(v) => v.to_string(),
            Err(e) => {
                log::warn!("{}: {e}", q["ask"]);
                serde_json::json!({"error": e}).to_string()
            }
        }))
    });
    give(&mut env, a)
});
// the dots of picture n that belongs to the plan `key`
call!(Java_app_saltpaper_rust_Native_pixels(key: jint, n: jint, out: JByteBuffer<'l>) -> jboolean, |env| {
    safe("pixels", 0, || {
        let to = env.get_direct_buffer_address(&out).map_err(|e| e.to_string())?;
        let room = env.get_direct_buffer_capacity(&out).map_err(|e| e.to_string())?;
        ask::with_pics(|p| {
            let pic = p.get(&(key as u32)).and_then(|v| v.get(n as usize)).ok_or("no such picture")?;
            if room < pic.px.len() {
                return Err("small buffer".into());
            }
            unsafe { std::ptr::copy_nonoverlapping(pic.px.as_ptr(), to, pic.px.len()) };
            Ok(1)
        })
    })
});

call!(Java_app_saltpaper_rust_Native_app() -> jlong, |env| { Box::into_raw(Box::new(Pages::default())) as jlong });
call!(Java_app_saltpaper_rust_Native_appSurface(p: jlong, s: JObject<'l>, w: jint, h: jint, density: jfloat, top: jfloat, bottom: jfloat) -> jboolean, |env| {
    safe("surface", 0, || {
        let p: &mut Pages = at(p)?;
        if s.is_null() {
            p.screen = None;
            return Ok(1);
        }
        let g = gpu()?;
        if p.app.as_ref().is_some_and(|a| !Arc::ptr_eq(&a.gpu, &g)) {
            (p.app, p.screen) = (None, None);
        }
        let (w, h) = (w as u32, h as u32);
        match &mut p.screen {
            Some(x) => x.size(w, h),
            None => p.screen = Some(Screen::new(&g, window(&env, &s).ok_or("no window")?, w, h)?),
        }
        let f = p.screen.as_ref().unwrap().conf.format;
        let a = p.app.get_or_insert_with(|| App::new(g, f));
        (a.size, a.density, a.top, a.bottom) = ((w, h), density, top, bottom);
        for e in p.early.drain(..) {
            a.event(&e);
        }
        Ok(1)
    })
});
call!(Java_app_saltpaper_rust_Native_appTouch(p: jlong, id: jint, phase: jint, held: jint, x: jfloat, y: jfloat), |env| {
    safe("touch", (), || {
        if let Some(a) = &mut at::<Pages>(p)?.app {
            a.touch(id, phase, held, x, y);
        }
        Ok(())
    })
});
call!(Java_app_saltpaper_rust_Native_appEvent(p: jlong, json: JString<'l>), |env| {
    safe("event", (), || {
        let j = text(&mut env, &json)?;
        let p: &mut Pages = at(p)?;
        match &mut p.app {
            Some(a) => a.event(&j),
            None => p.early.push(j),
        }
        Ok(())
    })
});
// gives the seconds until the next picture is wanted; less than nothing means the graphics card went away
call!(Java_app_saltpaper_rust_Native_appFrame(p: jlong, now: jdouble) -> jdouble, |env| {
    safe("frame", 0.1, || {
        let p: &mut Pages = at(p)?;
        let (Some(a), Some(s)) = (&mut p.app, &mut p.screen) else { return Ok(f64::INFINITY) };
        let g = a.gpu.clone();
        if g.lost.load(Ordering::Relaxed) {
            (p.app, p.screen) = (None, None);
            return Ok(-1.0);
        }
        Ok(s.draw(&g, |v| a.frame(v, now)).unwrap_or(0.05))
    })
});
call!(Java_app_saltpaper_rust_Native_appSay(p: jlong) -> jstring, |env| {
    let s = safe("say", None, || Ok(at::<Pages>(p)?.app.as_mut().and_then(|a| a.out.pop_front())));
    give(&mut env, s)
});
call!(Java_app_saltpaper_rust_Native_appEnd(p: jlong), |env| {
    safe("end", (), || {
        if p != 0 {
            drop(unsafe { Box::from_raw(p as *mut Pages) });
        }
        Ok(())
    })
});

call!(Java_app_saltpaper_rust_Native_paper() -> jlong, |env| {
    Box::into_raw(Box::new(Wall { gpu: None, screen: None, paper: Paper::new(ask::home().files) })) as jlong
});
call!(Java_app_saltpaper_rust_Native_paperSurface(p: jlong, s: JObject<'l>, w: jint, h: jint) -> jboolean, |env| {
    safe("paper surface", 0, || {
        let p: &mut Wall = at(p)?;
        p.screen = None;
        if s.is_null() {
            return Ok(1);
        }
        let g = gpu()?;
        if p.gpu.as_ref().is_some_and(|o| !Arc::ptr_eq(o, &g)) {
            p.paper = Paper::new(ask::home().files);
        }
        p.gpu = Some(g.clone());
        p.screen = Some(Screen::new(&g, window(&env, &s).ok_or("no window")?, w as u32, h as u32)?);
        Ok(1)
    })
});
// gives the milliseconds until the next picture is wanted; -1: the graphics card went away, -2: the picture did not come out, -3: not before something changes
call!(Java_app_saltpaper_rust_Native_paperFrame(p: jlong, locked: jboolean, up: jlong, saver: jboolean) -> jlong, |env| {
    safe("paper frame", -2, || {
        let p: &mut Wall = at(p)?;
        let (Some(g), Some(s)) = (&p.gpu, &mut p.screen) else { return Ok(-2) };
        if g.lost.load(Ordering::Relaxed) {
            (p.screen, p.gpu) = (None, None);
            return Ok(-1);
        }
        let (size, format) = ((s.conf.width, s.conf.height), s.conf.format);
        let (see, facts) = (See { locked: locked != 0, up, saver: saver != 0 }, live::facts());
        let paper = &mut p.paper;
        let n = s.draw(g, |v| {
            let to = Target { view: v, format, size, clear: Ink::WHITE, clip: None };
            paper.frame(g, &to, see, &facts)
        });
        Ok(match n {
            Some(Next::In(n)) => n.max(1),
            Some(Next::Sleep) => -3,
            None => -2,
        })
    })
});
// out of sight: gets ready what the other screen will show; 1 = done
call!(Java_app_saltpaper_rust_Native_paperAhead(p: jlong, locked: jboolean) -> jboolean, |env| {
    safe("paper ahead", 1, || {
        let p: &mut Wall = at(p)?;
        let (Some(g), Some(s)) = (&p.gpu, &p.screen) else { return Ok(1) };
        if g.lost.load(Ordering::Relaxed) {
            return Ok(1);
        }
        Ok(p.paper.ahead(g, (s.conf.width, s.conf.height), locked != 0, &live::facts()) as jboolean)
    })
});
// nobody has looked for a while: decoders and big pictures go back
call!(Java_app_saltpaper_rust_Native_paperRest(p: jlong), |env| {
    safe("paper rest", (), || {
        at::<Wall>(p)?.paper.rest();
        Ok(())
    })
});
call!(Java_app_saltpaper_rust_Native_paperEnd(p: jlong), |env| {
    safe("paper end", (), || {
        if p != 0 {
            drop(unsafe { Box::from_raw(p as *mut Wall) });
        }
        Ok(())
    })
});
