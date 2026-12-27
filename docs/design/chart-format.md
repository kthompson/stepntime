# Native chart format (draft, v1)

- **Status:** Draft. The schema lands with M0; field names may still change until version 1 is frozen.
- **Decisions:** [ADR-0005](/adr/0005-native-chart-format-yaml) (YAML), [ADR-0006](/adr/0006-rational-beat-positions) (rational beats), [ADR-0015](/adr/0015-one-file-per-song) (one file per song).
- **Terms:** see the [glossary](/guide/glossary).

## Concepts

This section explains the vocabulary for readers who have never used StepMania. The rest of the page assumes it.

### Packs, songs and charts

```
Pack "Example Pack"                       a folder of songs
└── Song "Example Song"                   song.snt.yaml: metadata, assets, timing, every chart
    ├── Chart  dance-single  Easy       meter 4
    ├── Chart  dance-single  Challenge  meter 12
    └── Chart  dance-double  Hard       meter 10
```

- A **[pack](/guide/glossary#pack)** is a folder of songs released together, usually by one group of authors. It is the unit players download and install.
- A **[song](/guide/glossary#song)** is one piece of music. Its one native file, `song.snt.yaml`, holds everything about it: title and artist, the paths to its audio and art, the **timing** (where the beats fall in the audio), and every chart. It plays the role of a StepMania `.ssc` file.
- A **[chart](/guide/glossary#chart)** is one playable sequence of steps inside the song file, written for one [steps type](#steps-type-and-columns) at one [difficulty](#difficulty-and-meter). It is what you actually play. StepMania calls a chart `Steps`; players also say "stepchart" or "difficulty".

A song usually has several charts (Easy, Medium, Hard and so on) that all play over the same audio and, in most cases, the same timing. A chart can carry its own timing instead ([split timing](/guide/glossary#split-timing)); this is rare and mostly used when a chart wants different stops or scroll effects.

### Steps type and columns

The **[steps type](/guide/glossary#steps-type)** says which game and pad layout a chart is for, which fixes its number of **[columns](/guide/glossary#column)** (one per arrow or panel). v1 supports two:

| Steps type | Columns | Played on |
|---|---:|---|
| `dance-single` | 4 (left, down, up, right) | one pad |
| `dance-double` | 8 (two sets of 4) | both pads, by one player |

### Difficulty and meter

These are two different things:

- **[Difficulty](/guide/glossary#difficulty)** is a named *slot*: `beginner`, `easy`, `medium`, `hard`, `challenge` or `custom`. Within a song, a chart is identified by its steps type and difficulty, so there is at most one chart per pair. `custom` is for extra charts (StepMania's `Edit` charts); each one also has a short, unique `id` such as `marathon-mix`, so a custom chart is identified by steps type, `custom` and its `id`.
- **[Meter](/guide/glossary#meter)** is the chart author's numeric *rating* of how hard the chart is (for example 1–20 in ITG-style content). A "Hard 9" and a "Challenge 9" are both rated 9 but sit in different slots.

### Beats and timing

Notes are not placed in seconds. They are placed in **[beats](/guide/glossary#beat)** of the music, and the song's **[timing data](/guide/glossary#timing-data)** turns beats into seconds:

- **[Offset](/guide/glossary#offset)**: where beat 0 falls in the audio, with the same sign as StepMania's `#OFFSET`: beat 0 is at **−offset** seconds from the start of the audio file. For example, `offset: "-0.250"` puts beat 0 at 0.25 s into the audio.
- **[BPMs](/guide/glossary#bpm)**: the tempo, which may change at given beats.
- **[Stops](/guide/glossary#stop)** and **[delays](/guide/glossary#delay)**: pauses in the scrolling, measured in seconds. A stop pauses *after* the note at its beat; a delay pauses *before* it.
- **[Warps](/guide/glossary#warp)**: jump instantly over a range of beats.
- Other segments (scroll speed, labels, time signatures and so on) are listed under [Timing segments](#timing-segments).

Four beats make a **[measure](/guide/glossary#measure)**. Within a measure, notes sit on rows; a measure split into 16 rows holds 16th notes, one split into 12 rows holds triplets (12th notes), and so on.

**Why rational beats?** StepMania stores notes on a grid of 48 positions per beat, which can't represent some rhythms exactly (a 20th note is 1/5 of a beat, and 48 isn't divisible by 5). It also stores timing segments as floating-point numbers, which round. We store every position as an exact fraction such as `"64+1/2"` (beat 64.5), so editing, hashing and converting never lose precision ([ADR-0006](/adr/0006-rational-beat-positions)).

### Note types in v1

| Note | What the player does |
|---|---|
| [Tap](/guide/glossary#tap) | Step on the panel at the right time. |
| [Hold](/guide/glossary#hold) | Step and keep the panel held until the tail. |
| [Roll](/guide/glossary#roll) | Like a hold, but the panel must be tapped repeatedly until the tail. |
| [Mine](/guide/glossary#mine) | Avoid: stepping on (or holding) the panel when it passes costs points. |
| [Lift](/guide/glossary#lift) | Release the panel at the right time. |
| [Fake](/guide/glossary#fake) | Drawn, but never judged. |

### A small example

The first chart in the [song example](#song-snt-yaml) has two measures of four rows each, so each row is one beat apart:

| Beat | Column 1 | Column 2 | Column 3 | Column 4 |
|---:|---|---|---|---|
| 0 | tap | | | |
| 1 | | tap | | |
| 2 | | | tap | |
| 3 | | | | tap |
| 4 | hold starts | | | |
| 6 | hold ends | | | |
| 7 | | mine | | |

### How this maps to `.sm` and `.ssc`

StepMania songs are stored as **[simfiles](/guide/glossary#simfile)**: one `.sm` or `.ssc` text file per song directory, holding the song metadata, its timing and all of its charts. `.ssc` is the newer format and allows per-chart timing; `.sm` has only song-wide timing. The native song file has the same scope: one file per song.

| StepMania | Native format |
|---|---|
| Song group folder | Pack folder plus `pack.snt.yaml` |
| One `.sm` / `.ssc` file | One `song.snt.yaml` file |
| Song header and timing tags | Top-level keys of `song.snt.yaml` |
| One `#NOTES` (`.sm`) or `#NOTEDATA` (`.ssc`) section | One entry in `charts` |
| Note rows at 48 positions per beat, float beats | Rows at any count per measure, rational beats |

See [Conversion](#conversion) for the import and export rules.

## File layout

```
Songs/
  <Pack>/
    pack.snt.yaml                 # pack metadata, sync bias
    <Song>/
      song.snt.yaml               # song metadata, assets, song timing, fingerprint, every chart
      music.ogg  banner.png  bg.png  bg.mp4 ...
```

Each song directory has exactly one native file, so a song can be imported, exported, edited and shared as a single file, without its audio or other assets ([ADR-0015](/adr/0015-one-file-per-song)).

## YAML subset

Native files are YAML 1.2, restricted to:

- block-style maps and sequences only (**no flow style** `{}` / `[]`);
- **no** anchors, aliases, tags, merge keys, or multiple documents;
- UTF-8 without BOM, LF line endings, final newline;
- **always-quoted strings** for free text, paths, decimals and rational beats. Unquoted scalars are allowed only for integers (`version`, `meter`) and booleans (`true`/`false`). `null` isn't used: a missing value is a missing key (see [Required and optional fields](#required-and-optional-fields));
- comments are allowed when hand-editing; the canonical writer drops them.

A file that breaks these rules is rejected by the linter before schema validation.

## Value types

| Type | Form | Example |
|---|---|---|
| `Beat` | Quoted rational. `"W"` or `"W+N/D"` with `0 < N < D`, `gcd(N, D) = 1`; `W` may be negative | `"0"`, `"12+3/4"`, `"-1+1/2"` (= −0.5) |
| `Decimal` | Quoted decimal string, parsed exactly | `"140.000"`, `"-0.009"` |
| `Path` | Quoted, relative to the song directory, `/` separators | `"bg/intro.mp4"` |

The canonical writer emits the shortest exact form of each value. Decimals keep the source's digits; trailing zeros are significant only for display.

## Required and optional fields

- A field is **optional** when it has a sensible default. Leaving it out means "use the default". Only fields with no sensible default, the song's identity and content, are **required**.
- `null` is never a value. "No banner" or "no chart timing override" is written by leaving the key out.
- The canonical writer omits every optional field that equals its default (Decimals are compared by value, so `"1.000"` equals a default of `"1"`), and omits a map that is left empty.
- The examples below are in canonical form, so fields at their default don't appear in them.

Each file's fields are listed with the file. A field of a map that is itself optional applies only when the map is present.

## `pack.snt.yaml`

```yaml
version: 1
name: "Example Pack"
credit: "Example Pack Authors"
syncBias: "itg"   # "itg" | "none"
```

| Field | Type | Required | Default |
|---|---|---|---|
| `version` | integer | yes | |
| `name` | string | no | the pack directory name |
| `credit` | string | no | `""` |
| `syncBias` | `"itg"` &#124; `"none"` | no | `"none"` |

The default `syncBias` is what a pack file without the key means. Which value the importer writes for an imported pack is a separate question ([#6](https://github.com/kthompson/stepntime/issues/6)).

`syncBias` says which sync convention the pack's charts follow:

| Value | Meaning | Added to every chart's effective offset at load |
|---|---|---:|
| `"itg"` | The pack follows the historical ITG sync convention. | −0.009 s |
| `"none"` | The pack is synced to the audio (null sync). | 0 |

A chart's effective offset is the `timing.offset` of its effective timing: its `timing` override's `offset`, or the song's `timing.offset` when the chart has no override. The value is added the way ITGmania adds it to `#OFFSET`, so −0.009 s moves beat 0, and so every note, 9 ms **later** relative to the audio. This normalises an ITG-synced pack to null sync. This matches ITGmania, where a pack whose `Pack.ini` has `SyncOffset=ITG` gets a group offset of −0.009 s that is added to the song offset (`SyncOffset=NULL` gets 0).

The sync bias is applied at load time; it is never baked into charts, and it isn't part of the [chart identity](#chart-identity).

## `song.snt.yaml`

```yaml
version: 1
title: "Example Song"
subtitle: "(Extended Mix)"
artist: "Example Artist"
transliteration:
  title: "Example Song"
  artist: "Example Artist"
genre: "Trance"
credit: "Simfile author"
assets:
  music: "music.ogg"
  banner: "banner.png"
  background: "bg.png"
preview:
  start: "45.120"
timing:
  offset: "-0.009"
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
fingerprint:
  durationSeconds: "123.456"
charts:
  - stepsType: "dance-single"
    difficulty: "challenge"
    meter: 12
    credit: "Chart author"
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
  - stepsType: "dance-single"
    difficulty: "easy"
    meter: 4
    credit: "Another chart author"
    notes: |
      1000
      0000
      0001
      0000
  - stepsType: "dance-single"
    difficulty: "custom"
    id: "marathon-mix"
    meter: 14
    description: "Marathon Mix"
    credit: "Guest chart author"
    notes: |
      1001
      0110
      1001
      0110
```

The top-level keys describe the song and are shared by every chart. The top-level `credit` is the simfile's author; each chart has its own `credit`.

| Field | Type | Required | Default |
|---|---|---|---|
| `version` | integer | yes | |
| `title` | string | no | the song directory name |
| `subtitle`, `artist`, `genre`, `credit` | string | no | `""` |
| `transliteration` | map | no | no transliterations |
| `transliteration.title`, `.subtitle`, `.artist` | string | no | `""`: not transliterated, so the original is shown |
| `assets` | map | yes | |
| `assets.music` | Path | yes | |
| `assets.banner`, `.background`, `.jacket` | Path | no | none: the song has no such file |
| `preview` | map | no | the game picks the preview |
| `preview.start` | Decimal (seconds) | yes | |
| `preview.length` | Decimal (seconds) | no | `"12"` |
| `timing` | [timing map](#timing-segments) | yes | |
| `backgroundChanges` | list | no | none |
| `backgroundChanges[].beat` | Beat | yes | |
| `backgroundChanges[].file` | Path | yes | |
| `backgroundChanges[].rate` | Decimal | no | `"1"` |
| `backgroundChanges[].transition`, `.effect` | string | no | `""` |
| `fingerprint` | map | no | not computed |
| `fingerprint.chromaprint` | string | no | not computed |
| `fingerprint.durationSeconds` | Decimal | no | unknown |
| `charts` | list of [charts](#charts) | no | none |

The `title` default matches StepMania, which shows the folder name for a song without a `#TITLE`. The `preview.length` default matches StepMania's default sample length.

### Timing segments

A **timing map** is the value of the song's `timing` and of every chart `timing` override. It has the same shape in both places: a required `offset` plus the segment lists below, each optional.

- `offset` (Decimal, required): the song's offset, with StepMania's `#OFFSET` sign. Beat 0 is at **−offset** seconds from the start of the audio, so `"-0.009"` puts beat 0 at 0.009 s into the audio, and `"0.100"` puts it 0.1 s *before* the audio starts.

Empty segment lists are omitted (an absent key means "no segments"), which keeps flow-style `[]` out of the format. A song with no segments still has a `timing` map holding its `offset`. Segments within a list are sorted by beat. Every field of a segment is required.

Every segment type is classified as in or out of the [chart identity](#chart-identity). A new segment type must be given a value in the *In `chartId`* column when it is added.

| Key | Fields | Meaning | In `chartId` |
|---|---|---|---|
| `bpms` | `beat`, `bpm` | Tempo from `beat` | yes |
| `stops` | `beat`, `seconds` | Pause *after* the note at `beat` | yes |
| `delays` | `beat`, `seconds` | Pause *before* the note at `beat` | yes |
| `warps` | `beat`, `length` (Beat) | Skip `length` beats instantly | yes |
| `timeSignatures` | `beat`, `numerator`, `denominator` | Display/measure grouping | no |
| `tickcounts` | `beat`, `ticks` | Hold combo ticks per beat | yes |
| `combos` | `beat`, `hit`, `miss` | Combo multipliers | yes |
| `speeds` | `beat`, `ratio`, `duration`, `unit` (`beats`/`seconds`) | Scroll-speed ramp | yes |
| `scrolls` | `beat`, `ratio` | Scroll-rate change | yes |
| `fakes` | `beat`, `length` | Region where notes are unjudged | yes |
| `labels` | `beat`, `text` | Editor/section labels | no |

Semantics follow ITGmania's `TimingData` exactly; the oracle tests ([ADR-0007](/adr/0007-itgmania-reference-and-lua-oracle)) enforce this.

### Charts

`charts` is a list with one entry per chart. Like segment lists, an empty list is omitted.

- `stepsType`: `dance-single` (4 columns) or `dance-double` (8 columns) in v1.
- `difficulty`: `beginner`, `easy`, `medium`, `hard`, `challenge` or `custom`.
- `id`: required when `difficulty` is `custom`, and not allowed otherwise. A slug of lowercase ASCII letters and digits in hyphen-separated groups, at most 64 characters: `^[a-z0-9]+(-[a-z0-9]+)*$`. It is set when the chart is created or imported and is never re-derived, so changing the `description` doesn't change it.
- `meter`: the chart author's numeric rating.
- `description` and `credit`: free text; `credit` is this chart's author.
- `timing`: a [timing map](#timing-segments) that overrides the song's timing, matching SSC split timing. Leave it out to use the song's timing. An override is complete, including its own `offset`: nothing is inherited from the song's `timing`.
- `notes`: the [note block](#note-block).

| Field | Type | Required | Default |
|---|---|---|---|
| `stepsType` | `dance-single` &#124; `dance-double` | yes | |
| `difficulty` | see above | yes | |
| `id` | slug | when `difficulty` is `custom`; not allowed otherwise | |
| `meter` | integer | yes | |
| `description`, `credit` | string | no | `""` |
| `timing` | timing map | no | the song's `timing` |
| `notes` | note block | yes | |

Within a song, a chart is keyed by `stepsType` + `difficulty`, plus `id` for `custom` charts, and the key must be unique. So a song has at most one `dance-single` `hard` chart, but any number of `dance-single` `custom` charts with different ids. The canonical writer sorts charts by steps type (in the order listed above), then by difficulty (in the order listed), then custom charts by `id` (ASCII order).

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
- the effective timing: the chart's `timing` override, or the song's `timing` when the chart has none. Of that timing map, `chartId` includes the `offset` and every segment list marked *in `chartId`* in [Timing segments](#timing-segments); `timeSignatures` and `labels` are excluded.

Anything that changes when notes are judged, how they scroll, or how combo and fakes behave changes `chartId`. Editing a section label or a time signature doesn't, so it doesn't fork the leaderboards of the charts that use that timing.

Each chart in a song has its own `chartId`. Display metadata (titles, credit, meter, description), the chart key (difficulty and custom `id`) and the song's other charts are excluded, so cosmetic edits, and edits to a different chart, don't change a chart's identity. `chartId` keys leaderboards.

The pack `syncBias` is **excluded**: the same notes and timing make the same chart and share one leaderboard, whichever pack they came from.

The registry versions and shares **whole song files** ([ADR-0015](/adr/0015-one-file-per-song)). How a song file is identified across versions in the registry is not yet specified.

GrooveStats chart hashes are never stored. We compute them only inside the oracle test suite ([ADR-0007](/adr/0007-itgmania-reference-and-lua-oracle)).

## Versioning

- Every file carries an integer `version`. JSON Schemas (draft 2020-12) live at `schemas/v{N}/`. Version 1 has [`pack.schema.json`](https://github.com/kthompson/stepntime/blob/main/schemas/v1/pack.schema.json) and [`song.schema.json`](https://github.com/kthompson/stepntime/blob/main/schemas/v1/song.schema.json). They run after the [YAML subset](#yaml-subset) lint and check structure and value forms; checks they can't express (reduced fractions, sorted segments, unique chart keys, note-block rows and columns) stay in the linter.
- Readers accept every version ≤ current and migrate it forward in memory. Writers always emit the current version.
- Keys prefixed with `x-` are extensions: preserved on round-trip, ignored by the game. Any other unknown key is a validation error.

## Conversion

- **Import** from `.sm` / `.ssc`: each simfile becomes one `song.snt.yaml`. Song-level tags and global timing become the top-level keys and `timing`, and the song's `#OFFSET` becomes `timing.offset` unchanged (same sign); each `#NOTES` / `#NOTEDATA` section becomes one entry in `charts`, and `.ssc` per-chart timing becomes that chart's `timing` override, with the chart's `#OFFSET` as its `offset`. A split-timing chart without its own `#OFFSET` gets the song's `#OFFSET` written into its override, as ITGmania does when it loads the chart, so the override stays complete. Encodings are detected (UTF-8 → Shift-JIS → Latin-1) and every quirk handled is recorded as an import diagnostic.
- **Difficulties on import:** `Beginner` … `Challenge` map to the matching native slot. Each `Edit` chart becomes a `custom` chart, keeps its description as `description`, and gets an `id` derived from that description:
  1. Normalise to NFKD, drop combining marks, and lowercase.
  2. Replace every run of characters other than `a`–`z` and `0`–`9` with one `-`, and trim `-` from both ends.
  3. Cut to 64 characters, then trim any trailing `-`. If nothing is left, use `edit`.
  4. If the id is already taken by an earlier custom chart of the same steps type in the file, append `-2`, `-3`, … (the first free number), and record a diagnostic.

  For example, `Marathon Mix`, `Marathon Mix!` and an empty description become `marathon-mix`, `marathon-mix-2` and `edit`. A chart in a non-`Edit` slot that duplicates an earlier chart's steps type and difficulty is also imported as `custom` (its id derived the same way) with a diagnostic, so no chart is dropped.
- **Export** to `.ssc`: each song file becomes one `.ssc` file. Positions snap to 48 ticks per beat; each inexact note produces a warning. Each `custom` chart is written as an `Edit` chart with its `description`. StepMania tells edits apart by description, so if a custom chart's description is empty or repeats another custom chart's of the same steps type, its `id` is written as the description instead, with a warning.
- **Cache:** a binary cache keyed by file hash + format version stores parsed songs for fast library scans.
