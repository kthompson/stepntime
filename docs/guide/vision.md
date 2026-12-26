# Vision

Step n Time is a new dance rhythm game. It is **compatible with StepMania content but not a StepMania clone**: we import songs, charts and noteskins, and build our own UI, gameplay presentation, editor and online service.

## Goals

- **Content compatibility.** Play existing `.sm` / `.ssc` songs, with timing that matches ITGmania ([ADR-0002](/adr/0002-import-stepmania-content-own-ui), [ADR-0007](/adr/0007-itgmania-reference-and-lua-oracle)).
- **Media parity with StepMania.** Audio in ogg, mp3, wav, flac and opus; video backgrounds and image/video BG changes.
- **Competitive-grade gameplay.** ITG, FA+ and EX scoring ([ADR-0008](/adr/0008-scoring-systems)), audio and visual calibration, and the feedback ITG players expect from Simply Love.
- **Our own chart format.** Documented, versioned, diff-friendly and exact ([ADR-0005](/adr/0005-native-chart-format-yaml), [ADR-0006](/adr/0006-rational-beat-positions)).
- **A first-class editor.** Charts authored in Step n Time can be published to the registry.
- **Online service (later).** Accounts, leaderboards, rivals, replay-validated scores, and a step-file registry ([ADR-0009](/adr/0009-own-online-service)).
- **Portable by construction.** Windows first; nothing that would block Linux or macOS ([ADR-0010](/adr/0010-platform-targets)).

## Non-goals

- Running StepMania themes or theme Lua. Song-level Lua (BGAnimations, modfiles) is also out; songs that use it fall back to their image/video backgrounds.
- Sharing or hosting music. The registry stores step files only.
- C++ in our code base ([ADR-0003](/adr/0003-no-cpp)).

## Content we support at launch

| Area | v1 |
|---|---|
| Chart formats (import) | `.sm`, `.ssc` (plugin interface for `.dwi`, `.ksf` later) |
| Chart export | `.ssc` (after v1) |
| Game modes | dance-single, dance-double |
| Note types | tap, hold, roll, mine, lift, fake |
| Input | keyboard, gamepad/XInput, USB HID dance pads |
| Audio | ogg, mp3, wav, flac, opus |
| Video | FFmpeg-decoded backgrounds |

## Music sourcing

Local files only for now. Later:

- **Audio fingerprints** (Chromaprint/AcoustID) to match a registry chart to a file the player already owns, with automatic offset alignment.
- **Spotify for discovery only:** playlists and "find charts for this playlist". Spotify's terms forbid synchronised playback, and its API doesn't expose the raw audio stream we would need.
