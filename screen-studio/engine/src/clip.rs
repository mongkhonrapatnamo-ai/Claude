//! Plays clips. The pictures come out of the phone's own decoder, on one thread for each clip, a little ahead of time.
//! Time here is endless and in millionths of a second: a clip of two seconds shows its beginning again at 2 000 000.

use std::{
    collections::VecDeque,
    path::{Path, PathBuf},
    sync::{Arc, Condvar, Mutex, MutexGuard},
    time::{Duration, Instant},
};

/// How the numbers of a picture become colours.
#[derive(Clone, Copy, Debug, PartialEq, Default)]
pub struct Look {
    /// 0 = BT.601, 1 = BT.709, 2 = BT.2020
    pub matrix: u8,
    pub full: bool,
    /// 0 = usual, 1 = HLG, 2 = PQ
    pub curve: u8,
}

/// One picture as the decoder gives it: brightness for every dot, colour for every second one across and down.
#[derive(Default)]
pub struct Frame {
    pub w: u32,
    pub h: u32,
    pub y: Vec<u8>,
    pub uv: Vec<u8>,
    pub at: i64,
    pub look: Look,
}

impl Frame {
    /// Its colour on the whole.
    pub fn mean(&self) -> crate::doc::Ink {
        let of = |v: &[u8], start: usize, step: usize| {
            let (mut s, mut n) = (0u64, 0u64);
            for c in v.iter().skip(start).step_by(step) {
                s += *c as u64;
                n += 1;
            }
            s as f32 / n.max(1) as f32 / 255.0
        };
        let c = [of(&self.y, 0, 97), of(&self.uv, 0, 38), of(&self.uv, 1, 38), 1.0];
        let m = crate::gpu::mixing(self.look, 0);
        let v = |i: usize| ((0..4).map(|j| m[i * 4 + j] * c[j]).sum::<f32>().clamp(0.0, 1.0) * 255.0).round() as u8;
        crate::doc::Ink(v(0), v(1), v(2), 255)
    }
}

/// Size as it is seen, how far the stored picture has to be turned for that (degrees, clockwise), and the length.
#[derive(Clone, Copy, Debug, PartialEq, Default)]
pub struct Info {
    pub w: u32,
    pub h: u32,
    pub turn: u32,
    pub ms: i64,
}

/// What of a file is wanted.
#[derive(Clone, Copy, Debug, PartialEq, Default)]
pub struct Want {
    /// the part that plays, in ms; `to` 0 = up to the end
    pub from: i64,
    pub to: i64,
    /// how many dots across and down it fills; (0, 0) = every dot is wanted
    pub room: (u32, u32),
    /// pictures closer together than this are left out (µs)
    pub gap: i64,
}

impl Want {
    /// Half the size is enough: the picture covers its room with dots to spare.
    fn half(&self, i: &Info) -> bool {
        self.room != (0, 0) && (self.room.0 as f32 / i.w as f32).max(self.room.1 as f32 / i.h as f32) <= 0.55
    }
}

trait Source {
    fn info(&self) -> Info;
    /// Goes on from this moment of the endless time.
    fn seek(&mut self, us: i64) -> Result<(), String>;
    /// The next picture; its buffers are taken from `old` when there are some.
    fn next(&mut self, old: Option<Frame>) -> Result<Frame, String>;
}

fn source(path: &Path, want: Want) -> Result<Box<dyn Source>, String> {
    #[cfg(target_os = "android")]
    return Ok(Box::new(phone::Reader::open(path, want)?));
    #[cfg(not(target_os = "android"))]
    Ok(Box::new(made::Made::open(path, want)?))
}
/// Size and length of a clip.
pub fn probe(path: &Path) -> Result<Info, String> {
    #[cfg(target_os = "android")]
    return phone::probe(path);
    #[cfg(not(target_os = "android"))]
    made::Made::open(path, Want::default()).map(|m| m.info())
}
/// Writes the clip again without its sound. The pictures stay as they are.
pub fn quiet(from: &Path, to: &Path) -> Result<(), String> {
    #[cfg(target_os = "android")]
    return phone::quiet(from, to);
    #[cfg(not(target_os = "android"))]
    std::fs::copy(from, to).map(|_| ()).map_err(|e| e.to_string())
}
/// Writes a clip: `new(path, w, h, µs between two pictures)`, then `put(picture, µs)` for each, then `finish(µs)`.
#[cfg(not(target_os = "android"))]
pub use made::Writer;
#[cfg(target_os = "android")]
pub use phone::Writer;
/// One picture of a clip, `ms` after its beginning.
pub fn still(path: &Path, ms: i64) -> Result<(Frame, Info), String> {
    let mut s = source(path, Want::default())?;
    let i = s.info();
    s.seek(ms.clamp(0, (i.ms - 100).max(0)) * 1000)?;
    Ok((s.next(None)?, i))
}

// ------------------------------------------------------------------------------------------------ playing

#[derive(Default)]
struct Inner {
    queue: VecDeque<Frame>,
    pool: Vec<Frame>,
    seek: Option<i64>,
    /// time of the picture that was given out last, and of the last one that was decoded
    shown: i64,
    ahead: i64,
    /// nothing was given out since the last jump
    fresh: bool,
    stop: bool,
    info: Option<Info>,
    error: Option<String>,
}
#[derive(Default)]
struct Shared {
    m: Mutex<Inner>,
    go: Condvar,
    done: Condvar,
}
impl Shared {
    fn lock(&self) -> MutexGuard<'_, Inner> {
        self.m.lock().unwrap_or_else(|e| e.into_inner())
    }
}

/// How many pictures lie ready.
const AHEAD: usize = 3;
/// A jump further than this starts the decoder anew there.
const FAR: i64 = 1_500_000;

pub struct Clip {
    sh: Arc<Shared>,
}

impl Clip {
    /// Opens the file on a thread of its own and begins at `us`.
    pub fn open(path: PathBuf, want: Want, us: i64) -> Clip {
        let sh = Arc::new(Shared::default());
        {
            let mut m = sh.lock();
            (m.seek, m.shown, m.ahead, m.fresh) = (Some(us), us, us, true);
        }
        let s = sh.clone();
        let r = std::thread::Builder::new().name("clip".into()).spawn(move || {
            if let Err(e) = run(&path, want, &s) {
                log::warn!("clip: {e}");
                s.lock().error = Some(e);
            }
            s.done.notify_all();
        });
        if let Err(e) = r {
            sh.lock().error = Some(e.to_string());
        }
        Clip { sh }
    }

    fn take(m: &mut Inner, us: i64) -> Option<Frame> {
        if !m.fresh && (us < m.shown - 100_000 || us > m.ahead + FAR) {
            m.seek = Some(us);
            (m.shown, m.ahead, m.fresh) = (us, us, true);
            let q: Vec<Frame> = m.queue.drain(..).collect();
            m.pool.extend(q);
        }
        let mut out: Option<Frame> = None;
        while m.seek.is_none() && m.queue.front().is_some_and(|f| f.at <= us || (m.fresh && out.is_none())) {
            let f = m.queue.pop_front();
            if let Some(o) = std::mem::replace(&mut out, f) {
                m.pool.push(o);
            }
        }
        if let Some(f) = &out {
            m.shown = f.at.max(m.shown.min(us));
            m.fresh = false;
        }
        out
    }
    /// The picture for this moment, if there is a newer one than the last that was given out.
    pub fn at(&self, us: i64) -> Option<Frame> {
        let f = Self::take(&mut self.sh.lock(), us);
        self.sh.go.notify_one();
        f
    }
    /// The same, but waits until there is one.
    pub fn wait(&self, us: i64, most: Duration) -> Option<Frame> {
        let end = Instant::now() + most;
        let mut m = self.sh.lock();
        loop {
            if let Some(f) = Self::take(&mut m, us) {
                self.sh.go.notify_one();
                return Some(f);
            }
            self.sh.go.notify_one();
            let left = end.saturating_duration_since(Instant::now());
            if m.error.is_some() || left.is_zero() {
                return None;
            }
            m = self.sh.done.wait_timeout(m, left).unwrap_or_else(|e| e.into_inner()).0;
        }
    }
    /// Buffers are used again.
    pub fn give_back(&self, f: Frame) {
        let mut m = self.sh.lock();
        if m.pool.len() < AHEAD {
            m.pool.push(f);
        }
    }
    pub fn info(&self) -> Option<Info> {
        self.sh.lock().info
    }
    pub fn error(&self) -> Option<String> {
        self.sh.lock().error.clone()
    }
}
impl Drop for Clip {
    fn drop(&mut self) {
        self.sh.lock().stop = true;
        self.sh.go.notify_all();
    }
}

fn run(path: &Path, want: Want, sh: &Shared) -> Result<(), String> {
    let mut s = source(path, want)?;
    sh.lock().info = Some(s.info());
    loop {
        let (seek, old) = {
            let mut m = sh.lock();
            while !m.stop && m.seek.is_none() && m.queue.len() >= AHEAD {
                m = sh.go.wait(m).unwrap_or_else(|e| e.into_inner());
            }
            if m.stop {
                return Ok(());
            }
            (m.seek.take(), m.pool.pop())
        };
        if let Some(us) = seek {
            s.seek(us)?;
        }
        let f = s.next(old)?;
        let mut m = sh.lock();
        // what was decoded for the old place is of no use after a jump
        if m.seek.is_none() {
            m.ahead = f.at;
            m.queue.push_back(f);
            sh.done.notify_all();
        } else {
            m.pool.push(f);
        }
    }
}

/// Where a moment of the endless time lies: which time round, and how far into the part that plays.
fn round(us: i64, len: i64) -> (i64, i64) {
    (us.div_euclid(len), us.rem_euclid(len))
}
/// The part of the file that plays, in µs.
fn part(want: &Want, ms: i64) -> (i64, i64) {
    let all = ms.max(1);
    let from = want.from.clamp(0, (all - 1).max(0));
    let to = if want.to > from { want.to.min(all) } else { all };
    (from * 1000, to.max(from + 1) * 1000)
}

// ------------------------------------------------------------------------------------------------ the phone's decoder

#[cfg(target_os = "android")]
mod phone {
    use super::{round, *};
    use ndk_sys::*;
    use std::{
        ffi::{CStr, CString},
        fs::File,
        os::fd::AsRawFd,
        ptr::{null, null_mut},
    };

    fn ok(s: media_status_t, what: &str) -> Result<(), String> {
        if s == media_status_t::AMEDIA_OK { Ok(()) } else { Err(format!("{what} ({})", s.0)) }
    }

    /// Opens files and finds the pictures in them.
    struct Extractor {
        x: *mut AMediaExtractor,
        _file: File,
    }
    impl Drop for Extractor {
        fn drop(&mut self) {
            unsafe { AMediaExtractor_delete(self.x) };
        }
    }
    struct Format(*mut AMediaFormat);
    impl Drop for Format {
        fn drop(&mut self) {
            unsafe { AMediaFormat_delete(self.0) };
        }
    }
    impl Format {
        fn int(&self, k: &CStr) -> Option<i32> {
            let mut v = 0;
            unsafe { AMediaFormat_getInt32(self.0, k.as_ptr(), &mut v) }.then_some(v)
        }
        fn long(&self, k: &CStr) -> Option<i64> {
            let mut v = 0;
            unsafe { AMediaFormat_getInt64(self.0, k.as_ptr(), &mut v) }.then_some(v)
        }
        fn text(&self, k: &CStr) -> Option<String> {
            let mut v = null();
            if !unsafe { AMediaFormat_getString(self.0, k.as_ptr(), &mut v) } || v.is_null() {
                return None;
            }
            Some(unsafe { CStr::from_ptr(v) }.to_string_lossy().into_owned())
        }
    }

    impl Extractor {
        fn open(path: &Path) -> Result<(Extractor, Format, String), String> {
            let file = File::open(path).map_err(|e| e.to_string())?;
            let len = file.metadata().map_err(|e| e.to_string())?.len();
            unsafe {
                let x = AMediaExtractor_new();
                if x.is_null() {
                    return Err("no reader for clips".into());
                }
                let e = Extractor { x, _file: file };
                ok(AMediaExtractor_setDataSourceFd(x, e._file.as_raw_fd(), 0, len as off64_t), "not a clip")?;
                for i in 0..AMediaExtractor_getTrackCount(x) {
                    let f = Format(AMediaExtractor_getTrackFormat(x, i));
                    if f.0.is_null() {
                        continue;
                    }
                    if let Some(m) = f.text(c"mime").filter(|m| m.starts_with("video/")) {
                        ok(AMediaExtractor_selectTrack(x, i), "track")?;
                        return Ok((e, f, m));
                    }
                }
            }
            Err("there are no pictures in this clip".into())
        }
        fn info(&self, f: &Format) -> Result<Info, String> {
            let (w, h) = (f.int(c"width").unwrap_or(0), f.int(c"height").unwrap_or(0));
            if !(2..=8192).contains(&w) || !(2..=8192).contains(&h) {
                return Err("size of the clip".into());
            }
            let turn = f.int(c"rotation-degrees").unwrap_or(0).rem_euclid(360) as u32 / 90 * 90;
            let ms = f.long(c"durationUs").unwrap_or(0) / 1000;
            let (w, h) = if turn % 180 == 90 { (h as u32, w as u32) } else { (w as u32, h as u32) };
            Ok(Info { w, h, turn, ms: if ms > 0 { ms } else { 1000 } })
        }
    }
    pub fn probe(path: &Path) -> Result<Info, String> {
        let (e, f, _) = Extractor::open(path)?;
        e.info(&f)
    }

    /// Copies only the pictures.
    pub fn quiet(from: &Path, to: &Path) -> Result<(), String> {
        let (e, f, mime) = Extractor::open(from)?;
        let i = e.info(&f)?;
        let out = File::options().read(true).write(true).create(true).truncate(true).open(to).map_err(|e| e.to_string())?;
        let web = mime.contains("vp8") || mime.contains("vp9") || mime.contains("vp09");
        unsafe {
            let m = AMediaMuxer_new(out.as_raw_fd(), if web { OutputFormat::AMEDIAMUXER_OUTPUT_FORMAT_WEBM } else { OutputFormat::AMEDIAMUXER_OUTPUT_FORMAT_MPEG_4 });
            if m.is_null() {
                return Err("no writer for clips".into());
            }
            let r = (|| {
                let t = AMediaMuxer_addTrack(m, f.0);
                if t < 0 {
                    return Err(format!("this kind of clip can't be written ({t})"));
                }
                ok(AMediaMuxer_setOrientationHint(m, i.turn as i32), "turn")?;
                ok(AMediaMuxer_start(m), "start")?;
                let mut buf = vec![0u8; f.int(c"max-input-size").unwrap_or(0).clamp(4 << 20, 32 << 20) as usize];
                let mut n = 0;
                loop {
                    let size = AMediaExtractor_readSampleData(e.x, buf.as_mut_ptr(), buf.len());
                    if size < 0 {
                        break;
                    }
                    let b = AMediaCodecBufferInfo { offset: 0, size: size as i32, presentationTimeUs: AMediaExtractor_getSampleTime(e.x), flags: AMediaExtractor_getSampleFlags(e.x) & 1 };
                    ok(AMediaMuxer_writeSampleData(m, t as usize, buf.as_ptr(), &b), "write")?;
                    n += 1;
                    AMediaExtractor_advance(e.x);
                }
                if n == 0 {
                    return Err("empty clip".to_string());
                }
                ok(AMediaMuxer_stop(m), "finish")
            })();
            AMediaMuxer_delete(m);
            r
        }
    }

    /// Makes an MP4 (H.264, no sound) with the phone's own encoder.
    pub struct Writer {
        codec: *mut AMediaCodec,
        muxer: *mut AMediaMuxer,
        _file: File,
        track: Option<usize>,
        w: u32,
        h: u32,
        /// how the encoder wants its rows: bytes from one to the next, rows from the brightness to the colours
        row: usize,
        rows: usize,
        /// the two colours lie apart, not side by side
        apart: bool,
    }
    impl Drop for Writer {
        fn drop(&mut self) {
            unsafe {
                self.let_go();
                AMediaMuxer_delete(self.muxer);
            }
        }
    }
    impl Writer {
        pub fn new(to: &Path, w: u32, h: u32, step: i64) -> Result<Writer, String> {
            let file = File::options().read(true).write(true).create(true).truncate(true).open(to).map_err(|e| e.to_string())?;
            let muxer = unsafe { AMediaMuxer_new(file.as_raw_fd(), OutputFormat::AMEDIAMUXER_OUTPUT_FORMAT_MPEG_4) };
            if muxer.is_null() {
                return Err("no writer for clips".into());
            }
            let mut me = Writer { codec: null_mut(), muxer, _file: file, track: None, w, h, row: w as usize, rows: h as usize, apart: false };
            // side by side is what nearly every phone takes; apart is the other usual way
            let mut why = String::new();
            for colours in [21, 19] {
                match unsafe { me.begin(colours, step) } {
                    Ok(()) => return Ok(me),
                    Err(e) => why = e,
                }
                unsafe { me.let_go() };
            }
            Err(why)
        }
        unsafe fn let_go(&mut self) {
            if !self.codec.is_null() {
                unsafe { AMediaCodec_delete(self.codec) };
                self.codec = null_mut();
            }
        }
        unsafe fn begin(&mut self, colours: i32, step: i64) -> Result<(), String> {
            unsafe {
                let f = Format(AMediaFormat_new());
                AMediaFormat_setString(f.0, c"mime".as_ptr(), c"video/avc".as_ptr());
                let rate = (1_000_000 / step.max(1)).max(1);
                let bits = (self.w as i64 * self.h as i64 * rate * 4 / 25).clamp(2_000_000, 24_000_000) as i32;
                let (w, h) = (self.w as i32, self.h as i32);
                for (k, v) in [
                    (c"width", w),
                    (c"height", h),
                    (c"color-format", colours),
                    (c"frame-rate", rate as i32),
                    (c"i-frame-interval", 1),
                    (c"bitrate", bits),
                    // BT.709, 16 to 235, the usual curve
                    (c"color-standard", 1),
                    (c"color-range", 2),
                    (c"color-transfer", 3),
                ] {
                    AMediaFormat_setInt32(f.0, k.as_ptr(), v);
                }
                self.codec = AMediaCodec_createEncoderByType(c"video/avc".as_ptr());
                if self.codec.is_null() {
                    return Err("this phone has no encoder for clips".into());
                }
                ok(AMediaCodec_configure(self.codec, f.0, null_mut(), null_mut(), AMEDIACODEC_CONFIGURE_FLAG_ENCODE as u32), "encoder")?;
                ok(AMediaCodec_start(self.codec), "start of the encoder")?;
                let i = Format(AMediaCodec_getInputFormat(self.codec));
                (self.row, self.rows, self.apart) = (self.w as usize, self.h as usize, colours == 19);
                if !i.0.is_null() {
                    self.row = i.int(c"stride").filter(|v| *v >= w).map_or(self.row, |v| v as usize);
                    self.rows = i.int(c"slice-height").filter(|v| *v >= h).map_or(self.rows, |v| v as usize);
                }
                Ok(())
            }
        }

        pub fn put(&mut self, p: &crate::raster::Pic, at: i64) -> Result<(), String> {
            let (w, h) = (self.w as usize, self.h as usize);
            let need = self.row * self.rows + self.row * (h / 2 - 1) + w;
            let (i, room) = self.room()?;
            if room.len() < need {
                return Err(format!("the encoder has room for {} bytes, not for {need}", room.len()));
            }
            let len = room.len().min(self.row * self.rows * 3 / 2);
            let (y, uv) = room.split_at_mut(self.row * self.rows);
            if self.apart {
                let mut both = vec![0; w * (h / 2)];
                crate::film::nv12(p, y, self.row, &mut both, w);
                let half = self.row / 2;
                let (u, v) = uv.split_at_mut(half * (self.rows / 2));
                for (n, line) in both.chunks_exact(w).enumerate() {
                    for (x, c) in line.as_chunks::<2>().0.iter().enumerate() {
                        (u[n * half + x], v[n * half + x]) = (c[0], c[1]);
                    }
                }
            } else {
                crate::film::nv12(p, y, self.row, uv, self.row);
            }
            unsafe { ok(AMediaCodec_queueInputBuffer(self.codec, i, 0, len, at as u64, 0), "encode") }
        }
        /// A free place for the next picture. Meanwhile what is finished goes into the file.
        fn room(&mut self) -> Result<(usize, &'static mut [u8]), String> {
            let begin = Instant::now();
            loop {
                self.drain(false)?;
                unsafe {
                    let i = AMediaCodec_dequeueInputBuffer(self.codec, 10_000);
                    if i >= 0 {
                        let mut n = 0;
                        let b = AMediaCodec_getInputBuffer(self.codec, i as usize, &mut n);
                        if b.is_null() {
                            return Err("input".into());
                        }
                        return Ok((i as usize, std::slice::from_raw_parts_mut(b, n)));
                    }
                }
                if begin.elapsed() > PATIENCE {
                    return Err("the encoder does not answer".into());
                }
            }
        }
        fn drain(&mut self, end: bool) -> Result<(), String> {
            let begin = Instant::now();
            loop {
                let mut i = AMediaCodecBufferInfo { offset: 0, size: 0, presentationTimeUs: 0, flags: 0 };
                let n = unsafe { AMediaCodec_dequeueOutputBuffer(self.codec, &mut i, if end { 10_000 } else { 0 }) };
                if n >= 0 {
                    unsafe {
                        let mut room = 0;
                        let b = AMediaCodec_getOutputBuffer(self.codec, n as usize, &mut room);
                        // the settings of the encoder came with the format already
                        if i.size > 0 && i.flags & AMEDIACODEC_BUFFER_FLAG_CODEC_CONFIG as u32 == 0 {
                            let t = self.track.ok_or("the encoder did not say what it makes")?;
                            ok(AMediaMuxer_writeSampleData(self.muxer, t, b, &i), "write")?;
                        }
                        ok(AMediaCodec_releaseOutputBuffer(self.codec, n as usize, false), "output")?;
                    }
                    if i.flags & AMEDIACODEC_BUFFER_FLAG_END_OF_STREAM as u32 != 0 {
                        return Ok(());
                    }
                } else if n == AMEDIACODEC_INFO_OUTPUT_FORMAT_CHANGED as isize {
                    if self.track.is_some() {
                        continue;
                    }
                    unsafe {
                        let f = Format(AMediaCodec_getOutputFormat(self.codec));
                        let t = AMediaMuxer_addTrack(self.muxer, f.0);
                        if t < 0 {
                            return Err(format!("this kind of clip can't be written ({t})"));
                        }
                        ok(AMediaMuxer_start(self.muxer), "start")?;
                        self.track = Some(t as usize);
                    }
                } else if n == AMEDIACODEC_INFO_TRY_AGAIN_LATER as isize {
                    if !end {
                        return Ok(());
                    }
                    if begin.elapsed() > PATIENCE {
                        return Err("the encoder does not finish".into());
                    }
                } else if n != AMEDIACODEC_INFO_OUTPUT_BUFFERS_CHANGED as isize {
                    return Err(format!("the encoder stopped ({n})"));
                }
            }
        }
        pub fn finish(mut self, end: i64) -> Result<(), String> {
            let (i, _) = self.room()?;
            unsafe { ok(AMediaCodec_queueInputBuffer(self.codec, i, 0, 0, end as u64, AMEDIACODEC_BUFFER_FLAG_END_OF_STREAM as u32), "end")? };
            self.drain(true)?;
            unsafe {
                AMediaCodec_stop(self.codec);
                ok(AMediaMuxer_stop(self.muxer), "finish")
            }
        }
    }
    /// The test phones are slow.
    const PATIENCE: Duration = Duration::from_secs(if cfg!(target_arch = "x86_64") { 60 } else { 8 });

    pub struct Reader {
        x: Extractor,
        info: Info,
        // in this order they are let go of: the decoder writes into the pictures
        codec: *mut AMediaCodec,
        images: *mut AImageReader,
        want: Want,
        from: i64,
        to: i64,
        /// Every time round gets its own range of time stamps, so that none comes twice: number and beginning in the endless time.
        rounds: VecDeque<(i64, i64)>,
        serial: i64,
        period: i64,
        start: i64,
        last: i64,
        look: Look,
        fed: u32,
    }
    unsafe impl Send for Reader {}
    impl Drop for Reader {
        fn drop(&mut self) {
            unsafe {
                if !self.codec.is_null() {
                    AMediaCodec_stop(self.codec);
                    AMediaCodec_delete(self.codec);
                }
                if !self.images.is_null() {
                    AImageReader_delete(self.images);
                }
            }
        }
    }

    const P010: i32 = 0x36;

    impl Reader {
        pub fn open(path: &Path, want: Want) -> Result<Reader, String> {
            let (x, f, mime) = Extractor::open(path)?;
            let info = x.info(&f)?;
            let (from, to) = part(&want, info.ms);
            let mut r = Reader {
                x,
                info,
                codec: null_mut(),
                images: null_mut(),
                want,
                from,
                to,
                rounds: VecDeque::new(),
                serial: -1,
                period: info.ms * 1000 + 1_000_000,
                start: 0,
                last: i64::MIN / 2,
                look: Look::default(),
                fed: 0,
            };
            r.colours(&f);
            let p = f.int(c"profile").unwrap_or(0);
            // pictures with more than 256 steps for each colour
            let ten = r.look.curve > 0 || (mime.contains("hevc") && p & 0x7002 != 0) || (mime.contains("vp9") && p & 0xF00C != 0) || (mime.contains("av01") && p & 0x7002 != 0);
            let first = r.begin(&f, &mime, if ten { P010 } else { 35 });
            if first.is_err() && ten {
                r.let_go();
                r.begin(&f, &mime, 35)?;
            } else {
                first?;
            }
            Ok(r)
        }
        fn let_go(&mut self) {
            unsafe {
                if !self.codec.is_null() {
                    AMediaCodec_delete(self.codec);
                }
                if !self.images.is_null() {
                    AImageReader_delete(self.images);
                }
            }
            (self.codec, self.images) = (null_mut(), null_mut());
        }
        fn begin(&mut self, f: &Format, mime: &str, format: i32) -> Result<(), String> {
            let (w, h) = (f.int(c"width").unwrap_or(0), f.int(c"height").unwrap_or(0));
            let m = CString::new(mime).map_err(|e| e.to_string())?;
            unsafe {
                self.codec = AMediaCodec_createDecoderByType(m.as_ptr());
                if self.codec.is_null() {
                    return Err(format!("this phone has no decoder for {mime}"));
                }
                ok(AImageReader_new(w, h, format, 4, &mut self.images), "room for pictures")?;
                let mut win = null_mut();
                ok(AImageReader_getWindow(self.images, &mut win), "window")?;
                ok(AMediaCodec_configure(self.codec, f.0, win, null_mut(), 0), "decoder")?;
                ok(AMediaCodec_start(self.codec), "start of the decoder")
            }
        }
        fn colours(&mut self, f: &Format) {
            let l = &mut self.look;
            match f.int(c"color-standard") {
                Some(1) => l.matrix = 1,
                Some(2 | 4) => l.matrix = 0,
                Some(6) => l.matrix = 2,
                _ if self.fed == 0 => l.matrix = (self.info.w * self.info.h >= 1280 * 700) as u8,
                _ => {}
            }
            if let Some(r) = f.int(c"color-range") {
                l.full = r == 1;
            }
            if let Some(t) = f.int(c"color-transfer") {
                l.curve = match t {
                    7 => 1,
                    6 => 2,
                    _ => 0,
                };
            }
        }

        /// The file is read from `from` again; the time stamps go on.
        fn turn_over(&mut self, base: i64, at: i64) -> Result<(), String> {
            self.serial += 1;
            self.rounds.push_back((self.serial, base));
            if self.rounds.len() > 8 {
                self.rounds.pop_front();
            }
            unsafe { ok(AMediaExtractor_seekTo(self.x.x, at, SeekMode::AMEDIAEXTRACTOR_SEEK_PREVIOUS_SYNC), "seek") }
        }
        fn feed(&mut self) -> Result<(), String> {
            loop {
                let (n, t) = unsafe {
                    let i = AMediaCodec_dequeueInputBuffer(self.codec, 0);
                    if i < 0 {
                        return Ok(());
                    }
                    let mut room = 0;
                    let b = AMediaCodec_getInputBuffer(self.codec, i as usize, &mut room);
                    if b.is_null() {
                        return Err("input".into());
                    }
                    let mut n = AMediaExtractor_readSampleData(self.x.x, b, room);
                    let mut t = AMediaExtractor_getSampleTime(self.x.x);
                    // pictures are not stored in the order they are seen: a few more are read before it begins again
                    if n < 0 || t > self.to + 300_000 {
                        let base = self.rounds.back().map_or(0, |r| r.1) + self.to - self.from;
                        self.turn_over(base, self.from)?;
                        n = AMediaExtractor_readSampleData(self.x.x, b, room);
                        t = AMediaExtractor_getSampleTime(self.x.x);
                        if n < 0 {
                            return Err("empty clip".into());
                        }
                    }
                    let stamp = self.serial * self.period + t.max(0);
                    ok(AMediaCodec_queueInputBuffer(self.codec, i as usize, 0, n as usize, stamp as u64, 0), "decode")?;
                    AMediaExtractor_advance(self.x.x);
                    (n, t)
                };
                let _ = (n, t);
                self.fed += 1;
            }
        }

        fn take(&mut self, stamp: i64, old: &mut Option<Frame>) -> Result<Option<Frame>, String> {
            let begin = Instant::now();
            loop {
                let mut img = null_mut();
                let s = unsafe { AImageReader_acquireNextImage(self.images, &mut img) };
                if s == media_status_t::AMEDIA_IMGREADER_NO_BUFFER_AVAILABLE {
                    if begin.elapsed() > Duration::from_millis(1500) {
                        return Ok(None);
                    }
                    std::thread::sleep(Duration::from_millis(1));
                    continue;
                }
                ok(s, "picture")?;
                let mut t = 0;
                unsafe { AImage_getTimestamp(img, &mut t) };
                let f = if t / 1000 + 5 < stamp { None } else { Some(unsafe { copy(img, self.want.half(&self.info), old.take().unwrap_or_default()) }) };
                unsafe { AImage_delete(img) };
                if let Some(f) = f {
                    return f.map(Some);
                }
            }
        }
    }

    impl Source for Reader {
        fn info(&self) -> Info {
            self.info
        }
        fn seek(&mut self, us: i64) -> Result<(), String> {
            let len = self.to - self.from;
            let (k, t) = round(us, len);
            self.start = us;
            self.last = i64::MIN / 2;
            self.turn_over(k * len, self.from + t)
        }
        fn next(&mut self, old: Option<Frame>) -> Result<Frame, String> {
            let mut old = old;
            let begin = Instant::now();
            loop {
                self.feed()?;
                let mut i = AMediaCodecBufferInfo { offset: 0, size: 0, presentationTimeUs: 0, flags: 0 };
                let n = unsafe { AMediaCodec_dequeueOutputBuffer(self.codec, &mut i, 8_000) };
                if n >= 0 {
                    let stamp = i.presentationTimeUs;
                    let (serial, t) = round(stamp, self.period);
                    let at = self.rounds.iter().find(|r| r.0 == serial).map(|r| r.1 + t - self.from);
                    let keep = at.filter(|a| (self.from..self.to).contains(&t) && *a >= self.start - 40_000 && *a >= self.last + self.want.gap.max(1));
                    unsafe { ok(AMediaCodec_releaseOutputBuffer(self.codec, n as usize, keep.is_some()), "output")? };
                    if let Some(at) = keep
                        && let Some(mut f) = self.take(stamp, &mut old)?
                    {
                        (f.at, f.look) = (at, self.look);
                        self.last = at;
                        return Ok(f);
                    }
                } else if n == AMEDIACODEC_INFO_OUTPUT_FORMAT_CHANGED as isize {
                    let f = Format(unsafe { AMediaCodec_getOutputFormat(self.codec) });
                    if !f.0.is_null() {
                        self.colours(&f);
                    }
                } else if n != AMEDIACODEC_INFO_TRY_AGAIN_LATER as isize && n != AMEDIACODEC_INFO_OUTPUT_BUFFERS_CHANGED as isize {
                    return Err(format!("the decoder stopped ({n})"));
                }
                if begin.elapsed() > Duration::from_secs(if cfg!(target_arch = "x86_64") { 60 } else { 8 }) {
                    return Err("the decoder does not answer".into());
                }
            }
        }
    }

    /// Copies one picture out of the decoder's memory.
    unsafe fn copy(img: *mut AImage, half: bool, mut f: Frame) -> Result<Frame, String> {
        unsafe {
            let mut c = AImageCropRect { left: 0, top: 0, right: 0, bottom: 0 };
            ok(AImage_getCropRect(img, &mut c), "part")?;
            let plane = |n: i32| -> Result<(*const u8, usize, usize, usize), String> {
                let (mut p, mut len, mut row, mut px) = (null_mut(), 0, 0, 0);
                ok(AImage_getPlaneData(img, n, &mut p, &mut len), "dots")?;
                ok(AImage_getPlaneRowStride(img, n, &mut row), "rows")?;
                ok(AImage_getPlanePixelStride(img, n, &mut px), "steps")?;
                Ok((p as *const u8, len as usize, row as usize, px as usize))
            };
            let (y, u, v) = (plane(0)?, plane(1)?, plane(2)?);
            let (l, t) = (c.left.max(0) as usize & !1, c.top.max(0) as usize & !1);
            let (w, h) = ((c.right - c.left).max(2) as usize & !1, (c.bottom - c.top).max(2) as usize & !1);
            // with ten bits for each colour a dot takes two bytes, and the upper one is enough
            let deep = y.3 == 2;
            let hi = deep as usize;
            let k = if half { 2 } else { 1 };
            let (ow, oh) = (w / k & !1, h / k & !1);
            if (t + h - 1) * y.2 + (l + w - 1) * y.3 + hi >= y.1 {
                return Err("picture is too small".into());
            }
            f.y.resize(ow * oh, 0);
            for j in 0..oh {
                let to = &mut f.y[j * ow..][..ow];
                let from = y.0.add((t + j * k) * y.2 + l * y.3);
                if k == 1 && !deep {
                    std::ptr::copy_nonoverlapping(from, to.as_mut_ptr(), ow);
                } else if k == 1 {
                    for (i, o) in to.iter_mut().enumerate() {
                        *o = *from.add(i * 2 + 1);
                    }
                } else {
                    let s = y.3;
                    let below = from.add(y.2);
                    for (i, o) in to.iter_mut().enumerate() {
                        let a = i * 2 * s + hi;
                        *o = ((*from.add(a) as u16 + *from.add(a + s) as u16 + *below.add(a) as u16 + *below.add(a + s) as u16 + 2) / 4) as u8;
                    }
                }
            }
            let (cw, ch) = (ow / 2, oh / 2);
            f.uv.resize(cw * ch * 2, 0);
            let end = |p: &(*const u8, usize, usize, usize)| (t / 2 + (ch - 1) * k) * p.2 + (l / 2 + (cw - 1) * k) * p.3 + hi;
            if end(&u) >= u.1 || end(&v) >= v.1 {
                return Err("colours are too small".into());
            }
            for j in 0..ch {
                let to = &mut f.uv[j * cw * 2..][..cw * 2];
                let (a, b) = (u.0.add((t / 2 + j * k) * u.2 + l / 2 * u.3), v.0.add((t / 2 + j * k) * v.2 + l / 2 * v.3));
                if k == 1 && !deep && u.3 == 2 && b == a.add(1) {
                    // the two colours lie side by side already
                    std::ptr::copy_nonoverlapping(a, to.as_mut_ptr(), cw * 2 - 1);
                    to[cw * 2 - 1] = *b.add((cw - 1) * 2);
                } else {
                    for i in 0..cw {
                        to[i * 2] = *a.add(i * k * u.3 + hi);
                        to[i * 2 + 1] = *b.add(i * k * v.3 + hi);
                    }
                }
            }
            (f.w, f.h) = (ow as u32, oh as u32);
            Ok(f)
        }
    }
}

// ------------------------------------------------------------------------------------------------ a clip for trying things out without a phone

#[cfg(not(target_os = "android"))]
mod made {
    use super::*;

    /// A file that only says how big and long a clip should be: `SALTCLIP {"w":320,"h":240,"ms":2000,"fps":25,"turn":0}`. A white bar walks across it from left to right.
    pub struct Made {
        info: Info,
        w: u32,
        h: u32,
        step: i64,
        from: i64,
        to: i64,
        want: Want,
        n: i64,
        last: i64,
    }
    impl Made {
        pub fn open(path: &Path, want: Want) -> Result<Made, String> {
            let b = std::fs::read(path).map_err(|e| e.to_string())?;
            let s = std::str::from_utf8(b.strip_prefix(b"SALTCLIP").ok_or("not a clip")?).map_err(|e| e.to_string())?;
            let j: serde_json::Value = serde_json::from_str(s).map_err(|e| e.to_string())?;
            let n = |k: &str, d: i64| j[k].as_i64().unwrap_or(d);
            let (w, h, turn, ms) = (n("w", 320) as u32, n("h", 240) as u32, n("turn", 0) as u32, n("ms", 2000));
            let (from, to) = part(&want, ms);
            let info = if turn % 180 == 90 { Info { w: h, h: w, turn, ms } } else { Info { w, h, turn, ms } };
            Ok(Made { info, w, h, step: 1_000_000 / n("fps", 25), from, to, want, n: 0, last: i64::MIN / 2 })
        }
    }
    /// Writes down what such a file has to say.
    pub struct Writer(PathBuf, u32, u32, i64);
    impl Writer {
        pub fn new(to: &Path, w: u32, h: u32, step: i64) -> Result<Writer, String> {
            Ok(Writer(to.into(), w, h, step))
        }
        pub fn put(&mut self, p: &crate::raster::Pic, _at: i64) -> Result<(), String> {
            if (p.w, p.h) == (self.1, self.2) { Ok(()) } else { Err("another size".into()) }
        }
        pub fn finish(self, end: i64) -> Result<(), String> {
            let j = serde_json::json!({"w": self.1, "h": self.2, "ms": end / 1000, "fps": 1_000_000 / self.3});
            std::fs::write(&self.0, format!("SALTCLIP {j}")).map_err(|e| e.to_string())
        }
    }
    impl Source for Made {
        fn info(&self) -> Info {
            self.info
        }
        fn seek(&mut self, us: i64) -> Result<(), String> {
            self.n = us.div_euclid(self.step);
            self.last = i64::MIN / 2;
            Ok(())
        }
        fn next(&mut self, old: Option<Frame>) -> Result<Frame, String> {
            let mut at = self.n * self.step;
            while at < self.last + self.want.gap {
                self.n += 1;
                at = self.n * self.step;
            }
            self.n += 1;
            self.last = at;
            let (_, t) = round(at, self.to - self.from);
            let k = if self.want.half(&self.info) { 2 } else { 1 };
            let (w, h) = (self.w / k & !1, self.h / k & !1);
            let mut f = old.unwrap_or_default();
            f.y.clear();
            f.uv.clear();
            let x = ((self.from + t) as f64 / (self.info.ms as f64 * 1000.0) * w as f64) as u32;
            for _ in 0..h {
                f.y.extend((0..w).map(|i| if i.abs_diff(x) <= w / 40 { 235 } else { 60 }));
            }
            // blue above, red below
            for j in 0..h / 2 {
                f.uv.extend((0..w / 2).flat_map(|_| if j < h / 4 { [170, 100] } else { [100, 180] }));
            }
            (f.w, f.h, f.at, f.look) = (w, h, at, Look { matrix: 1, full: false, curve: 0 });
            Ok(f)
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn bar(f: &Frame) -> f64 {
        f.y[..f.w as usize].iter().position(|v| *v > 200).unwrap_or(0) as f64 / f.w as f64
    }

    #[test]
    fn plays_round_and_round() {
        let p = std::env::temp_dir().join(format!("salt-clip-{}", std::process::id()));
        std::fs::write(&p, r#"SALTCLIP{"w":320,"h":200,"ms":2000,"fps":50,"turn":90}"#).unwrap();
        assert_eq!(probe(&p).unwrap(), Info { w: 200, h: 320, turn: 90, ms: 2000 });
        let c = Clip::open(p.clone(), Want { gap: 28_000, ..Default::default() }, 0);
        let long = Duration::from_secs(5);
        let mut seen = vec![];
        for us in (0..5_000_000).step_by(33_333) {
            let f = c.wait(us, Duration::from_millis(40));
            if let Some(f) = f {
                assert!(f.at <= us + 45_000, "{} {us}", f.at);
                seen.push(f.at);
                c.give_back(f);
            }
            std::thread::sleep(Duration::from_millis(1));
        }
        assert!(seen.len() > 60 && seen.windows(2).all(|w| w[1] - w[0] >= 28_000), "{seen:?}");
        // back to an earlier place, and far ahead
        let f = c.wait(500_000, long).unwrap();
        assert!((bar(&f) - 0.25).abs() < 0.05, "{}", bar(&f));
        let f = c.wait(100_500_000, long).unwrap();
        assert!((f.at - 100_500_000).abs() < 45_000 && (bar(&f) - 0.25).abs() < 0.05);
        // only a part of it
        let c = Clip::open(p.clone(), Want { from: 1000, to: 1500, room: (100, 160), gap: 0 }, 600_000);
        let f = c.wait(600_000, long).unwrap();
        assert!((bar(&f) - 0.55).abs() < 0.05 && (f.w, f.h) == (160, 100), "{}", bar(&f));
        assert!(still(&p, 1000).is_ok_and(|(f, _)| (bar(&f) - 0.5).abs() < 0.05));
        std::fs::write(&p, "something else").unwrap();
        let c = Clip::open(p.clone(), Want::default(), 0);
        assert!(c.wait(0, long).is_none() && c.error().is_some());
        let _ = std::fs::remove_file(&p);
    }
}
