//! M1 stack spike prototype (c): Rust + SDL3 + wgpu + miniaudio + FFmpeg.
//! Runs the harness session (docs/experiments/0002-stack-spike-harness.md) and writes results-c.json.

mod audio;
mod host;
mod media;
mod platform;
mod render;
#[cfg(target_os = "linux")]
mod x11input;

use std::alloc::{GlobalAlloc, Layout, System};
use std::cell::Cell;
use std::sync::Arc;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};

use serde_json::{Value, json};

use audio::{Audio, Clock, Output};
use render::{Rect, Renderer};

// Counts heap allocations while the judgment phase records, to show whether the frame loop
// allocates. Rust has no GC, so this stands in for the GC pause section.
struct CountingAlloc;
static COUNTING: AtomicBool = AtomicBool::new(false);
static ALLOCS_ALL: AtomicU64 = AtomicU64::new(0);
static ALLOCS_MAIN: AtomicU64 = AtomicU64::new(0);
static ALLOC_BYTES_MAIN: AtomicU64 = AtomicU64::new(0);
thread_local!(static IS_MAIN: Cell<bool> = const { Cell::new(false) });

unsafe impl GlobalAlloc for CountingAlloc {
    unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
        if COUNTING.load(Ordering::Relaxed) {
            ALLOCS_ALL.fetch_add(1, Ordering::Relaxed);
            if IS_MAIN.try_with(|m| m.get()).unwrap_or(false) {
                ALLOCS_MAIN.fetch_add(1, Ordering::Relaxed);
                ALLOC_BYTES_MAIN.fetch_add(layout.size() as u64, Ordering::Relaxed);
            }
        }
        unsafe { System.alloc(layout) }
    }
    unsafe fn dealloc(&self, ptr: *mut u8, layout: Layout) {
        unsafe { System.dealloc(ptr, layout) }
    }
}

#[global_allocator]
static GLOBAL: CountingAlloc = CountingAlloc;

const NOTE_COUNT: usize = 160;
const CALIBRATION_NOTES: usize = 32;
const JUDGE_FROM_S: f64 = 17.75;
const JUDGE_TO_S: f64 = 81.75;
const SONG_END_S: f64 = 82.0;
const CAP: usize = 100_000;

struct Options {
    out: String,
    fixtures: String,
    null_audio: bool,
    sink: Option<String>,
    monitor: Option<String>,
    commit: String,
    machine: String,
    variant: Option<String>,
    probe: bool,
}

impl Options {
    fn parse() -> Result<Options, String> {
        let args: Vec<String> = std::env::args().collect();
        let get = |name: &str| args.iter().position(|a| a == name).and_then(|i| args.get(i + 1)).cloned();
        let null_audio = args.iter().any(|a| a == "--null-audio");
        let sink = get("--sink");
        if !null_audio && sink.is_none() {
            return Err("pass --null-audio or --sink <name>; the default device is never used".into());
        }
        Ok(Options {
            out: get("--out").unwrap_or_else(|| "results-c.json".into()),
            fixtures: get("--fixtures").unwrap_or_else(|| "fixtures".into()),
            null_audio,
            sink,
            monitor: get("--monitor"),
            commit: get("--commit").unwrap_or_else(|| "unknown".into()),
            machine: get("--machine").unwrap_or_else(|| "local".into()),
            variant: get("--variant"),
            probe: args.iter().any(|a| a == "--probe-audio"),
        })
    }
}

/// Refuses any sink that isn't a PulseAudio/PipeWire null sink, so audio can't reach speakers.
fn check_null_sink(sink: &str) -> Result<(), String> {
    let out = std::process::Command::new("pactl").args(["-f", "json", "list", "sinks"]).output().map_err(|e| format!("pactl: {e}"))?;
    let sinks: Value = serde_json::from_slice(&out.stdout).map_err(|e| format!("pactl json: {e}"))?;
    let entry = sinks.as_array().and_then(|a| a.iter().find(|s| s["name"] == sink)).ok_or_else(|| format!("sink '{sink}' not found"))?;
    if entry["properties"]["factory.name"] != "support.null-audio-sink" {
        return Err(format!("sink '{sink}' is not a null sink (factory.name {})", entry["properties"]["factory.name"]));
    }
    Ok(())
}

fn leak(v: Vec<f32>) -> &'static [f32] {
    Box::leak(v.into_boxed_slice())
}

struct Game {
    pump: sdl3::EventPump,
    renderer: Renderer,
    clock: Arc<Clock>,
    frame_interval_ns: u64,
    next_frame: u64,
    quit: bool,

    // Playthrough state, preallocated so the frame loop doesn't allocate.
    targets: [f64; NOTE_COUNT],
    judged: [bool; NOTE_COUNT],
    judged_s: [f64; NOTE_COUNT],
    os_ns: [i64; NOTE_COUNT],
    received_ns: [i64; NOTE_COUNT],
    sdl_ns: [i64; NOTE_COUNT],
    presents: Vec<i64>,
    work: Vec<[f64; 6]>,
    video_samples: Vec<[f64; 3]>,
    judging: bool,
    recording: bool,
    lane_keycodes: [u32; 4],
    unmatched: u32,
    missing_os: u32,
    sdl_offset_abs: u64,
    video: Option<media::VideoDecoder>,
    displayed_pts: f64,
    previous_pts: f64,
    // Main-thread allocations during judgment, by part of the frame: pump, video, draw, pacing.
    alloc_parts: [u64; 4],
}

fn main_allocs() -> u64 {
    ALLOCS_MAIN.load(Ordering::Relaxed)
}

const LANE_COLORS: [[f32; 4]; 4] = [[0.78, 0.24, 0.78, 1.0], [0.24, 0.55, 1.0, 1.0], [0.24, 0.86, 0.47, 1.0], [1.0, 0.31, 0.31, 1.0]];

impl Game {
    fn pump_events(&mut self) {
        while let Some(ev) = self.pump.poll_event() {
            match ev {
                sdl3::event::Event::Quit { .. } => self.quit = true,
                sdl3::event::Event::KeyDown { timestamp, repeat: false, raw, .. } => self.on_key_down(timestamp, raw as u32),
                _ => {}
            }
        }
    }

    fn on_key_down(&mut self, sdl_timestamp: u64, raw: u32) {
        let received = host::abs();
        let Some(lane) = self.lane_keycodes.iter().position(|&k| k == raw) else { return };
        if !self.judging {
            return;
        }
        let os_abs = match platform::take(raw) {
            Some(xtime) => platform::to_host_abs(xtime, received),
            None => {
                self.missing_os += 1;
                self.sdl_offset_abs + sdl_timestamp
            }
        };
        // Judge at the OS timestamp: the audio clock line evaluated at the press's host time.
        let judged = self.clock.raw(os_abs);
        let best = (lane..NOTE_COUNT)
            .step_by(4)
            .filter(|&i| !self.judged[i])
            .map(|i| (i, (judged - self.targets[i]).abs()))
            .filter(|&(_, d)| d < 0.2)
            .min_by(|a, b| a.1.total_cmp(&b.1));
        let Some((best, _)) = best else {
            self.unmatched += 1;
            return;
        };
        self.judged[best] = true;
        self.judged_s[best] = judged;
        self.os_ns[best] = host::rel(os_abs);
        self.received_ns[best] = host::rel(received);
        self.sdl_ns[best] = host::rel(self.sdl_offset_abs + sdl_timestamp);
    }

    fn frame(&mut self) {
        let a0 = main_allocs();
        self.pump_events();
        let a1 = main_allocs();
        let t_start = host::abs();
        let a = self.clock.now();
        if let Some(video) = self.video.as_mut() {
            // Show the frame nearest to the audio time (not the latest one before it), like (b).
            let half = 0.5 / video.fps;
            while video.next_pts <= a + half {
                self.renderer.upload_video(&video.next);
                self.previous_pts = self.displayed_pts;
                self.displayed_pts = video.next_pts;
                if !video.advance() {
                    break;
                }
            }
        }
        let t_video = host::abs();
        let a2 = main_allocs();

        self.renderer.rect_list.clear();
        self.draw_chart(a);
        let show_video = self.video.is_some() && !self.displayed_pts.is_nan();
        let t_draw = host::abs();
        self.renderer.draw(show_video);
        let presented = host::abs();
        let a3 = main_allocs();

        if self.recording && self.presents.len() < CAP {
            self.presents.push(host::rel(presented));
            let [acquire, submit, present] = self.renderer.last_split;
            self.work.push([
                (t_video - t_start) as f64 / 1e6,
                (t_draw - t_video) as f64 / 1e6,
                (presented - t_draw) as f64 / 1e6,
                acquire,
                submit,
                present,
            ]);
            if show_video {
                let audio_s = self.clock.at(presented);
                // The latest frame at or before the audio time, for the "late frames" count (#5).
                let latest = if self.displayed_pts <= audio_s { self.displayed_pts } else { self.previous_pts };
                self.video_samples.push([audio_s, self.displayed_pts, latest]);
            }
        }

        // Pace to the display refresh (Xvfb has no vsync): sleep in 1 ms steps, pumping input
        // between them so delivery doesn't wait for the next frame, then spin the last 3 ms.
        let interval = self.frame_interval_ns;
        if self.next_frame == 0 || presented > self.next_frame + interval {
            self.next_frame = presented + interval;
        } else {
            self.next_frame += interval;
        }
        loop {
            let now = host::abs();
            if now >= self.next_frame {
                break;
            }
            if self.next_frame - now > 3_000_000 {
                std::thread::sleep(std::time::Duration::from_millis(1));
            } else {
                std::hint::spin_loop();
            }
            self.pump_events();
        }
        if self.recording {
            let a4 = main_allocs();
            for (part, n) in self.alloc_parts.iter_mut().zip([a1 - a0, a2 - a1, a3 - a2, a4 - a3]) {
                *part += n;
            }
        }
    }

    fn draw_chart(&mut self, a: f64) {
        const LANE_X0: f32 = 440.0;
        const LANE_W: f32 = 100.0;
        const RECEPTOR_Y: f32 = 80.0;
        const PX_PER_S: f32 = 500.0;
        for l in 0..4 {
            self.renderer
                .rect_list
                .push(Rect { xywh: [LANE_X0 + l as f32 * LANE_W + 10.0, RECEPTOR_Y, LANE_W - 20.0, 16.0], color: [0.9, 0.9, 0.9, 1.0] });
        }
        if !self.judging {
            return;
        }
        for i in 0..NOTE_COUNT {
            if self.judged[i] {
                continue;
            }
            let y = RECEPTOR_Y + ((self.targets[i] - a) as f32) * PX_PER_S;
            if !(-40.0..=760.0).contains(&y) {
                continue;
            }
            self.renderer
                .rect_list
                .push(Rect { xywh: [LANE_X0 + (i % 4) as f32 * LANE_W + 15.0, y, LANE_W - 30.0, 24.0], color: LANE_COLORS[i % 4] });
        }
    }

    fn run_for(&mut self, seconds: f64) {
        let end = host::abs() + (seconds * 1e9) as u64;
        while host::abs() < end && !self.quit {
            self.frame();
        }
    }

    fn calibration_offset_ms(&self) -> f64 {
        let offsets: Vec<f64> =
            (0..CALIBRATION_NOTES).filter(|&i| self.judged[i]).map(|i| (self.judged_s[i] - self.targets[i]) * 1000.0).collect();
        if offsets.is_empty() { 0.0 } else { offsets.iter().sum::<f64>() / offsets.len() as f64 }
    }
}

fn os_name() -> String {
    let pretty = std::fs::read_to_string("/etc/os-release")
        .ok()
        .and_then(|s| s.lines().find_map(|l| l.strip_prefix("PRETTY_NAME=").map(|v| v.trim_matches('"').to_string())));
    let kernel = std::fs::read_to_string("/proc/sys/kernel/osrelease").ok().map(|s| s.trim().to_string());
    match (pretty, kernel) {
        (Some(p), Some(k)) => format!("{p} (kernel {k})"),
        (Some(p), None) => p,
        _ => std::env::consts::OS.to_string(),
    }
}

fn cpu_name() -> String {
    std::fs::read_to_string("/proc/cpuinfo")
        .ok()
        .and_then(|s| s.lines().find(|l| l.starts_with("model name")).and_then(|l| l.split_once(':')).map(|(_, v)| v.trim().to_string()))
        .unwrap_or_else(|| std::env::consts::ARCH.to_string())
}

fn round(v: f64, places: i32) -> f64 {
    let m = 10f64.powi(places);
    (v * m).round() / m
}

fn percentiles(v: &[f64]) -> String {
    if v.is_empty() {
        return "-".into();
    }
    let mut c = v.to_vec();
    c.sort_by(f64::total_cmp);
    format!("p50 {:.2} p99 {:.2} max {:.2}", c[c.len() / 2], c[(c.len() as f64 * 0.99) as usize], c[c.len() - 1])
}

fn main() {
    IS_MAIN.with(|m| m.set(true));
    let opt = Options::parse().unwrap_or_else(|e| {
        eprintln!("{e}");
        std::process::exit(2);
    });
    host::init();
    media::init();

    let mut targets = [0.0; NOTE_COUNT];
    for (i, t) in targets.iter_mut().enumerate() {
        *t = 2.0 + 0.5 * i as f64;
    }

    // Audio: never the default device. Either miniaudio's null backend or an exactly named null sink.
    if let Some(Err(e)) = opt.sink.as_deref().map(check_null_sink) {
        eprintln!("refusing to play: {e}");
        std::process::exit(2);
    }
    let output = match &opt.sink {
        Some(sink) if !opt.null_audio => Output::Named { sink, monitor: opt.monitor.as_deref() },
        _ => Output::Null,
    };
    let audio = Audio::open(output, 48000, 480).unwrap_or_else(|e| {
        eprintln!("{e}; sink {:?} not found?", opt.sink);
        std::process::exit(2);
    });
    let playback_name = audio.playback_name();
    println!("audio: {} -> {playback_name}; capture: {}", audio.backend(), audio.capture_name().as_deref().unwrap_or("none"));
    audio.start();
    if opt.probe {
        // Plays silence only, so the routing can be checked (pactl list sink-inputs) before a real run.
        println!("probe: playing silence for 5 s");
        std::thread::sleep(std::time::Duration::from_secs(5));
        return;
    }

    println!("loading fixtures");
    let fixture = |name: &str| format!("{}/{name}", opt.fixtures);
    let wav = leak(media::decode_audio(&fixture("clicks.wav"), 48000).expect("clicks.wav").pcm);
    let ogg = leak(media::decode_audio(&fixture("clicks.ogg"), 48000).expect("clicks.ogg").pcm);
    let video_path = fixture("background.mp4");
    let sr = audio.sample_rate() as f64;
    let clock = Arc::new(Clock::new(audio.shared));

    // Window and renderer.
    sdl3::hint::set("SDL_VIDEO_DRIVER", "x11");
    platform::install_hook();
    let sdl = sdl3::init().expect("SDL_Init");
    let video_sub = sdl.video().expect("SDL video");
    let window = video_sub.window("stepntime spike c", render::WIDTH, render::HEIGHT).build().expect("window");
    let refresh_hz =
        window.get_display().ok().and_then(|d| d.get_mode().ok()).map(|m| m.refresh_rate as f64).filter(|&r| r > 0.0).unwrap_or(60.0);
    let renderer = unsafe { Renderer::new(&window) }.unwrap_or_else(|e| panic!("wgpu: {e}"));
    let info = &renderer.adapter_info;
    let gpu = format!("none: Xvfb, wgpu {:?} on {} ({} {})", info.backend, info.name, info.driver, info.driver_info);
    println!("{gpu}; present mode {:?}; refresh {refresh_hz} Hz", renderer.present_mode);
    let x11_window = unsafe {
        use sdl3::sys::everything::*;
        SDL_GetNumberProperty(SDL_GetWindowProperties(window.raw()), SDL_PROP_WINDOW_X11_WINDOW_NUMBER, 0)
    } as u64;
    // SDL ticks are CLOCK_MONOTONIC minus SDL's start time; keep the offset to convert event timestamps.
    let sdl_offset_abs = host::abs() - unsafe { sdl3::sys::everything::SDL_GetTicksNS() };
    let injector = platform::Injector::new(x11_window);

    let mut game = Game {
        pump: sdl.event_pump().expect("event pump"),
        renderer,
        clock: clock.clone(),
        frame_interval_ns: (1e9 / refresh_hz) as u64,
        next_frame: 0,
        quit: false,
        targets,
        judged: [false; NOTE_COUNT],
        judged_s: [0.0; NOTE_COUNT],
        os_ns: [0; NOTE_COUNT],
        received_ns: [0; NOTE_COUNT],
        sdl_ns: [0; NOTE_COUNT],
        presents: Vec::with_capacity(CAP),
        work: Vec::with_capacity(CAP),
        video_samples: Vec::with_capacity(CAP),
        judging: false,
        recording: false,
        lane_keycodes: injector.keycodes,
        unmatched: 0,
        missing_os: 0,
        sdl_offset_abs,
        video: None,
        displayed_pts: f64::NAN,
        previous_pts: f64::NAN,
        alloc_parts: [0; 4],
    };

    // 1. Warm-up.
    println!("warm-up");
    audio.play(wav);
    clock.reset();
    game.video = Some(media::VideoDecoder::open(&video_path).expect("video"));
    game.run_for(5.0);
    game.video = None;

    // 2. Audio clock against host time at 1 kHz, continuing the warm-up's playback of clicks.wav.
    println!("audio clock");
    let clock_thread = {
        let clock = clock.clone();
        std::thread::Builder::new()
            .name("clock-sampler".into())
            .spawn(move || {
                let mut samples = Vec::with_capacity(31_000);
                let mut next = host::abs();
                let end = next + 30_000_000_000;
                while next < end {
                    while host::abs() < next {
                        std::hint::spin_loop();
                    }
                    let now = host::abs();
                    samples.push((host::rel(now), clock.at(now)));
                    next += 1_000_000;
                }
                samples
            })
            .unwrap()
    };
    while !clock_thread.is_finished() && !game.quit {
        game.frame();
    }
    let clock_samples = clock_thread.join().unwrap();

    // 3. Latency.
    println!("latency");
    audio.silence();
    let (period, periods) = (audio.period_frames(), audio.periods());
    let reported_ms = (period * periods) as f64 / sr * 1000.0;
    let mut loopback = Vec::new();
    if audio.capture_name().is_some() {
        game.run_for(0.5);
        for _ in 0..20 {
            if game.quit {
                break;
            }
            let submit = audio.click();
            let deadline = submit + 300_000_000;
            let mut det = 0;
            while host::abs() < deadline {
                det = audio.click_detected();
                if det != 0 {
                    break;
                }
                game.frame();
            }
            if det != 0 {
                loopback.push((det as i64 - submit as i64) as f64 / 1e6);
            }
            game.run_for(0.1);
        }
    }

    // 4 + 5. Calibration and judgment: one playthrough of clicks.ogg with the chart and the video.
    println!("playthrough");
    game.video = Some(media::VideoDecoder::open(&video_path).expect("video"));
    game.displayed_pts = f64::NAN;
    game.previous_pts = f64::NAN;
    let fps = game.video.as_ref().unwrap().fps;
    audio.play(ogg);
    clock.reset();
    game.judging = true;
    let inject = injector.start(clock.clone(), targets.to_vec());
    let mut calibration_offset_ms = f64::NAN;
    while !game.quit {
        let a = clock.now();
        if a >= SONG_END_S {
            break;
        }
        if calibration_offset_ms.is_nan() && a >= JUDGE_FROM_S {
            calibration_offset_ms = game.calibration_offset_ms();
            game.recording = true;
            COUNTING.store(true, Ordering::Relaxed);
        } else if game.recording && a >= JUDGE_TO_S {
            game.recording = false;
            COUNTING.store(false, Ordering::Relaxed);
        }
        game.frame();
    }
    COUNTING.store(false, Ordering::Relaxed);
    injector.stop.store(true, Ordering::Relaxed);
    let injected_ns = inject.join().unwrap();
    game.judging = false;
    game.video = None;
    audio.silence();

    let col = |k: usize| game.work.iter().map(|w| w[k]).collect::<Vec<_>>();
    println!("work video {} | chart {} | draw {}", percentiles(&col(0)), percentiles(&col(1)), percentiles(&col(2)));
    println!("  draw = acquire {} | encode+submit {} | present {}", percentiles(&col(3)), percentiles(&col(4)), percentiles(&col(5)));
    let allocs = (ALLOCS_MAIN.load(Ordering::Relaxed), ALLOC_BYTES_MAIN.load(Ordering::Relaxed), ALLOCS_ALL.load(Ordering::Relaxed));
    println!(
        "allocations during judgment: main thread {} ({} bytes), all threads {}; by part (pump, video, draw, pacing) {:?}",
        allocs.0, allocs.1, allocs.2, game.alloc_parts
    );

    // 6. Decode every fixture format.
    println!("decode");
    let decode: Vec<Value> = ["ogg", "mp3", "wav", "flac", "opus"]
        .iter()
        .map(|f| {
            let t0 = std::time::Instant::now();
            match media::decode_audio(&fixture(&format!("clicks.{f}")), 48000) {
                Ok(d) => {
                    let secs = d.frames as f64 / d.sample_rate as f64;
                    json!({
                        "format": f, "codec": d.codec, "ok": (secs - 90.0).abs() <= 0.05,
                        "decodedS": round(secs, 6), "expectedS": 90.0,
                        "note": format!("FFmpeg {} via ffmpeg-next, resampled to 48 kHz stereo f32; decoded in {} ms", media::version(), t0.elapsed().as_millis()),
                    })
                }
                Err(e) => json!({ "format": f, "codec": "?", "ok": false, "decodedS": null, "expectedS": 90.0, "note": e.to_string() }),
            }
        })
        .collect();

    let events: Vec<Value> = (0..NOTE_COUNT)
        .filter(|&i| game.judged[i])
        .map(|i| {
            json!({
                "phase": if i < CALIBRATION_NOTES { "calibration" } else { "judgment" },
                "device": "keyboard",
                "lane": i % 4,
                "injectedNs": injected_ns[i],
                "osNs": game.os_ns[i],
                "receivedNs": game.received_ns[i],
                "targetS": game.targets[i],
                "judgedS": round(game.judged_s[i], 9),
                "sdlNs": game.sdl_ns[i],
            })
        })
        .collect();
    let server = std::env::var("SPIKE_AUDIO_SERVER").unwrap_or_else(|_| "PulseAudio".into());
    let sdl_v = sdl3::version::version();
    let results = json!({
        "format": "stepntime-spike-results",
        "version": 1,
        "prototype": { "id": "c", "variant": opt.variant, "name": "Rust + SDL3 + wgpu + miniaudio + FFmpeg", "commit": opt.commit },
        "environment": {
            "os": os_name(),
            "machine": opt.machine,
            "cpu": cpu_name(),
            "gpu": gpu,
            "audio": {
                "device": playback_name,
                "api": if opt.null_audio { "miniaudio null backend".to_string() } else { format!("miniaudio {} backend on {server}", audio.backend()) },
                "sampleRate": sr as u32,
                "bufferFrames": period,
            },
            "display": { "refreshHz": refresh_hz },
            "versions": {
                "Rust": env!("SPIKE_RUSTC_VERSION"),
                "SDL": format!("{}.{}.{}", sdl_v.major, sdl_v.minor, sdl_v.patch),
                "sdl3 crate": env!("SPIKE_VERSION_SDL3"),
                "wgpu": env!("SPIKE_VERSION_WGPU"),
                "miniaudio": Audio::version(),
                "FFmpeg": media::version(),
                "ffmpeg-next": env!("SPIKE_VERSION_FFMPEG_NEXT"),
            },
        },
        "audioClock": clock_samples.iter().map(|&(h, a)| json!({ "hostNs": h, "audioS": round(a, 9) })).collect::<Vec<_>>(),
        "latency": { "reportedMs": round(reported_ms, 3), "loopbackMs": loopback.iter().map(|&x| round(x, 3)).collect::<Vec<_>>() },
        "input": { "timestampSource": "os", "calibrationOffsetMs": round(calibration_offset_ms, 6), "events": events },
        "frames": { "presentNs": game.presents },
        "gc": null,
        "video": {
            "fps": fps,
            "samples": game.video_samples.iter().map(|s| json!({ "audioS": round(s[0], 6), "ptsS": round(s[1], 6) })).collect::<Vec<_>>(),
        },
        "decode": decode,
        "devLoop": [],
        "licence": { "blockingCost": false, "notes": "filled in from the dependency review" },
        "diagnostics": {
            "unmatchedPresses": game.unmatched,
            "missingOsTimestamp": game.missing_os,
            "x11KeyPressesSeen": platform::SEEN.load(Ordering::Relaxed),
            "presentMode": format!("{:?}", game.renderer.present_mode),
            "pacing": "frame limiter at refreshHz (1 ms sleeps, then spin the last 3 ms, pumping events throughout); Xvfb has no vsync",
            "frameWorkMs": {
                "video": percentiles(&col(0)), "chart": percentiles(&col(1)), "draw": percentiles(&col(2)),
                "acquire": percentiles(&col(3)), "encodeSubmit": percentiles(&col(4)), "present": percentiles(&col(5)),
            },
            "allocationsDuringJudgment": {
                "mainThread": allocs.0, "mainThreadBytes": allocs.1, "allThreads": allocs.2,
                "mainThreadByPart": { "eventPump": game.alloc_parts[0], "video": game.alloc_parts[1], "draw": game.alloc_parts[2], "pacingPump": game.alloc_parts[3] },
            },
            "videoPolicy": "nearest frame to the audio time; latestPtsS is the latest frame at or before it",
            "latestPtsS": game.video_samples.iter().map(|s| round(s[2], 6)).collect::<Vec<_>>(),
        },
    });
    std::fs::write(&opt.out, serde_json::to_string(&results).unwrap()).expect("write results");
    println!(
        "wrote {}: {} events, {} frames, {} video samples, loopback {}",
        opt.out,
        game.judged.iter().filter(|&&j| j).count(),
        game.presents.len(),
        game.video_samples.len(),
        loopback.len()
    );
}
