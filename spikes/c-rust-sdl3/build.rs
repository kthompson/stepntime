use std::{env, fs, process::Command};

fn main() {
    println!("cargo:rerun-if-changed=native/snt_ma.c");
    let mut build = cc::Build::new();
    build.file("native/snt_ma.c").warnings(false).opt_level(2);
    if env::var("CARGO_CFG_TARGET_OS").as_deref() == Ok("linux") {
        println!("cargo:rustc-link-lib=dl");
        println!("cargo:rustc-link-lib=pthread");
        println!("cargo:rustc-link-lib=m");
    }
    if env::var("CARGO_CFG_TARGET_OS").as_deref() == Ok("macos") {
        for fw in ["CoreFoundation", "CoreAudio", "AudioToolbox"] {
            println!("cargo:rustc-link-lib=framework={fw}");
        }
    }
    if env::var("CARGO_CFG_TARGET_OS").as_deref() == Ok("windows") {
        println!("cargo:rustc-link-lib=ole32");
    }
    build.compile("snt_ma");

    // Let the binary find our own FFmpeg and SDL builds without LD_LIBRARY_PATH.
    if env::var("CARGO_CFG_TARGET_OS").as_deref() == Ok("linux") {
        println!("cargo:rerun-if-env-changed=FFMPEG_DIR");
        println!("cargo:rerun-if-env-changed=SDL3_LIB_DIR");
        for dir in [env::var("FFMPEG_DIR").ok().map(|d| format!("{d}/lib")), env::var("SDL3_LIB_DIR").ok()].into_iter().flatten() {
            println!("cargo:rustc-link-arg=-Wl,-rpath,{dir}");
        }
    }

    let rustc = env::var("RUSTC").unwrap_or_else(|_| "rustc".into());
    let version = Command::new(rustc).arg("--version").output().ok().and_then(|o| String::from_utf8(o.stdout).ok()).unwrap_or_default();
    println!("cargo:rustc-env=SPIKE_RUSTC_VERSION={}", version.trim());

    // Resolved crate versions, for the results file.
    println!("cargo:rerun-if-changed=Cargo.lock");
    let lock = fs::read_to_string("Cargo.lock").unwrap_or_default();
    for name in ["wgpu", "sdl3", "sdl3-sys", "ffmpeg-next", "ffmpeg-sys-next"] {
        let needle = format!("name = \"{name}\"\nversion = \"");
        let v = lock.find(&needle).map(|i| &lock[i + needle.len()..]).and_then(|rest| rest.split('"').next()).unwrap_or("?");
        println!("cargo:rustc-env=SPIKE_VERSION_{}={v}", name.to_uppercase().replace('-', "_"));
    }
}
