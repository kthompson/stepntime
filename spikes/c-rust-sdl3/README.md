# Spike prototype (c): Rust + SDL3 + wgpu + miniaudio + FFmpeg

Throwaway prototype for the [M1 stack spike](../../docs/experiments/0002-stack-spike.md) ([#17](https://github.com/kthompson/stepntime/issues/17)). It implements the [measurement harness](../../docs/experiments/0002-stack-spike-harness.md) and writes `results-c.json`. This code is not merged into `main`.

## Layout

| Path | What |
|---|---|
| `native/snt_ma.c` | ~150 lines of C over miniaudio 0.11.26 (single header). It only opens devices by exact name; the playback and capture callbacks are Rust functions. |
| `src/audio.rs` | The callbacks, the audio clock (seqlock-published line, as in (b)) and the loopback click. |
| `src/media.rs` | FFmpeg audio and video decoding through [ffmpeg-next](https://crates.io/crates/ffmpeg-next). |
| `src/render.rs` | wgpu: the video as three R8 planes converted in the shader, and instanced rectangles for notes. |
| `src/x11input.rs` | The XTest injector and the X event hook that reads `KeyPress.time`. Linux only; other OSes get a stub so they still build. |
| `src/main.rs` | SDL3 window and events ([sdl3](https://crates.io/crates/sdl3) crate), the frame loop, the session phases and the results writer. |
| `chart/` | `Rational` and MSD (`.sm`/`.ssc`) tokenizer ports with the same test cases as (b), run against `tests/fixtures/stepmania` (#18). |
| `gen-fixtures.sh` | Generates the harness fixtures with `ffmpeg`. |
| `run-harness.sh` | Runs a session headless on a PipeWire null sink. |

## Running

The prototype links our own FFmpeg (BtbN's LGPL shared 9.1 build) and SDL3. `env.sh` points at them in `~/.local/opt`; nothing is installed system-wide. `bindgen` (for ffmpeg-sys-next) needs a `libclang.so`.

```sh
. ./env.sh
cargo test -p chart                      # chart ports
./run-harness.sh "$(git rev-parse HEAD)" # Linux: Xvfb + lavapipe + null sink, ~3 minutes
```

CI (`.github/workflows/spike-c.yml`) builds SDL3 from source instead (`--features sdl-from-source`).

`spike-c` never opens the default audio device: it needs `--null-audio` (miniaudio's null backend) or `--sink <name>`. It refuses a sink whose `factory.name` isn't `support.null-audio-sink`, and refuses if the opened device isn't exactly that sink. `run-harness.sh` also sets `PULSE_SINK` to the null sink and runs a silent `--probe-audio` pass, checking with `pactl` that every stream from the probe's process is on the null sink before anything plays.

## How it measures

- **Audio clock.** The Rust playback callback records the frames handed to the device and the host time on each buffer. A first-order loop filters these into a line (position against host time) published under a seqlock; every thread reads the clock by evaluating that line. Same filter as (b).
- **Input.** XTest into Xvfb. SDL3's X11 backend stamps key events with `SDL_GetTicksNS()` at pump time, so the prototype installs `SDL_SetX11EventHook` and reads the X server's `KeyPress.time` (CLOCK_MONOTONIC in ms) as `osNs`. Each press is judged at the audio clock evaluated at `osNs`. SDL's own timestamp is kept as `sdlNs`.
- **Frames.** Xvfb has no vsync, so a frame limiter paces to 60 Hz (1 ms sleeps with event pumping, then a 3 ms spin). wgpu presents in Mailbox mode: Immediate blocks in `XPutImage` under Xvfb.
- **Video.** FFmpeg decodes on the render thread with frame threading (4 threads). Each frame shows the video frame nearest to the audio time; `diagnostics.latestPtsS` also records the latest frame at or before it.
- **Allocations.** No GC, so `gc` is `null`. A counting global allocator reports heap allocations during the judgment phase instead, split by part of the frame.
