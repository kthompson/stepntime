# ADR-0015: One file per song

- **Status:** Accepted
- **Date:** 2026-12-26
- **Amends:** [ADR-0005](./0005-native-chart-format-yaml) (file layout of the native format)

## Context

The first draft of the [native chart format](/design/chart-format) split each song across several files: a `song.snt.yaml` for metadata, assets and timing, and one `charts/<slug>.snt.yaml` per chart. The aim was to let the registry version and share one chart on its own.

That layout has costs:

- It doesn't match StepMania. A `.sm` or `.ssc` file holds a whole song (metadata, timing and every chart), so import and export have to split and rejoin files.
- An edit that touches the song and its charts together (for example a BPM fix) spans several files, which can't be saved or reviewed as one change.
- Each chart needs a unique file name, and imported songs with several `edit` charts break the naming rule ([#2](https://github.com/kthompson/stepntime/issues/2)).

## Decision

- Each song directory holds **one native file, the song** (`song.snt.yaml`). It contains the song metadata, asset paths, song timing, fingerprint and **every chart**, in a `charts` list. The per-chart `charts/<slug>.snt.yaml` files go away. `pack.snt.yaml` stays as it is.
- **Naming:** a pack is a folder of songs; a song is the one file per song; a **chart** is one step sequence inside it (StepMania's `Steps`).
- Within a song, a chart is keyed by **`stepsType` + `difficulty`** (`beginner` … `challenge`, `custom`). Several `custom` charts (StepMania's `Edit`) for the same steps type are told apart by a unique `id` slug, decided in #2.
- `chartId` keeps its name and stays a **per-chart** content hash with the same inputs (steps type, notes and effective timing), so leaderboards stay keyed by it.
- The other format rules from ADR-0005 (YAML subset, schema validation, canonical writer, versioning) are unchanged.

The specification is updated in [Native chart format](/design/chart-format).

## Consequences

- A song file maps one-to-one onto a `.ssc` file, so import and export are file-for-file.
- Edits to a song are atomic: one file, one save, one diff.
- File names no longer come from steps type and difficulty; #2 becomes a question about the edit key inside the file.
- The registry versions and shares **whole song files**, not single charts. Publishing a new chart for an existing song means publishing a new version of its song file.
- Authorship credit is **per chart** (`credit` on each entry), alongside the song-level simfile credit.
- Edits to different charts of a song touch the same file, so concurrent edits by different authors can conflict.
- Leaderboards are unaffected, because `chartId` is still computed per chart.

## Alternatives considered

- **Separate song and per-chart files (the previous draft):** lets the registry share a single chart, but doesn't match `.ssc`, makes song-wide edits non-atomic, and needs unique per-chart file names.
- **Two files per song (metadata and timing in one, all charts in the other):** still two files per song and no closer to `.ssc`.
