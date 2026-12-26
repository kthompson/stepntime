# Native chart format (draft, v1)

- **Status:** Draft. The schema lands with M0; field names may still change until version 1 is frozen.
- **Decisions:** [ADR-0005](/adr/0005-native-chart-format-yaml) (YAML), [ADR-0006](/adr/0006-rational-beat-positions) (rational beats).

## File layout

```
Songs/
  <Pack>/
    pack.snt.yaml                 # pack metadata, sync bias
    <Song>/
      song.snt.yaml               # song metadata, assets, song timing, fingerprint
      charts/
        <slug>.snt.yaml           # one file per chart
      music.ogg  banner.png  bg.png  bg.mp4 ...
```

Charts are separate files so the registry can version and share a chart without its audio or song assets. `<slug>` is derived from steps type and difficulty (such as `dance-single-challenge`) and must be unique within the song.

## YAML subset

Native files are YAML 1.2, restricted to:

- block-style maps and sequences only (**no flow style** `{}` / `[]`);
- **no** anchors, aliases, tags, merge keys, or multiple documents;
- UTF-8 without BOM, LF line endings, final newline;
- **always-quoted strings** for free text, paths, decimals and rational beats. Unquoted scalars are allowed only for integers (`version`, `meter`), booleans (`true`/`false`) and `null`;
- comments are allowed when hand-editing; the canonical writer drops them.

A file that breaks these rules is rejected by the linter before schema validation.

## Value types

| Type | Form | Example |
|---|---|---|
| `Beat` | Quoted rational. `"W"` or `"W+N/D"` with `0 < N < D`, `gcd(N, D) = 1`; `W` may be negative | `"0"`, `"12+3/4"`, `"-1+1/2"` (= −0.5) |
| `Decimal` | Quoted decimal string, parsed exactly | `"140.000"`, `"-0.009"` |
| `Path` | Quoted, relative to the song directory, `/` separators | `"bg/intro.mp4"` |

The canonical writer emits the shortest exact form of each value. Decimals keep the source's digits; trailing zeros are significant only for display.

## `pack.snt.yaml`

```yaml
version: 1
name: "Example Pack"
credit: "Example Pack Authors"
syncBias: "itg"   # "itg" (+9 ms historical ITG convention) | "none"
```

The sync bias is applied at load time; it is never baked into charts.

## `song.snt.yaml`

```yaml
version: 1
title: "Example Song"
subtitle: "(Extended Mix)"
artist: "Example Artist"
transliteration:
  title: "Example Song"
  subtitle: ""
  artist: "Example Artist"
genre: "Trance"
credit: "Simfile author"
assets:
  music: "music.ogg"
  banner: "banner.png"
  background: "bg.png"
  jacket: null
preview:
  start: "45.120"
  length: "12.000"
offset: "-0.009"
timing:
  bpms:
    - beat: "0"
      bpm: "140.000"
    - beat: "128"
      bpm: "70.000"
  stops:
    - beat: "64+1/2"
      seconds: "0.214"
  timeSignatures:
    - beat: "0"
      numerator: 4
      denominator: 4
backgroundChanges:
  - beat: "0"
    file: "bg.mp4"
    rate: "1.000"
    transition: ""
    effect: ""
fingerprint:
  chromaprint: null
  durationSeconds: "123.456"
```

### Timing segments

Empty segment lists are omitted (an absent key means "no segments"), which keeps flow-style `[]` out of the format. Segments within a list are sorted by beat.

| Key | Fields | Meaning |
|---|---|---|
| `bpms` | `beat`, `bpm` | Tempo from `beat` |
| `stops` | `beat`, `seconds` | Pause *after* the note at `beat` |
| `delays` | `beat`, `seconds` | Pause *before* the note at `beat` |
| `warps` | `beat`, `length` (Beat) | Skip `length` beats instantly |
| `timeSignatures` | `beat`, `numerator`, `denominator` | Display/measure grouping |
| `tickcounts` | `beat`, `ticks` | Hold combo ticks per beat |
| `combos` | `beat`, `hit`, `miss` | Combo multipliers |
| `speeds` | `beat`, `ratio`, `duration`, `unit` (`beats`/`seconds`) | Scroll-speed ramp |
| `scrolls` | `beat`, `ratio` | Scroll-rate change |
| `fakes` | `beat`, `length` | Region where notes are unjudged |
| `labels` | `beat`, `text` | Editor/section labels |

Semantics follow ITGmania's `TimingData` exactly; the oracle tests ([ADR-0007](/adr/0007-itgmania-reference-and-lua-oracle)) enforce this.

## `charts/<slug>.snt.yaml`

```yaml
version: 1
stepsType: "dance-single"
difficulty: "challenge"
meter: 12
description: ""
credit: "Chart author"
timing: null
notes: |
  1000
  0100
  0010
  0001
  ,
  2000
  0000
  3000
  0M00
```

- `stepsType`: `dance-single` (4 columns) or `dance-double` (8 columns) in v1.
- `difficulty`: `beginner`, `easy`, `medium`, `hard`, `challenge` or `edit`.
- `timing`: `null` to use the song's timing, or a full timing map (same shape as the song's `timing`, plus `offset`) to override it, matching SSC split timing.

### Note block

- Measures are separated by a line containing only `,`.
- Each measure has `R` rows, where `R` ≥ 1. A note on row `r` of measure `m` is at beat `4·m + 4·r/R`, reduced.
- Every row has exactly one character per column.
- The canonical writer uses the **minimal `R`** that places every note in the measure exactly.
- No comments or blank lines inside the block.

| Char | Meaning |
|---|---|
| `0` | Empty |
| `1` | Tap |
| `2` | Hold head |
| `4` | Roll head |
| `3` | Hold/roll tail |
| `M` | Mine |
| `L` | Lift |
| `F` | Fake |

Keysounds (`K`, `[n]`) and attacks (`A`) are not part of v1. New note types will be added to this table with the format version that introduced them.

## Chart identity

`chartId` = SHA-256 (hex) of a canonical serialisation of the chart's **gameplay content**:

- `stepsType`;
- the canonical note block;
- the effective timing (the chart override, or the song timing, plus offset).

Display metadata (titles, credit, meter, description) is excluded, so cosmetic edits don't change a chart's identity. `chartId` keys leaderboards and registry versions.

The pack `syncBias` is **excluded**: the same notes and timing make the same chart and share one leaderboard, whichever pack they came from.

GrooveStats chart hashes are never stored. We compute them only inside the oracle test suite ([ADR-0007](/adr/0007-itgmania-reference-and-lua-oracle)).

## Versioning

- Every file carries an integer `version`. JSON Schemas live at `schemas/v{N}/`.
- Readers accept every version ≤ current and migrate it forward in memory. Writers always emit the current version.
- Keys prefixed with `x-` are extensions: preserved on round-trip, ignored by the game. Any other unknown key is a validation error.

## Conversion

- **Import** from `.sm` / `.ssc`: `.sm` global timing becomes song `timing`; `.ssc` per-chart timing becomes the chart's `timing` override. Encodings are detected (UTF-8 → Shift-JIS → Latin-1) and every quirk handled is recorded as an import diagnostic.
- **Export** to `.ssc`: positions snap to 48 ticks per beat; each inexact note produces a warning.
- **Cache:** a binary cache keyed by file hash + format version stores parsed songs for fast library scans.
