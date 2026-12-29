# Roadmap

The milestones are ordered by dependency. Language-neutral work comes first so we have useful output while the stack is still undecided ([ADR-0004](/adr/0004-language)).

## M0 — Language-neutral groundwork

- Repo skeleton, licences, docs site, ADRs. *(in progress)*
- [Native chart format](/design/chart-format) spec draft, JSON Schema v1, hand-written examples.
- **Oracle theme:** a pure-Lua ITGmania theme that dumps reference data for every song and chart ([ADR-0007](/adr/0007-itgmania-reference-and-lua-oracle)). *Delegated experiment.*

## M1 — Stack spike (time-boxed ~2 weeks)

Four throwaway prototypes, each run as a delegated experiment ([process](/process/experiments)):

| | Prototype |
|---|---|
| a | C# + osu-framework + BASS |
| b | C# custom engine: SDL3 + miniaudio + FFmpeg |
| c | Rust custom engine: SDL3 + wgpu + miniaudio (or cpal/symphonia) + FFmpeg |
| d | Rust on an existing engine: Bevy + kira + FFmpeg ([candidates](/research/engine-candidates#rust-frameworks)) |

Each prototype plays music with scrolling arrows and a video background. Measured:

- audio clock jitter;
- WASAPI-shared latency;
- **input timestamp precision** (keyboard, XInput, 1 kHz HID pad);
- post-calibration judgment bias;
- frame hitches / GC pauses;
- video drift;
- dev experience on all three OSes;
- licence cost.

The `Rational` type and SSC tokenizer are also ported into (b) and (c) to compare how chart code feels in each. **Output:** ADR-0004 accepted.

## M2 — Charts core (no graphics)

- `Rational`, timing data, timing engine (stops, delays, warps).
- Canonical YAML reader/writer, subset linter, schema validation.
- Tolerant `.sm` / `.ssc` importers: encoding detection (UTF-8 → Shift-JIS → Latin-1), malformed-tag recovery, global vs per-chart timing.
- `.ssc` exporter (48-ticks-per-beat snap with warnings).
- CLI: `snt import | export | validate | hash | scan`.
- Corpus tests against oracle output; song cache and scanner benchmark (10k songs < 5 s warm).

## M3 — Playable v1

- Song wheel, gameplay for all v1 note types, X/C/M mods, judgments and life.
- Image/video backgrounds, evaluation screen, local profiles.
- Calibration, input config, test-input screen.
- Noteskin converter ([ADR-0013](/adr/0013-noteskin-converter)).
- ITGmania's gameplay fixes: mine fix, overlapping holds, held-miss tracking, per-player visual delay.

## M4 — Simply Love–level quality of life

- Rich song select: sorts, search, favorites, density graph, pattern analysis.
- In-game feedback: step stats, error bars, measure counter.
- Evaluation: scatter plot, offset histogram, per-column judgment counts.
- Practice mode, courses/marathons, casual mode.

See [Simply Love expectations](/research/simply-love).

## M5 — Editor

- Rational-snap timeline, waveform, assist tick, timing tools, undo/redo, validation.
- Saves the native format; exports `.ssc` on demand.

## M6 — Online service

- Accounts and profiles.
- Leaderboards keyed by chart ID, with ranked and unranked charts.
- Replay-validated scores.
- Step-file registry with versions, ratings and comments.
- Friends, rivals, cloud sync.

## M7 — Distribution and music sourcing

- Steam, installers, portable builds.
- Audio-fingerprint chart matching; Spotify discovery.

## Future ideas

- Multiplayer lobbies and netplay; ITL-style events; quest/unlock events.
- Skill rating; ML difficulty estimation.
- Pad health tools: per-panel timing, held-miss reports.
- Ghost/rival playback, replay viewer.
- Auto-sync from audio onsets; pack sync-bias suggestions.
- Chart diff viewer in the registry.
- Routine/couples, pump/solo modes, `.dwi` / `.ksf` / `.bms`, keysounds.
- Stream overlays, web spectator.
- Accessibility: colorblind noteskins, audio cues, UI scaling.
