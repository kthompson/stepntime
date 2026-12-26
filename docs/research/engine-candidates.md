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

## Summary

| | C# + osu-framework | C# custom (SDL3 + miniaudio) | Rust custom (SDL3 + wgpu + miniaudio) |
|---|---|---|---|
| Input timestamps | ✗ update-time | ✓ SDL3 ns | ✓ SDL3 ns |
| Audio licence | BASS (paid if commercial) | public domain | public domain |
| UI effort | low | high | high |
| GC pauses | managed | managed | none |
| Familiarity | high | high | lower |
