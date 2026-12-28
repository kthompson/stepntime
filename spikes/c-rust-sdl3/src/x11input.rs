//! Linux/X11 input: the XTest injector and the X event hook that reads each KeyPress's server
//! timestamp. SDL3's X11 backend stamps key events with `SDL_GetTicksNS()` when it pumps events,
//! not with the X event time, so the hook is how this prototype gets an OS timestamp.

use std::ffi::c_void;
use std::sync::Arc;
use std::sync::Mutex;
use std::sync::atomic::{AtomicBool, AtomicU32, Ordering};
use std::thread::JoinHandle;

use x11::{keysym, xlib, xtest};

use crate::{audio::Clock, host};

const RING: usize = 64;

struct Pending {
    keycode: [u32; RING],
    time: [u32; RING],
    head: usize,
    count: usize,
}

static PENDING: Mutex<Pending> = Mutex::new(Pending { keycode: [0; RING], time: [0; RING], head: 0, count: 0 });
pub static SEEN: AtomicU32 = AtomicU32::new(0);

unsafe extern "C" fn hook(_user: *mut c_void, xevent: *mut sdl3::sys::everything::XEvent) -> bool {
    let ev = xevent as *const xlib::XEvent;
    if unsafe { (*ev).type_ } == xlib::KeyPress {
        let key = unsafe { (*ev).key };
        let mut p = PENDING.lock().unwrap();
        let idx = (p.head + p.count) % RING;
        p.keycode[idx] = key.keycode;
        p.time[idx] = key.time as u32;
        if p.count < RING {
            p.count += 1;
        } else {
            p.head = (p.head + 1) % RING;
        }
        SEEN.fetch_add(1, Ordering::Relaxed);
    }
    true
}

/// Installs the hook. Call before `SDL_Init`.
pub fn install_hook() {
    unsafe { sdl3::sys::everything::SDL_SetX11EventHook(Some(hook), std::ptr::null_mut()) };
}

/// Removes and returns the X time (ms) of the oldest pending KeyPress for this keycode.
pub fn take(keycode: u32) -> Option<u32> {
    let mut p = PENDING.lock().unwrap();
    let (head, count) = (p.head, p.count);
    let k = (0..count).find(|k| p.keycode[(head + k) % RING] == keycode)?;
    let time = p.time[(head + k) % RING];
    for j in k..count - 1 {
        let (a, b) = ((head + j) % RING, (head + j + 1) % RING);
        p.keycode[a] = p.keycode[b];
        p.time[a] = p.time[b];
    }
    p.count -= 1;
    Some(time)
}

/// X server time is CLOCK_MONOTONIC in ms, truncated to 32 bits. Converts it to host ns.
pub fn to_host_abs(xtime: u32, now_abs: u64) -> u64 {
    let now_ms = now_abs / 1_000_000;
    let back = (now_ms as u32).wrapping_sub(xtime) as u64;
    (now_ms - back) * 1_000_000
}

pub struct Injector {
    pub keycodes: [u32; 4],
    pub stop: Arc<AtomicBool>,
    window: u64,
}

impl Injector {
    pub fn new(window: u64) -> Injector {
        let dpy = unsafe { xlib::XOpenDisplay(std::ptr::null()) };
        assert!(!dpy.is_null(), "XOpenDisplay failed (is DISPLAY set?)");
        let syms = [keysym::XK_Left, keysym::XK_Down, keysym::XK_Up, keysym::XK_Right];
        let keycodes = syms.map(|s| unsafe { xlib::XKeysymToKeycode(dpy, s as u64) } as u32);
        unsafe { xlib::XCloseDisplay(dpy) };
        Injector { keycodes, stop: Arc::new(AtomicBool::new(false)), window }
    }

    /// Presses lane `i % 4` at each target's audio time on its own thread and X connection.
    /// The thread returns the host time (rel ns) of each injection.
    pub fn start(&self, clock: Arc<Clock>, targets: Vec<f64>) -> JoinHandle<Vec<i64>> {
        let (keycodes, stop, window) = (self.keycodes, self.stop.clone(), self.window);
        std::thread::Builder::new()
            .name("injector".into())
            .spawn(move || {
                let dpy = unsafe { xlib::XOpenDisplay(std::ptr::null()) };
                unsafe {
                    xlib::XSetInputFocus(dpy, window, xlib::RevertToParent, xlib::CurrentTime);
                    xlib::XSync(dpy, 0);
                }
                let mut injected = vec![0i64; targets.len()];
                for (i, &target) in targets.iter().enumerate() {
                    loop {
                        if stop.load(Ordering::Relaxed) {
                            break;
                        }
                        let rem = target - clock.now();
                        if rem <= 0.0 {
                            break;
                        }
                        if rem > 0.003 {
                            std::thread::sleep(std::time::Duration::from_secs_f64((rem - 0.002).max(0.001)));
                        } else {
                            std::hint::spin_loop(); // busy-wait the last 2 ms
                        }
                    }
                    if stop.load(Ordering::Relaxed) {
                        break;
                    }
                    let kc = keycodes[i % 4];
                    injected[i] = host::rel(host::abs());
                    unsafe {
                        xtest::XTestFakeKeyEvent(dpy, kc, 1, 0);
                        xlib::XFlush(dpy);
                    }
                    std::thread::sleep(std::time::Duration::from_millis(30));
                    unsafe {
                        xtest::XTestFakeKeyEvent(dpy, kc, 0, 0);
                        xlib::XFlush(dpy);
                    }
                }
                unsafe { xlib::XCloseDisplay(dpy) };
                injected
            })
            .unwrap()
    }
}
