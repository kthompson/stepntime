# Spike prototype (b): C# + SDL3 + miniaudio + FFmpeg

Throwaway prototype for the [M1 stack spike](../../docs/experiments/0002-stack-spike.md) ([#16](https://github.com/kthompson/stepntime/issues/16)). It implements the [measurement harness](../../docs/experiments/0002-stack-spike-harness.md) and writes `results-b.json`. This code is not merged into `main`.

## Layout

| Path | What |
|---|---|
| `native/snt_audio.c` | ~300 lines of C glue over miniaudio 0.11.26 (single header, fetched into `native/`). The playback and capture callbacks run here, so the audio thread never enters .NET. |
| `src/` | The game loop: SDL3 window, renderer and events ([ppy.SDL3-CS](https://github.com/ppy/SDL3-CS) bindings), FFmpeg audio and video decoding ([FFmpeg.AutoGen](https://github.com/Ruslan-B/FFmpeg.AutoGen)), the XTest injector, GC monitor and results writer. |
| `chart/`, `tests/` | The `Rational` and MSD (`.sm`/`.ssc`) tokenizer ports, with xUnit tests against `tests/fixtures/stepmania`. |
| `gen-fixtures.sh` | Generates the harness fixtures with `ffmpeg`. |
| `run-harness.sh` | Runs a session headless on a PipeWire null sink. |

## Running

```sh
native/build.sh                          # cc/clang; builds bin/libsnt_audio.{so,dylib} or snt_audio.dll
dotnet test tests                        # chart ports
./run-harness.sh "$(git rev-parse HEAD)" # Linux: Xvfb + null sink, ~3 minutes
```

`SpikeB.dll` never opens the default audio device: it needs `--null-audio` (miniaudio's null backend) or `--sink <name>`, and refuses to start if that exact device isn't found. `run-harness.sh` also runs a silent `--probe-audio` pass and checks with `pactl` that the stream is on the null sink before playing anything.

## How it measures

- **Audio clock.** The playback callback records the frames handed to the device and the host time on each buffer. A first-order loop filters these into a line (position against host time) published under a seqlock, and every thread reads the clock by evaluating that line. Raw callback times were too jittery to use directly (a 1–3 ms sawtooth on the null backend).
- **Input.** The injector sends key presses into the Xvfb server with XTest. SDL3's X11 backend stamps key events with `SDL_GetTicksNS()` when it pumps events, not the X event time. So the prototype installs `SDL_SetX11EventHook` and reads the X server's `KeyPress.time` (CLOCK_MONOTONIC in ms) as `osNs`. Each press is judged at the audio clock evaluated at `osNs`. SDL's own timestamp is kept as `sdlNs` in the results for comparison.
- **Frames.** Xvfb has no vsync, so a frame limiter paces to 60 Hz. It sleeps in 1 ms steps, pumping events between them, then spins the last 3 ms.
- **Video.** FFmpeg decodes on the render thread. Each frame shows the video frame nearest to the audio time.
- **GC.** An in-process `EventListener` on the runtime's GC events (SuspendEE to RestartEE).
