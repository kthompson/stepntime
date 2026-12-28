//! miniaudio playback and capture. Devices are opened by the C shim (native/snt_ma.c); both
//! callbacks are Rust functions below and touch only atomics and preallocated buffers.
//!
//! Audio time is the playback position. The playback callback observes (host time, frames handed
//! to the device) once per buffer, and a first-order loop pulls a line of position against host
//! time towards it. The line is published under a seqlock, and every thread reads the clock by
//! evaluating it. This is the same filter as (b): raw callback times jitter by 1–3 ms.

use std::cell::UnsafeCell;
use std::ffi::{CStr, CString, c_char, c_int, c_void};
use std::sync::atomic::{AtomicBool, AtomicPtr, AtomicU32, AtomicU64, Ordering, fence};

use crate::host;

#[repr(C)]
struct SntDev {
    _private: [u8; 0],
}

type PlaybackFn = unsafe extern "C" fn(*mut c_void, *mut f32, u32);
type CaptureFn = unsafe extern "C" fn(*mut c_void, *const f32, u32);

unsafe extern "C" {
    fn snt_open(
        use_null: c_int,
        playback: *const c_char,
        capture: *const c_char,
        sample_rate: u32,
        period_frames: u32,
        on_playback: PlaybackFn,
        on_capture: CaptureFn,
        user: *mut c_void,
        err: *mut c_int,
    ) -> *mut SntDev;
    fn snt_start(d: *mut SntDev) -> c_int;
    fn snt_stop_playback(d: *mut SntDev);
    fn snt_close(d: *mut SntDev);
    fn snt_backend(d: *mut SntDev) -> *const c_char;
    fn snt_playback_name(d: *mut SntDev) -> *const c_char;
    fn snt_capture_name(d: *mut SntDev) -> *const c_char;
    fn snt_sample_rate(d: *mut SntDev) -> u32;
    fn snt_period_frames(d: *mut SntDev) -> u32;
    fn snt_periods(d: *mut SntDev) -> u32;
    fn snt_ma_version() -> *const c_char;
}

const CLICK_FRAMES: u32 = 480; // 10 ms at 48 kHz

/// State only the playback callback touches (and `play`/`silence` while the device is stopped).
#[derive(Default)]
struct CallbackState {
    frames_played: u64,
    clock_locked: u32,
    click_pos: u32,
}

pub struct Shared {
    sample_rate: AtomicU64, // f64 bits
    pcm: AtomicPtr<f32>,
    pcm_frames: AtomicU64,
    cb: UnsafeCell<CallbackState>,

    // Clock line: position = ref_frames + rate * (host - ref_host) * sample_rate.
    seq: AtomicU32,
    ref_host: AtomicU64,
    ref_frames: AtomicU64, // f64 bits
    rate: AtomicU64,       // f64 bits
    pub last_callback_frames: AtomicU32,

    click_requested: AtomicBool,
    capture_armed: AtomicBool,
    capture_detect_ns: AtomicU64,
}

// SAFETY: `cb` is only accessed from the playback callback, or from `Audio` methods while the
// playback device is stopped (miniaudio's stop waits for the callback to return).
unsafe impl Sync for Shared {}

fn f(bits: &AtomicU64) -> f64 {
    f64::from_bits(bits.load(Ordering::Relaxed))
}

impl Shared {
    fn sr(&self) -> f64 {
        f(&self.sample_rate)
    }

    fn publish(&self, host: u64, frames: f64, rate: f64) {
        let s = self.seq.load(Ordering::Relaxed);
        self.seq.store(s.wrapping_add(1), Ordering::Relaxed);
        fence(Ordering::Release);
        self.ref_host.store(host, Ordering::Relaxed);
        self.ref_frames.store(frames.to_bits(), Ordering::Relaxed);
        self.rate.store(rate.to_bits(), Ordering::Relaxed);
        self.seq.store(s.wrapping_add(2), Ordering::Release);
    }

    /// Playback position in seconds at a host time (0 before the first callback).
    pub fn position(&self, host_abs: u64) -> f64 {
        loop {
            let s1 = self.seq.load(Ordering::Acquire);
            let ref_host = self.ref_host.load(Ordering::Relaxed);
            let ref_frames = f(&self.ref_frames);
            let rate = f(&self.rate);
            fence(Ordering::Acquire);
            let s2 = self.seq.load(Ordering::Relaxed);
            if s1 != s2 || s1 & 1 == 1 {
                std::hint::spin_loop();
                continue;
            }
            if ref_host == 0 {
                return 0.0;
            }
            let sr = self.sr();
            return (ref_frames + rate * (host_abs as i64 - ref_host as i64) as f64 * 1e-9 * sr) / sr;
        }
    }
}

unsafe extern "C" fn on_playback(user: *mut c_void, out: *mut f32, frames: u32) {
    let sh = unsafe { &*(user as *const Shared) };
    let cb = unsafe { &mut *sh.cb.get() };
    let out = unsafe { std::slice::from_raw_parts_mut(out, frames as usize * 2) };
    let now = host::abs();
    let sr = sh.sr();
    let pcm = sh.pcm.load(Ordering::Acquire);

    // Observe the position of this buffer's first frame and update the published line.
    let observed = cb.frames_played as f64;
    let (new_ref, new_rate) = if pcm.is_null() {
        cb.clock_locked = 0;
        (observed, 0.0)
    } else if cb.clock_locked == 0 {
        cb.clock_locked = 1;
        (observed, 1.0)
    } else {
        let ref_host = sh.ref_host.load(Ordering::Relaxed);
        let predicted = f(&sh.ref_frames) + f(&sh.rate) * (now as i64 - ref_host as i64) as f64 * 1e-9 * sr;
        let err = observed - predicted;
        let next = if err.abs() > 0.05 * sr {
            observed // more than 50 ms off: resync
        } else {
            predicted + err / if cb.clock_locked < 200 { 8.0 } else { 64.0 } // fast pull-in, then slow
        };
        if cb.clock_locked < 200 {
            cb.clock_locked += 1;
        }
        (next, 1.0)
    };
    sh.publish(now, new_ref, new_rate);
    sh.last_callback_frames.store(frames, Ordering::Relaxed);

    let total = sh.pcm_frames.load(Ordering::Relaxed);
    let song = if pcm.is_null() { &[][..] } else { unsafe { std::slice::from_raw_parts(pcm, total as usize * 2) } };
    for frame in out.chunks_exact_mut(2) {
        let (mut l, mut r) = (0.0, 0.0);
        if !pcm.is_null() {
            let i = cb.frames_played as usize;
            if i < total as usize {
                l = song[i * 2];
                r = song[i * 2 + 1];
            }
            cb.frames_played += 1;
        }
        if cb.click_pos == 0 && sh.click_requested.swap(false, Ordering::AcqRel) {
            cb.click_pos = 1;
        }
        if cb.click_pos > 0 {
            let t = (cb.click_pos - 1) as f64 / sr;
            l = ((2.0 * std::f64::consts::PI * 1000.0 * t).sin() * 0.8) as f32;
            r = l;
            cb.click_pos += 1;
            if cb.click_pos > CLICK_FRAMES {
                cb.click_pos = 0;
            }
        }
        frame[0] = l;
        frame[1] = r;
    }
}

unsafe extern "C" fn on_capture(user: *mut c_void, input: *const f32, frames: u32) {
    let sh = unsafe { &*(user as *const Shared) };
    let now = host::abs();
    if !sh.capture_armed.load(Ordering::Acquire) {
        return;
    }
    let input = unsafe { std::slice::from_raw_parts(input, frames as usize) };
    if let Some(i) = input.iter().position(|s| s.abs() > 0.2) {
        // The callback runs just after the buffer's last frame was captured.
        let back = ((frames as usize - i) as f64 * 1e9 / sh.sr()) as u64;
        sh.capture_detect_ns.store(now - back, Ordering::Release);
        sh.capture_armed.store(false, Ordering::Release);
    }
}

pub struct Audio {
    dev: *mut SntDev,
    pub shared: &'static Shared,
}

pub enum Output<'a> {
    /// miniaudio's null backend: no device at all.
    Null,
    /// A playback device matched exactly by id or name, plus an optional capture source.
    Named { sink: &'a str, monitor: Option<&'a str> },
}

fn cstr(p: *const c_char) -> Option<String> {
    (!p.is_null()).then(|| unsafe { CStr::from_ptr(p) }.to_string_lossy().into_owned())
}

impl Audio {
    pub fn open(output: Output, sample_rate: u32, period_frames: u32) -> Result<Audio, String> {
        let shared: &'static Shared = Box::leak(Box::new(Shared {
            sample_rate: AtomicU64::new((sample_rate as f64).to_bits()),
            pcm: AtomicPtr::new(std::ptr::null_mut()),
            pcm_frames: AtomicU64::new(0),
            cb: UnsafeCell::new(CallbackState::default()),
            seq: AtomicU32::new(0),
            ref_host: AtomicU64::new(0),
            ref_frames: AtomicU64::new(0),
            rate: AtomicU64::new(0),
            last_callback_frames: AtomicU32::new(0),
            click_requested: AtomicBool::new(false),
            capture_armed: AtomicBool::new(false),
            capture_detect_ns: AtomicU64::new(0),
        }));
        let (use_null, sink, monitor) = match output {
            Output::Null => (1, None, None),
            Output::Named { sink, monitor } => (0, Some(CString::new(sink).unwrap()), monitor.map(|m| CString::new(m).unwrap())),
        };
        let mut err = 0;
        let dev = unsafe {
            snt_open(
                use_null,
                sink.as_ref().map_or(std::ptr::null(), |s| s.as_ptr()),
                monitor.as_ref().map_or(std::ptr::null(), |s| s.as_ptr()),
                sample_rate,
                period_frames,
                on_playback,
                on_capture,
                shared as *const Shared as *mut c_void,
                &mut err,
            )
        };
        if dev.is_null() {
            return Err(format!("audio init failed ({err})"));
        }
        let audio = Audio { dev, shared };
        shared.sample_rate.store((audio.sample_rate() as f64).to_bits(), Ordering::Relaxed);
        if let Some(sink) = sink {
            let opened = audio.playback_name();
            if opened != sink.to_str().unwrap() {
                return Err(format!("refusing: opened '{opened}', not the requested sink"));
            }
        }
        Ok(audio)
    }

    pub fn start(&self) -> bool {
        unsafe { snt_start(self.dev) != 0 }
    }

    fn reset(&self, pcm: *const f32, frames: u64) {
        unsafe { snt_stop_playback(self.dev) };
        // SAFETY: the playback device is stopped, so the callback isn't running.
        unsafe { *self.shared.cb.get() = CallbackState::default() };
        self.shared.publish(0, 0.0, 0.0);
        self.shared.pcm_frames.store(frames, Ordering::Relaxed);
        self.shared.pcm.store(pcm as *mut f32, Ordering::Release);
        self.start();
    }

    /// Plays an interleaved stereo f32 buffer from frame 0. It must outlive playback (`'static`).
    pub fn play(&self, pcm: &'static [f32]) {
        self.reset(pcm.as_ptr(), (pcm.len() / 2) as u64);
    }

    pub fn silence(&self) {
        self.reset(std::ptr::null(), 0);
    }

    /// Arms capture detection, then requests a click; returns the submission host time.
    pub fn click(&self) -> u64 {
        self.shared.capture_detect_ns.store(0, Ordering::Release);
        self.shared.capture_armed.store(true, Ordering::Release);
        let now = host::abs();
        self.shared.click_requested.store(true, Ordering::Release);
        now
    }

    pub fn click_detected(&self) -> u64 {
        self.shared.capture_detect_ns.load(Ordering::Acquire)
    }

    pub fn backend(&self) -> String {
        cstr(unsafe { snt_backend(self.dev) }).unwrap_or_default()
    }
    pub fn playback_name(&self) -> String {
        cstr(unsafe { snt_playback_name(self.dev) }).unwrap_or_default()
    }
    pub fn capture_name(&self) -> Option<String> {
        cstr(unsafe { snt_capture_name(self.dev) })
    }
    pub fn sample_rate(&self) -> u32 {
        unsafe { snt_sample_rate(self.dev) }
    }
    pub fn period_frames(&self) -> u32 {
        unsafe { snt_period_frames(self.dev) }
    }
    pub fn periods(&self) -> u32 {
        unsafe { snt_periods(self.dev) }
    }
    pub fn version() -> String {
        cstr(unsafe { snt_ma_version() }).unwrap_or_default()
    }
}

impl Drop for Audio {
    fn drop(&mut self) {
        unsafe { snt_close(self.dev) };
    }
}

/// The audio clock every thread reads. `at` is monotonic across threads; `raw` isn't (for
/// judging timestamps in the past).
pub struct Clock {
    shared: &'static Shared,
    last: AtomicU64,
}

impl Clock {
    pub fn new(shared: &'static Shared) -> Clock {
        Clock { shared, last: AtomicU64::new(f64::NEG_INFINITY.to_bits()) }
    }

    pub fn reset(&self) {
        self.last.store(f64::NEG_INFINITY.to_bits(), Ordering::Relaxed);
    }

    pub fn raw(&self, host_abs: u64) -> f64 {
        self.shared.position(host_abs)
    }

    pub fn at(&self, host_abs: u64) -> f64 {
        let t = self.shared.position(host_abs);
        let mut old = self.last.load(Ordering::Relaxed);
        loop {
            let last = f64::from_bits(old);
            if t <= last {
                return last;
            }
            match self.last.compare_exchange_weak(old, t.to_bits(), Ordering::AcqRel, Ordering::Relaxed) {
                Ok(_) => return t,
                Err(cur) => old = cur,
            }
        }
    }

    pub fn now(&self) -> f64 {
        self.at(host::abs())
    }
}
