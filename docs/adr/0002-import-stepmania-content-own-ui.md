# ADR-0002: Import StepMania content, build our own UI

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

Players have large StepMania/ITGmania song libraries, and those libraries are the main reason anyone would try a new dance game. StepMania's presentation layer, however, is a large Lua-scripted actor system (themes, `metrics.ini`, BGAnimations, song-level modfiles). Reproducing it faithfully would dominate the project and lock our UI into StepMania's model.

## Decision

- **Import** StepMania content: songs, charts, audio, images/video backgrounds and BG changes. Noteskins come through a converter ([ADR-0013](./0013-noteskin-converter)).
- **Build our own** UI, gameplay presentation and theming system.
- **Do not run** theme Lua or song-level Lua (BGAnimations, FGChanges/modfiles). Songs that depend on them fall back to their static or video backgrounds.
- Chart import supports `.sm` and `.ssc` first, behind an importer plugin interface; `.dwi` and `.ksf` come later. `.sma`, `.bms`/`.bme` and StepMania `.json` are out of scope for now.
- v1 game modes are dance-single and dance-double.

## Consequences

- Freedom to design a modern UX.
- Modfile-heavy songs will look plainer than in ITGmania; their charts still play.
- No Lua runtime is needed.

## Alternatives considered

- **Full theme compatibility (Lua 5.1 + Actor API + metrics):** years of work, and it tightly couples us to StepMania internals.
- **Supporting song Lua only:** still requires most of the Actor API.
