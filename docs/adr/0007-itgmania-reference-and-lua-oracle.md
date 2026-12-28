# ADR-0007: ITGmania as reference; Lua oracle for tests

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

Our players' expectations come from **ITGmania** (a StepMania 5.1 fork) with the **Simply Love** theme. Its parsing and timing are the de facto standard for ITG-style content. StepMania 5 is kept for comparison. We need automated proof that our importer agrees with it, without writing C++ ([ADR-0003](./0003-no-cpp)).

Research ([ITGmania Lua oracle](/research/itgmania-oracle)) found that ITGmania's Lua API exposes:

- song metadata and BG changes;
- per-chart metadata, plus whether a chart has its own timing;
- every timing segment list;
- `GetElapsedTimeFromBeat`;
- the GrooveStats chart hash;
- file writing through `RageFileUtil`.

It does **not** expose individual notes or the song offset.

## Decision

- ITGmania (`release` branch) is the **reference implementation**. StepMania 5 is secondary.
- Build an **oracle theme**: a minimal pure-Lua ITGmania theme that, on startup, dumps the reachable data for every song and chart to JSON.
- Compare notes using the **GrooveStats chart hash (v3)**: SHA-1 of the minimised SM note string plus the BPM list. We implement the same algorithm, so equal hashes mean identical notes and BPMs. Per-type note counts (radar values, if bound) narrow down mismatches.
- The offset is derived from `GetElapsedTimeFromBeat(0)`.
- Corpus tests run locally against real packs (never committed) and in CI against CC/self-authored fixtures.

## Consequences

- No C++ harness to maintain.
- A hash mismatch shows *that* notes differ, not *where*. We'll localise with radar counts, our own `.ssc` re-export diffs, and possibly ITGmania's song cache files (to be investigated).
- Running the oracle requires building ITGmania once (initialising its submodules).
- [Experiment 0001](/experiments/0001-oracle-theme) built the theme. It confirmed that radar values are bound and found that the song cache holds no notes.

## Alternatives considered

- **C++ test harness linking ITGmania's loaders:** exact per-note data, but it's C++.
- **Patching ITGmania to add Lua bindings:** C++ again, and it diverges from the reference.
- **Comparing only against our own expectations:** doesn't catch compatibility bugs.
