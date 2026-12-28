//! Input injection and OS timestamps. Only Linux/X11 has an implementation; on Windows and
//! macOS the prototype builds (for the dev-loop check) but can't run a session.

#[cfg(target_os = "linux")]
pub use crate::x11input::{Injector, SEEN, install_hook, take, to_host_abs};

#[cfg(not(target_os = "linux"))]
mod stub {
    use std::sync::{Arc, atomic::AtomicBool, atomic::AtomicU32};
    use std::thread::JoinHandle;

    use crate::audio::Clock;

    pub static SEEN: AtomicU32 = AtomicU32::new(0);
    pub fn install_hook() {}
    pub fn take(_keycode: u32) -> Option<u32> {
        None
    }
    pub fn to_host_abs(_xtime: u32, now_abs: u64) -> u64 {
        now_abs
    }

    pub struct Injector {
        pub keycodes: [u32; 4],
        pub stop: Arc<AtomicBool>,
    }

    impl Injector {
        pub fn new(_window: u64) -> Injector {
            panic!("no input injector on this OS yet (SendInput / CGEventPost); sessions run on Linux only");
        }
        pub fn start(&self, _clock: Arc<Clock>, _targets: Vec<f64>) -> JoinHandle<Vec<i64>> {
            unreachable!()
        }
    }
}

#[cfg(not(target_os = "linux"))]
pub use stub::*;
