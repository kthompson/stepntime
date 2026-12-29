# Glossary

Terms used across these docs and the [ADRs](/adr/). Most come from StepMania and the ITG community; where Step n Time uses a term in its own way, the entry says so. For how the chart terms fit together, start with [Concepts](/design/chart-format#concepts).

## Content

### Pack {#pack}

A folder of songs released together, usually by one group of authors, and the unit players download and install. StepMania calls it a song *group*. In the native format it is a folder with a `pack.snt.yaml` file ([Native chart format](/design/chart-format#pack-snt-yaml)).

### Song {#song}

One piece of music, stored as one native file, `song.snt.yaml`, next to its audio and art. The file holds the song's metadata, asset paths, [timing data](#timing-data), fingerprint and every [chart](#chart), and plays the role of a StepMania `.ssc` file ([ADR-0015](/adr/0015-one-file-per-song)).

### Chart {#chart}

One playable sequence of steps for a [song](#song), for one [steps type](#steps-type) at one [difficulty](#difficulty). StepMania's name for it is `Steps`; players also say *stepchart* or *difficulty*. A song usually has several charts, each keyed by steps type and difficulty, plus an `id` for `custom` charts. Stored as one entry in the song file's `charts` list.

### Simfile {#simfile}

A StepMania song file: one `.sm` or `.ssc` text file per song directory, holding the song's metadata, timing and all of its charts. Also used loosely for the whole song directory.

### `.sm` and `.ssc` {#sm-ssc}

StepMania's text chart formats. `.sm` is the older one and has only song-wide timing. `.ssc` (StepMania 5) adds per-chart timing ([split timing](#split-timing)) and more segment types. Step n Time imports both and exports `.ssc` ([ADR-0002](/adr/0002-import-stepmania-content-own-ui)).

### Steps type {#steps-type}

The game and pad layout a chart is for, which fixes its number of [columns](#column). v1 supports `dance-single` (4 columns, one pad) and `dance-double` (8 columns, both pads, one player).

### Column {#column}

One lane of notes, matching one arrow or panel on the pad. In `dance-single` the columns are left, down, up and right.

### Difficulty {#difficulty}

A chart's named slot: `beginner`, `easy`, `medium`, `hard`, `challenge` or `custom`. A song has at most one chart per steps type and difficulty, except `custom`, which holds extra charts; each custom chart has a unique slug `id` (such as `marathon-mix`). `custom` is the native name for StepMania's `Edit` slot. ITG-style themes may show different labels for the same slots (such as *Novice* and *Expert*). Not the same as [meter](#meter).

### Meter {#meter}

The chart author's numeric rating of how hard a chart is (for example 1–20 in ITG-style content). Two charts in different [difficulty](#difficulty) slots can share a meter.

### Chart ID {#chartid}

`chartId`: Step n Time's identity for a chart, a SHA-256 hash of its gameplay content (steps type, notes and effective timing, except labels and time signatures). Display metadata, the song's other charts and the pack [sync bias](#sync-bias) are excluded, so cosmetic edits keep the same ID. It keys leaderboards; the registry versions whole song files ([Chart identity](/design/chart-format#chart-identity)).

### Background change {#bg-change}

An image or video background switched in at a given beat. Imported from simfiles; stored in `song.snt.yaml` as `backgroundChanges`.

### Modfile and BGAnimations {#modfile}

Song-level Lua scripts that animate the background or the playfield (*FGChanges*, *modfiles*). Step n Time does not run them; such songs fall back to their image or video backgrounds ([ADR-0002](/adr/0002-import-stepmania-content-own-ui)).

### Fingerprint {#fingerprint}

An acoustic fingerprint of the audio (Chromaprint/AcoustID) plus its duration, stored in the song file. It is planned for matching a registry chart to audio the player already owns.

## Beats and timing

### Beat {#beat}

The unit of musical time that notes and timing segments are placed on. The song's [timing data](#timing-data) converts beats to seconds.

### Measure {#measure}

Four beats. In a note block, measures are separated by `,` lines, and each measure is split into rows.

### Row, snap and quantization {#snap}

A measure is divided into evenly spaced rows; the number of rows sets which rhythms it can hold (4 rows for quarter notes, 16 for 16th notes, 12 for 12th-note triplets). A note's *snap* or *quantization* is the finest such grid it sits on. Noteskins often colour notes by quantization.

### Rational beat {#rational-beat}

Step n Time stores every beat position as an exact reduced fraction, written as a quoted string such as `"12+3/4"`. StepMania uses 48 positions per beat and floating-point beats, which can't represent every snap exactly ([ADR-0006](/adr/0006-rational-beat-positions)).

### Timing data {#timing-data}

The [offset](#offset) and the lists of timing segments ([BPMs](#bpm), [stops](#stop), [delays](#delay), [warps](#warp) and others) that map beats to seconds and control scrolling. Semantics follow ITGmania's `TimingData` ([Timing segments](/design/chart-format#timing-segments)).

### Offset {#offset}

Where beat 0 falls in the audio file, stored as `timing.offset` with the same sign as StepMania's `#OFFSET`: beat 0 is at **−offset** seconds from the start of the audio. For example, an offset of `-0.250` puts beat 0 at 0.25 s into the audio. Not the same as the player's [global offset](#global-offset) or a pack's [sync bias](#sync-bias).

### BPM {#bpm}

Beats per minute: the tempo from a given beat onward. A song can change BPM many times.

### Stop {#stop}

A pause in scrolling, in seconds, that happens *after* the note at its beat.

### Delay {#delay}

A pause in scrolling, in seconds, that happens *before* the note at its beat.

### Warp {#warp}

A range of beats that is skipped instantly.

### Other segments {#other-segments}

- **Time signature:** groups beats into measures for display.
- **Tickcount:** hold combo ticks per beat.
- **Combo:** combo multipliers for hits and misses.
- **Speed** and **scroll:** changes to the scroll rate (a speed ramps over a duration; a scroll changes it at a beat).
- **Fake region:** a range where notes are not judged.
- **Label:** a named marker for editors.

### Split timing {#split-timing}

A chart that has its own timing data instead of the song's. Supported by `.ssc`; in the native format it is the chart's `timing` override.

### Sync bias {#sync-bias}

A pack-level timing correction applied at load time. Much ITG content follows a historical convention of being synced 9 ms off, so a pack declares which convention it uses. `"itg"`: the pack follows the ITG convention, and at load −0.009 s is added to every chart's effective [offset](#offset), so notes are judged 9 ms later; this matches ITGmania's `Pack.ini` `SyncOffset=ITG`. `"none"`: nothing is added. It is never baked into charts and doesn't affect the [chart ID](#chartid) ([`pack.snt.yaml`](/design/chart-format#pack-snt-yaml)). On import it comes from `snt import --sync-bias`, else the pack's `Pack.ini` `SyncOffset`, else a user import default of `"itg"` ([Conversion](/design/chart-format#conversion)).

### Global offset {#global-offset}

A player or machine setting that shifts audio timing to compensate for the audio output's latency.

### Visual delay {#visual-delay}

A per-player setting that shifts when notes are drawn, to compensate for display latency, without changing judgment timing.

## Notes and play

### Tap {#tap}

A note to step on at the right time. `1` in the note block.

### Hold {#hold}

A note to step on and keep held until its tail. `2` (head) … `3` (tail) in the note block.

### Roll {#roll}

Like a hold, but the panel must be tapped repeatedly until the tail. `4` (head) … `3` (tail).

### Mine {#mine}

A note to avoid: stepping on, or holding, the panel as it passes costs points. `M`.

### Lift {#lift}

A note to release the panel on at the right time. `L`.

### Fake {#fake}

A note that is drawn but never judged. `F`. A *fake region* (a timing segment) makes every note in a range unjudged.

### Judgment {#judgment}

The rating a step gets from how far it was from the note's exact time: *Fantastic*, *Excellent*, *Great*, *Decent*, *Way Off* or *Miss* in ITG.

### Judgment windows {#judgment-windows}

The ± millisecond ranges for each judgment, named W0 (FA+ only) and W1 to W5 from tightest to loosest. Holds, rolls and mines have their own windows ([Scoring](/design/scoring#timing-windows)).

### Held miss {#held-miss}

A note missed while its panel was already held, recorded to help diagnose a worn or sticky pad.

### Mods {#mods}

Player options that change how notes are displayed. *X* speed multiplies the chart's BPM, *C* sets a constant scroll speed, and *M* scales to the chart's maximum BPM. *Rate* (music rate) speeds up or slows down the whole song.

### NPS {#nps}

Notes per second; used for density graphs and a chart's peak intensity.

### Radar values {#radar-values}

StepMania's per-chart statistics, such as counts of taps, holds, mines and jumps. The oracle may use them to narrow down note mismatches.

## Scoring

### ITG scoring and dance points {#itg}

*ITG* (In The Groove) is the arcade series whose timing and scoring the community still plays. ITG score is a percentage of *dance points* (DP%): each judgment earns or loses points, divided by the maximum possible ([Scoring](/design/scoring#itg-dance-points-dp)).

### FA+ {#fa-plus}

A 15 ms *W0* window inside the Fantastic window, shown as a white or blue Fantastic, for telling apart very precise play. Step n Time offers it as an overlay on ITG mode, as Simply Love does today ([ADR-0008](/adr/0008-scoring-systems)).

### EX score {#ex-score}

An alternative percentage score that weights W0 hits above other Fantastics and penalises lower judgments more strictly than DP% ([Scoring](/design/scoring#ex-score)).

### Casual mode {#casual}

A simplified mode with looser windows and weights, planned for M4.

## Presentation

### Noteskin {#noteskin}

The set of graphics used to draw notes, receptors (the targets at the top of the playfield), holds and explosions. Step n Time has its own noteskin format and converts StepMania noteskins to it ([ADR-0013](/adr/0013-noteskin-converter)).

### Theme {#theme}

In StepMania, the Lua-scripted UI around gameplay (menus, song wheel, evaluation). Step n Time does not run themes; it builds its own UI ([ADR-0002](/adr/0002-import-stepmania-content-own-ui)).

## Software, services and events

### StepMania {#stepmania}

The open-source dance game whose content formats we import. StepMania 5 is a secondary reference.

### ITGmania {#itgmania}

A StepMania 5.1 fork focused on ITG-style play, and Step n Time's reference implementation for parsing and timing ([ADR-0007](/adr/0007-itgmania-reference-and-lua-oracle)).

### Simply Love {#simply-love}

The most popular ITGmania theme. Its scoring, options and stats set what ITG players expect ([Simply Love expectations](/research/simply-love)).

### Oracle theme {#oracle-theme}

A small pure-Lua ITGmania theme we build for tests. On startup it dumps the data ITGmania parsed for every song and chart to JSON, so our importer can be checked against the reference ([ADR-0007](/adr/0007-itgmania-reference-and-lua-oracle)).

### GrooveStats {#groovestats}

The community online service for ITGmania and Simply Love scores, leaderboards and rivals. Step n Time builds its own service instead ([ADR-0009](/adr/0009-own-online-service)).

### GrooveStats hash {#groovestats-hash}

GrooveStats' chart identifier (version 3): the first 16 hex characters of a SHA-1 over the chart's minimised note data and BPM list. We compute it only inside the oracle tests, to prove our notes and BPMs match ITGmania's; it is never stored ([ITGmania Lua oracle](/research/itgmania-oracle#note-verification-without-per-note-data)).

### ITL and Stamina RPG {#events}

Community online events played through Simply Love: ITL awards points for passing and scoring on event charts; Stamina RPG tracks progress, quests and song unlocks. Listed as features to design equivalents for later ([Simply Love expectations](/research/simply-love#online-and-events-functional-equivalents-to-design-for)).

### Registry {#registry}

Step n Time's planned online store for step files, with versions, validation, ratings and comments. It never stores audio ([ADR-0009](/adr/0009-own-online-service)).

### Ranked and unranked {#ranked}

Any chart can record scores (*unranked*); charts in curated packs are *ranked* on leaderboards.

### Replay {#replay}

A log of a player's input events during a play, re-simulated by the server to verify the score.

## Format internals

### Canonical writer {#canonical-writer}

Step n Time's own YAML emitter. It always produces the same bytes for the same data (stable key order, quoting, minimal rows per measure), so files diff cleanly and hash stably.

### Subset linter {#subset-linter}

A check that rejects YAML outside the allowed subset (flow style, anchors, unquoted strings and so on) before schema validation ([YAML subset](/design/chart-format#yaml-subset)).
