# Experiment 0002: measurement harness

How every [M1 stack spike](./0002-stack-spike) prototype measures itself and writes its results file. Every prototype implements this spec in its own language, so the numbers compare like for like. [`tools/spike-analysis`](https://github.com/kthompson/stepntime/tree/main/tools/spike-analysis) turns the results files into the report tables.

## Clocks

- **Host time** is the OS monotonic clock at its finest resolution: `QueryPerformanceCounter` on Windows, `CLOCK_MONOTONIC` on Linux and `mach_absolute_time` on macOS. It is written as integer nanoseconds since the harness started (`*Ns` fields), so values stay well inside a JSON number's exact range.
- **Audio time** is the prototype's own playback clock in seconds since the song started (`*S` fields). It is the clock the prototype judges and scrolls with, for example the miniaudio playback position in (b), or the BASS channel position in (a).
- When an API gives timestamps in another clock (for example, SDL3 event timestamps), the prototype converts them to host time and notes how in its report.

## Fixtures

The harness generates its fixtures with `ffmpeg`, so nothing copyrighted is needed:

```sh
# 90 s click track: a 10 ms 1 kHz click every 0.5 s (120 BPM)
ffmpeg -f lavfi -i "aevalsrc='if(lt(mod(t,0.5),0.01),sin(2*PI*1000*t),0)':s=48000:d=90" clicks.wav
ffmpeg -i clicks.wav -c:a libvorbis clicks.ogg
ffmpeg -i clicks.wav -c:a libmp3lame clicks.mp3
ffmpeg -i clicks.wav -c:a flac clicks.flac
ffmpeg -i clicks.wav -c:a libopus clicks.opus
# 90 s background video with burned-in timestamps
ffmpeg -f lavfi -i testsrc2=size=1280x720:rate=30:duration=90 -c:v libx264 -pix_fmt yuv420p background.mp4
```

The chart is built in code: note *i* is at `2.0 + 0.5 × i` seconds of audio time, in lane `i mod 4`. Calibration uses notes 0–31 and judgment uses notes 32–159.

## Injector

The injector is a thread inside the prototype that sends synthetic key presses through the OS input stack, so the events get real OS timestamps:

| OS | Mechanism | Devices |
|---|---|---|
| Windows | `SendInput` | keyboard |
| Linux | `uinput` virtual devices | keyboard, gamepad |
| macOS | `CGEventPost` | keyboard |

For each note, the injector waits until the audio clock reaches the note's time, sends the key-down for its lane, records `injectedNs`, and sends the key-up 30 ms later. It busy-waits for the last 2 ms so injection jitter stays well below the 1 ms criterion. The prototype then handles the event normally: it records the event's OS timestamp (`osNs`), the host time its event loop received it (`receivedNs`), and the audio time it judged the press at (`judgedS`).

If the stack can't supply an OS timestamp (for example, osu-framework or stock Bevy), `osNs` is the timestamp the stack does supply (usually the frame time), and `timestampSource` is `frame`.

## Session

One run, with no user input, takes under 10 minutes:

1. **Warm-up** (5 s): load the fixtures, start the audio and video, discard measurements.
2. **Clock** (30 s): play `clicks.wav` and sample the audio time against host time at 1 kHz from a separate thread → `audioClock`.
3. **Latency**: read the API's reported output latency, and if loopback capture is available, time 20 clicks from submission to capture → `latency`.
4. **Calibration** (16 s): inject notes 0–31. The calibration offset is the mean of their raw offsets (`judgedS − targetS`) → `input.calibrationOffsetMs`.
5. **Judgment** (64 s): inject notes 32–159 with the calibration offset applied, with the video background playing. Record every frame's present time → `frames`, GC pauses → `gc`, and video drift → `video`.
6. **Decode**: decode each audio fixture to the end → `decode`.

Steps 4 and 5 are one playthrough of `clicks.ogg` with the chart and the video.

`devLoop` and `licence` come from the prototype's CI and its dependency review. The agent adds them to the results file before running the analysis.

## Results file

One UTF-8 JSON file per prototype run, named `results-<id>[-<variant>].json`. Keys are camelCase. A section the prototype can't measure is `null`, and the report shows it as "n/a". A sample is in [`tools/spike-analysis/samples/synthetic.json`](https://github.com/kthompson/stepntime/blob/main/tools/spike-analysis/samples/synthetic.json).

| Field | Type | Meaning |
|---|---|---|
| `format` | `"stepntime-spike-results"` | Identifies the file. |
| `version` | `1` | Format version. |
| `prototype.id` | `"a"` … `"d"` | Prototype letter. |
| `prototype.variant` | string or `null` | Distinguishes several runs of one prototype, for example stock vs. shimmed input in (d). |
| `prototype.name` | string | Stack summary. |
| `prototype.commit` | string | Commit of the `spike/*` branch that ran. |
| `environment.os` | string | OS name, version and build, for example `Windows 11 24H2 (26100.2605)`. |
| `environment.machine` | `"local"` or `"ci"` | Where the run happened. |
| `environment.cpu`, `environment.gpu` | string | As reported by the OS. |
| `environment.audio` | object or `null` | `device`, `api` (for example `WASAPI shared`), `sampleRate`, `bufferFrames`. `null` when there is no audio device. |
| `environment.display.refreshHz` | number | Refresh rate of the display the window ran on. |
| `environment.versions` | object | Runtime and library versions, for example `{ ".NET": "9.0.1", "SDL": "3.2.4" }`. |
| `audioClock` | array or `null` | `{ hostNs, audioS }` samples from the clock phase. |
| `latency` | object or `null` | `reportedMs` (number or `null`) and `loopbackMs` (array of numbers, may be empty). |
| `input.timestampSource` | `"os"` or `"frame"` | Where `osNs` comes from. |
| `input.calibrationOffsetMs` | number | The offset the prototype applied during judgment. |
| `input.events` | array | One per injected press: `phase` (`calibration` or `judgment`), `device` (`keyboard` or `gamepad`), `lane`, `injectedNs`, `osNs`, `receivedNs`, `targetS`, `judgedS`. `judgedS` is the raw audio time, before the calibration offset. |
| `frames.presentNs` | array of numbers | Present time of every frame in the judgment phase. |
| `gc` | object or `null` | `collector` (string) and `pauses` (array of `{ startNs, durationMs, generation }`). `null` for runtimes without a GC. |
| `video` | object or `null` | `fps` and `samples` (array of `{ audioS, ptsS }`): the PTS of the video frame on screen at each rendered frame. |
| `decode` | array | `{ format, codec, ok, decodedS, expectedS, note }` for `ogg`, `mp3`, `wav`, `flac` and `opus`. |
| `devLoop` | array | `{ os, build, cleanBuildS, incrementalBuildS, note }` for `windows`, `linux` and `macos`. `build` is `ok` or `fail`. |
| `licence` | object | `blockingCost` (boolean) and `notes`. |

## Analysis

`pnpm report <results files…>` prints Markdown tables with one row per results file. The definitions are:

- **Audio clock:** least-squares fit of `audioS` against host seconds. Jitter is the SD and max absolute value of the residuals, in ms. Rate error is `(slope − 1) × 10⁶` ppm.
- **Input timestamps:** OS timestamp error is `osNs − injectedNs`, and delivery delay is `receivedNs − osNs`, both as p50 and p99 in ms (nearest-rank percentiles).
- **Judgment:** the raw offset is `(judgedS − targetS) × 1000` ms. The calibration offset is recomputed as the mean raw offset of the calibration phase and shown next to the reported one. Bias is the mean of `raw − calibrationOffsetMs` over the judgment phase, with its SD and max absolute value.
- **Frames:** intervals between consecutive `presentNs`. A hitch is an interval over 1.5 × `1000 / refreshHz` ms.
- **Video:** drift is `(ptsS − audioS) × 1000` ms, with its mean, max absolute value and last value. It is in sync if the max absolute drift is at most `1000 / fps` ms.
- **Exit criteria:** one row per prototype that checks each criterion in the [brief](./0002-stack-spike#exit-criteria).
