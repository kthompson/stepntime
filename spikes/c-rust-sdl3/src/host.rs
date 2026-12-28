//! Host time: the OS monotonic clock in ns (CLOCK_MONOTONIC on Linux, CLOCK_UPTIME_RAW on macOS,
//! QPC via `Instant` on Windows). `abs()` is the raw clock; results use ns since `init()`.

use std::sync::atomic::{AtomicU64, Ordering};

static START: AtomicU64 = AtomicU64::new(0);

#[cfg(unix)]
pub fn abs() -> u64 {
    #[cfg(target_os = "macos")]
    const CLOCK: libc::clockid_t = libc::CLOCK_UPTIME_RAW;
    #[cfg(not(target_os = "macos"))]
    const CLOCK: libc::clockid_t = libc::CLOCK_MONOTONIC;
    let mut ts = libc::timespec { tv_sec: 0, tv_nsec: 0 };
    unsafe { libc::clock_gettime(CLOCK, &mut ts) };
    ts.tv_sec as u64 * 1_000_000_000 + ts.tv_nsec as u64
}

#[cfg(windows)]
pub fn abs() -> u64 {
    use std::{sync::OnceLock, time::Instant};
    static ORIGIN: OnceLock<Instant> = OnceLock::new();
    ORIGIN.get_or_init(Instant::now).elapsed().as_nanos() as u64 + 1
}

pub fn init() {
    START.store(abs(), Ordering::Relaxed);
}

pub fn rel(abs: u64) -> i64 {
    abs as i64 - START.load(Ordering::Relaxed) as i64
}
