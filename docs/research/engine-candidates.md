# Engine candidates

Research input for [ADR-0004](/adr/0004-language). The decision itself comes from the M1 spike measurements.

## osu-framework (C#)

- **Audio is BASS-specific.** `AudioManager`, `TrackStore` and `SampleStore` construct BASS types directly; there is no backend seam. ([AudioManager](https://github.com/ppy/osu-framework/blob/master/osu.Framework/Audio/AudioManager.cs), [TrackStore](https://github.com/ppy/osu-framework/blob/master/osu.Framework/Audio/Track/TrackStore.cs))
- An SDL3 audio backend exists only as an unmerged draft ([#6002](https://github.com/ppy/osu-framework/pull/6002)), as does a backend-manager/WASAPI PR ([#6628](https://github.com/ppy/osu-framework/pull/6628)). Maintainers have said backend work isn't a priority ([#6664](https://github.com/ppy/osu-framework/issues/6664)). No miniaudio backend exists.
- **Input is not OS-timestamped.** SDL3 events are queued and applied during update; the timestamped-input issue is open ([#4808](https://github.com/ppy/osu-framework/issues/4808)). Related: clock-ordering issue [osu#34009](https://github.com/ppy/osu/issues/34009) and sample-start variance [#6650](https://github.com/ppy/osu-framework/issues/6650).
- **Video:** FFmpeg.AutoGen; syncs to whatever clock it is given.
- **Licence:** the framework is MIT; its bundled Roboto font is Apache-2.0. `osu-resources` is mostly CC-BY-NC and must not be used.

## BASS licensing

From [un4seen's terms](https://www.un4seen.com/bass.html#license):

- Free only for non-commercial entities whose product makes no money; being open source isn't enough on its own.
- Shareware: €125 per platform.
- Single commercial product: €950 per platform.
- Unlimited: €3,450 per platform.

The status of a free Steam release is not spelled out; ask un4seen directly if this path is chosen.

## miniaudio bindings

- miniaudio itself: WASAPI support, built-in WAV/FLAC/MP3 decoding. Vorbis and Opus need extra decoders.
- **.NET:**
  - [SoundFlow](https://github.com/LSXPrime/SoundFlow) (MIT; miniaudio-based, WASAPI settings, FFmpeg codec extension for Vorbis/Opus);
  - [MiniAudioExNET](https://github.com/japajoe/MiniAudioExNET);
  - [Miniaudio-CS](https://github.com/cubeww/Miniaudio-CS) (low-level);
  - Silk.NET has no binding ([#2264](https://github.com/dotnet/Silk.NET/issues/2264)).
- **Rust:** miniaudio bindings exist; alternatively cpal (output) + symphonia (decoding Vorbis/MP3/WAV/FLAC), with libopus for Opus.

## Rust frameworks

Option (d): Rust on an existing engine or framework, the Rust counterpart to osu-framework. Surveyed December 2026.

### Input timestamps in the Rust ecosystem

Most Rust engines sit on **winit**, so winit sets the ceiling.

- **winit 0.30 has no event timestamps.** The long-standing issue ([winit#1194](https://github.com/rust-windowing/winit/issues/1194)) was closed by a PR that only adds touch history times on Android, iOS, Wayland and X11 ([winit#4696](https://github.com/rust-windowing/winit/pull/4696)).
- Timestamps for keyboard and mouse events are still unmerged drafts against the 0.31 betas: [winit#4529](https://github.com/rust-windowing/winit/pull/4529) (macOS only) and [winit#4562](https://github.com/rust-windowing/winit/pull/4562) (all four desktop backends, OS time where available, else receipt time). On Windows a maintainer suggests a dedicated thread that polls and stamps events, with the less accurate `GetMessageTime` as a fallback ([comment](https://github.com/rust-windowing/winit/issues/1194#issuecomment-4085610082)).
- **gilrs** (gamepads) does carry a `time` on every event ([source](https://gitlab.com/gilrs-project/gilrs/-/blob/master/gilrs/src/ev/mod.rs)). On Linux it is the evdev kernel time ([source](https://gitlab.com/gilrs-project/gilrs/-/blob/master/gilrs-core/src/platform/linux/gamepad.rs)). On Windows it is the time of a poll that runs every 10 ms (XInput) or 8 ms (WGI) ([xinput](https://gitlab.com/gilrs-project/gilrs/-/blob/master/gilrs-core/src/platform/windows_xinput/gamepad.rs), [wgi](https://gitlab.com/gilrs-project/gilrs/-/blob/master/gilrs-core/src/platform/windows_wgi/gamepad.rs)), far too coarse for a 1 kHz pad.
- **SDL3** (via the [sdl3](https://github.com/vhspace/sdl3-rs) crate) remains the only ready source of nanosecond OS timestamps on all three desktops. That is what option (c) uses.

### Bevy

- **Input:** winit 0.30 ([bevy_winit Cargo.toml](https://github.com/bevyengine/bevy/blob/main/crates/bevy_winit/Cargo.toml)). Input messages gained a `timestamp` field on `main` the day before this survey ([bevy#27116](https://github.com/bevyengine/bevy/pull/27116), unreleased; 0.20.1 has none). The value is `Time<Real>::elapsed()` ([state.rs](https://github.com/bevyengine/bevy/blob/main/crates/bevy_winit/src/state.rs)), which `time_system` updates once per frame in `First` ([bevy_time](https://github.com/bevyengine/bevy/blob/main/crates/bevy_time/src/lib.rs)), so it is still frame-quantised. The PR says so: it records when Bevy writes the message until winit and gilrs provide real times. Gamepad messages also use `Time<Real>` and discard gilrs' own time ([gilrs_system.rs](https://github.com/bevyengine/bevy/blob/main/crates/bevy_gilrs/src/gilrs_system.rs)). The rhythm-game request is open ([bevy#9087](https://github.com/bevyengine/bevy/issues/9087)), as is the project goal to run the ECS off the winit thread, which names accurate input timestamps, frame pacing and SDL backends as the motivation ([bevy#23040](https://github.com/bevyengine/bevy/issues/23040), not yet staffed). No maintained SDL windowing backend for Bevy exists.
- **Audio:** built-in `bevy_audio` is rodio 0.23 ([Cargo.toml](https://github.com/bevyengine/bevy/blob/main/crates/bevy_audio/Cargo.toml)). [bevy_kira_audio](https://github.com/NiklasEi/bevy_kira_audio) (0.27, maintained) swaps in kira (below).
- **Video:** none built in; "Stream video to a texture" is open ([bevy#5221](https://github.com/bevyengine/bevy/issues/5221)). [bevy_video](https://crates.io/crates/bevy_video) was last released in January 2023. FFmpeg via [ffmpeg-next](https://crates.io/crates/ffmpeg-next) or [video-rs](https://crates.io/crates/video-rs) into a texture would be our own code, the same work as in (c).
- **Frame pacing:** [bevy_framepace](https://github.com/aevyrie/bevy_framepace) (0.23, tracks Bevy releases). Open timing issues: [bevy#21229](https://github.com/bevyengine/bevy/issues/21229) (inaccurate `Time<Real>`, missed `FixedUpdate`), [bevy#6183](https://github.com/bevyengine/bevy/issues/6183) (inputs missed or duplicated with a fixed step).
- **Platforms:** Windows, Linux, macOS (plus web and mobile); wgpu renderer.
- **Licence:** MIT OR Apache-2.0 ([README](https://github.com/bevyengine/bevy#license)).
- **Maturity:** ~51k stars, 0.20.1 released October 2026, very active. Still pre-1.0 with breaking changes each release.
- **Effort saved vs (c):** large. ECS, scene hierarchy, sprites, text, `bevy_ui`, asset loading and hot reload, wgpu setup.

### Fyrox

- **Input:** winit 0.30 ([fyrox-impl Cargo.toml](https://github.com/FyroxEngine/Fyrox/blob/master/fyrox-impl/Cargo.toml)); no timestamps.
- **Audio:** own `fyrox-sound` on tinyaudio with symphonia decoding ([Cargo.toml](https://github.com/FyroxEngine/Fyrox/blob/master/fyrox-sound/Cargo.toml)). Aimed at 3D/HRTF game audio, not clock scheduling.
- **Video:** none; no issue found.
- **Licence:** MIT. **Maturity:** 1.0.1 on crates.io (March 2026), 2.0 release candidate on `master`, very active; mostly one lead developer.
- **Effort saved vs (c):** large (scene graph, UI library, full editor), but 3D-first and heavier than a 2D rhythm game needs.

### macroquad / miniquad

- **Input:** miniquad has its own native windowing, not winit. Events are handled at update time; "Precise input" for rhythm games is open ([miniquad#117](https://github.com/not-fl3/miniquad/issues/117)).
- **Audio:** quad-snd only offers load, play, stop and volume ([source](https://github.com/not-fl3/quad-snd/blob/master/src/lib.rs)); no playback position or scheduling.
- **Video:** none. **Renderer:** OpenGL / GLES / Metal.
- **Licence:** MIT OR Apache-2.0 ([Cargo.toml](https://github.com/not-fl3/macroquad/blob/master/Cargo.toml)). **Maturity:** 0.4.16 (July 2026), steady but single-maintainer.
- **Effort saved vs (c):** small (immediate-mode drawing, basic UI).

### ggez

- **Input:** winit 0.30; no timestamps. **Audio:** rodio 0.22 ([Cargo.toml](https://github.com/ggez/ggez/blob/master/Cargo.toml)). **Video:** none. wgpu renderer.
- **Licence:** MIT. **Maturity:** 0.10.0 (June 2026), modest activity.
- **Effort saved vs (c):** small (2D drawing, asset filesystem; no scene graph or UI).

### notan

- **Input:** winit 0.30.11 ([notan_winit](https://github.com/Nazariglez/notan/blob/main/crates/notan_winit/Cargo.toml)); no timestamps.
- **Licence:** MIT OR Apache-2.0. **Maturity:** README says "slow maintenance mode"; last release 0.14.0 (January 2026).
- **Audio:** oddio 0.6 on cpal ([notan_oddio](https://github.com/Nazariglez/notan/blob/main/crates/notan_oddio/Cargo.toml)). Not a candidate.

### Others

- **Tetra:** the only framework found that sits on SDL rather than winit; its `main` branch has moved to SDL3 ([Cargo.toml](https://github.com/17cupsofcoffee/tetra/blob/main/Cargo.toml), unreleased; 0.9.1 is September 2025). It drops the SDL event timestamp when converting events ([window_sdl.rs](https://github.com/17cupsofcoffee/tetra/blob/main/src/platform/window_sdl.rs)). OpenGL, rodio audio, MIT. The README says it is passively maintained with no new features planned. Forking it to keep timestamps is close to building (c).
- **Comfy:** archived by its author ([README](https://github.com/darthdeus/comfy)).
- **raylib-rs:** raylib bindings on GLFW; no event timestamps, so it inherits the same problem.

### Rhythm-timing audio libraries

- **[kira](https://github.com/tesselode/kira)** (MIT OR Apache-2.0, 0.12.6, October 2026): cpal output, symphonia decoding ([Cargo.toml](https://github.com/tesselode/kira/blob/main/crates/kira/Cargo.toml)). Its **clocks** start sounds and tweens on exact ticks, processed on the audio thread ([clock docs](https://docs.rs/kira/latest/kira/clock/index.html)), and sound handles report playback position. That position is sent from the audio thread to the game, so how often it updates needs measuring; the author raised this trade-off in a rhythm-game request ([kira#7](https://github.com/tesselode/kira/issues/7)). Usable with or without Bevy.
- **Decoding:** symphonia covers wav, flac, mp3 and vorbis natively but has no native Opus decoder; Opus goes through `symphonia-adapter-libopus` ([README](https://github.com/pdeljanov/Symphonia)).
- **[rodio](https://github.com/RustAudio/rodio)** (0.23): simpler playback library behind `bevy_audio` and ggez. [oddio](https://crates.io/crates/oddio) was last released in 2023.

### Recommendation for prototype (d)

**Bevy + kira (via bevy_kira_audio) + FFmpeg video to a texture + bevy_framepace.** It is the only surveyed option that is actively maintained, permissively licensed and saves real UI and scene work over (c). The others either share the same winit input limit with less benefit (Fyrox, ggez, notan), lack an audio clock (macroquad), or are unmaintained (Tetra, Comfy).

Its weakness is the most important criterion. Stock Bevy only gives frame-quantised input times, on both `main` and 0.20.1, and that won't change until winit ships timestamps and Bevy's winit decoupling lands. So prototype (d) should:

1. measure stock Bevy input precision as a baseline;
2. then try an input shim that stamps events with the OS time before Bevy sees them (patched winit from [winit#4562](https://github.com/rust-windowing/winit/pull/4562), or SDL3 on its own thread feeding Bevy's input messages), and record how much code that took.

If only the shim meets the < 1 ms bias criterion, (d) is really "(c) with Bevy's ECS and UI on top", and that is the comparison to make.

## Summary

| | C# + osu-framework | C# custom (SDL3 + miniaudio) | Rust custom (SDL3 + wgpu + miniaudio) | Rust + Bevy + kira |
|---|---|---|---|---|
| Input timestamps | ✗ update-time | ✓ SDL3 ns | ✓ SDL3 ns | ✗ frame-time (winit); needs a shim |
| Audio clock | BASS | miniaudio | miniaudio / cpal | kira clocks |
| Audio licence | BASS (paid if commercial) | public domain | public domain | MIT/Apache |
| Video | FFmpeg built in | FFmpeg (own code) | FFmpeg (own code) | FFmpeg (own code) |
| UI effort | low | high | high | medium |
| GC pauses | managed | managed | none | none |
| Familiarity | high | high | lower | lower |

Other Rust frameworks, for reference:

| | Windowing / input | Timestamps | Audio | Video | Licence | Maintenance |
|---|---|---|---|---|---|---|
| Bevy | winit 0.30 | ✗ frame-time | rodio, or kira plugin | ✗ | MIT/Apache | very active |
| Fyrox | winit 0.30 | ✗ | fyrox-sound | ✗ | MIT | active |
| macroquad | miniquad | ✗ ([#117](https://github.com/not-fl3/miniquad/issues/117)) | quad-snd (no position) | ✗ | MIT/Apache | steady |
| ggez | winit 0.30 | ✗ | rodio | ✗ | MIT | modest |
| notan | winit 0.30 | ✗ | oddio | ✗ | MIT/Apache | slow maintenance |
| Tetra | SDL3 (`main`) | ✗ dropped | rodio | ✗ | MIT | passive |
