# ADR-0004: Strongly typed language: C# or Rust

- **Status:** Proposed — to be decided by the M1 stack spike
- **Date:** 2026-12-26

## Context

**Strong static typing is a hard requirement.** The specific language is open. The project lead knows C#, F# and TypeScript well, and Rust remains a real candidate.

A dance game is unusually sensitive to timing. Judgments need sub-millisecond-accurate input timestamps, a stable audio clock, and frames free of GC or allocation hitches. Research ([engine candidates](/research/engine-candidates)) found:

- **osu-framework** (C#) has a mature scene graph and UI, but:
  - input events are applied at update time without OS timestamps (osu-framework [#4808](https://github.com/ppy/osu-framework/issues/4808));
  - audio is hard-wired to BASS, which needs a paid licence for commercial use; whether a free Steam release counts as commercial is unclear;
  - there is no backend abstraction for swapping in miniaudio.
- **SDL3** provides nanosecond event timestamps to any engine built on it.
- **miniaudio** (public domain) has usable .NET and Rust bindings; Vorbis and Opus need additional decoders.
- **Rust engines** (Bevy, Fyrox, macroquad, ggez, notan) all get input from winit or miniquad, which don't yet expose OS event timestamps (winit [#1194](https://github.com/rust-windowing/winit/issues/1194), draft [#4562](https://github.com/rust-windowing/winit/pull/4562)). Bevy is the strongest of them, and kira offers audio-thread clocks for scheduling.

## Decision (proposed)

Choose between **C#/.NET** and **Rust** after the M1 spike, which builds four throwaway prototypes:

1. C# + osu-framework + BASS
2. C# custom engine: SDL3 + miniaudio + FFmpeg
3. Rust custom engine: SDL3 + wgpu + miniaudio (or cpal/symphonia) + FFmpeg
4. Rust on an existing engine: Bevy + kira + FFmpeg, measured with stock input and then with an OS-timestamp input shim

**Exit criteria:**

- < 1 ms systematic input bias after calibration;
- no visible frame hitches during gameplay;
- ogg, mp3, wav, flac and opus all decode;
- video stays in sync;
- no blocking licence cost;
- a workable dev loop on Windows, Linux and macOS.

The spike also ports the `Rational` type and SSC tokenizer to options 2 and 3 (option 4 shares option 3's Rust port) to compare how chart code feels in each language.

TypeScript is not a candidate for the game client (weaker typing guarantees; timing risk in a browser/Electron runtime). It remains the choice for web tooling ([ADR-0014](./0014-typescript-tooling)).

## Consequences

- M2 (charts core) waits for this decision; M0 work is language-neutral to avoid idle time.
- The server language will follow the client so scoring code can be shared ([ADR-0009](./0009-own-online-service)).

## Alternatives considered

- **Pick C# + osu-framework now:** fastest start, but it commits early to untimestamped input and BASS licensing.
- **F#:** attractive for core logic; may still be used for engine-free libraries if C# is chosen.
- **Zig/Go/others:** smaller ecosystems for this domain, and less familiar.
