# Experiment 0001: Oracle theme

- **Status:** Done
- **Date:** 2026-12-27
- **Informs:** [ADR-0007](../adr/0007-itgmania-reference-and-lua-oracle)

## Brief

- **Question:** can a pure-Lua ITGmania theme dump the [oracle output format](/design/oracle-output) for every song and chart, with no C++ changes ([ADR-0003](../adr/0003-no-cpp))? It also answers the two open questions in the [research](/research/itgmania-oracle): is `Steps:GetRadarValues` bound, and does ITGmania's song cache hold parsed note data?
- **Scope:** build the theme in `tools/oracle-theme/`. Build ITGmania `release` once, outside the repo, and document the steps. Run the theme against the self-authored fixture pack (`tests/fixtures/stepmania/SntFixtures`) and commit the dumps under `tests/fixtures/oracle/`. Out of scope: corpus tests that consume the dumps, real packs, and any change to ITGmania. Unlike most experiments, the theme isn't throwaway: it is the oracle-theme primitive.
- **Measurements:** whether every format field can be filled from a binding; whether the run works without a display; run time; whether two runs give byte-identical output; whether derived values (such as `offset`) match the simfiles.
- **Exit criteria:** *supports ADR-0007* if all 11 fixtures dump to valid format-v1 JSON headlessly with no C++ changes. *Rejects it* if a required field can only be reached from C++, or if the theme can't run unattended.
- **Time box:** one working session.

## Environment

- Pop!_OS 24.04 LTS (Ubuntu 24.04 base), kernel 7.1.5. Intel Core i7-14700K, 46 GB RAM. No GPU was used.
- ITGmania `release` at `8a3bf8884acdcb69363f7f0ea592138e398c71e4`, which reports `ProductVersion()` = `1.3.0-BETA-git-8a3bf8884a`. Submodules were checked out at the commits recorded in that tree (`--depth 1`).
- GCC 13.3.0, CMake 3.28.3, Ninja 1.11.1, NASM 2.16.01.
- Xvfb 21.1.12 (`xvfb-run`), with Mesa 26.1.6 llvmpipe (OpenGL 4.6 compatibility profile) providing software rendering.
- Python 3.12.3, used only for the runner's status check.

## Results

### Build

The [README](https://github.com/kthompson/stepntime/tree/main/tools/oracle-theme#build-itgmania) lists the exact commands. The build was done in a scratch clone, configured with `cmake -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DWITH_PULSEAUDIO=OFF` and built with `cmake --build build`. A fresh build is 1294 Ninja steps and took under ten minutes with `-j 24`.

The machine was missing four packages: PulseAudio headers, NASM, GLU and the libudev headers. PulseAudio was turned off, since ALSA is enough and the oracle uses the Null sound driver. The other three were unpacked without root using `apt-get download` + `dpkg-deb -x` into a scratch prefix. One snag: the bundled hidapi target ignores the udev include directory CMake finds, so the prefix also has to go in `CFLAGS`/`CXXFLAGS`. Without root, the binary needs `LD_LIBRARY_PATH` set to that prefix so `libGLU.so.1` is found.

### Running

- **Headless:** `xvfb-run -a` worked first time. ITGmania picked the OpenGL renderer on Mesa llvmpipe, and `SoundDrivers=Null` avoids audio devices. No null or offscreen renderer preference was needed.
- **Startup and exit:** the theme's `metrics.ini` sets `[Common] InitialScreen` to `ScreenOracle`. Its overlay runs the dump in an `OnCommand` (songs are already loaded by then) and then calls `SCREENMAN:SetNewScreen("ScreenExit")`, which quits the game. No command-line dump action is needed.
- **Isolation:** `run.sh` sets `HOME` to a temporary folder, because ITGmania mounts its user data from `$HOME/.itgmania`. It then links the theme and packs into that folder. ITGmania still loads the songs bundled in its own install folder (`Songs/StepMania 5`, three songs), so the runner copies out only the requested packs.
- **Commit SHA:** Lua can't see the SHA. The runner writes it to `/Save/OracleCommit.txt` and the theme reads it back with `RageFile`.
- **Run time:** about 1.0 s wall clock for the whole run (start, load 14 songs, dump, exit). The song cache is empty at the start of every run, because the user folder is new.
- **Determinism:** two runs produced byte-identical output (`diff -r` on the output folders).

### Coverage of the format

Every field in [oracle output v1](/design/oracle-output) came from the binding the format names. No field needed a fallback. All 11 fixtures were dumped with no per-song errors, and all 25 charts appear in `Song:GetAllSteps()` order. The derived `offset` matched `#OFFSET + pack.syncOffset` for every song and every split-timing chart. For example, `04-ssc-split-timing` gives `-0.129` and `0.066` for its `#OFFSET:-0.120` and `#OFFSET:0.075` charts, with `syncOffset` −0.009 (`SyncOffset_ITG`, no `Pack.ini`).

### Open question 1: is `Steps:GetRadarValues` bound?

**Yes.** `Steps:GetRadarValues(pn)` (`Steps.cpp`) returns a `RadarValues` object. Its only method, `GetValue(category)` (`RadarValues.cpp`), takes a `RadarCategory` enum string such as `"RadarCategory_TapsAndHolds"`. All 14 categories are populated: the five 0–1 ratings plus the counts of notes, taps-and-holds, jumps, holds, mines, hands, rolls, lifts and fakes. For `01-sm-basic` Hard, for example, the counts are `Notes` 22, `Jumps` 7, `Holds` 1, `Rolls` 1, `Mines` 2, `Lifts` 4 and `Fakes` 4. The P1 and P2 values were equal for every fixture chart, which is expected because none is a routine chart.

`Steps:GetNotesPerMeasure(pn)` is also bound and populated.

### Open question 2: does the song cache hold parsed note data?

**No.** The cache file (`Cache/Songs/Songs_<group>_<song>`) is an SSC file written by `NotesWriterSSC::Write(…, bSavingCache = true)`. Each chart gets an empty `#NOTEDATA:;` block of derived data and no `#NOTES`:

- `#RADARVALUES`, `#TECHCOUNTS`, `#NPSPERMEASURE`, `#NOTESPERMEASURE`, `#PEAKNPS`;
- `#NOTEANNOTATIONS`, base64-compressed per-row annotations;
- `#GROOVESTATSHASH` and `#GROOVESTATSHASHVERSION`;
- `#STEPFILENAME`, which points back at the original simfile.

ITGmania re-reads notes from `#STEPFILENAME` when it needs them (`Steps::Decompress` → `LoadNoteDataFromSimfile`). The cache can't localise a GrooveStats hash mismatch any better than the Lua bindings already do.

A related find: **`Steps:GetNoteAnnotations()` is bound** (`Steps.cpp`). Each `NoteAnnotation` holds a `beat`, the foot placement (`whereTheFeetAre`) and tech categories (`NoteAnnotation.h`). It is the closest Lua gets to per-note data: a beat for every row that has notes, though not the note types or columns. Format v1 doesn't include it.

### Engine behavior the dumps record

These show why the oracle is worth having. Each is a place our importer has to match ITGmania.

- **Non-UTF-8 text is kept as raw bytes.** The Shift-JIS (`07`) and Latin-1 (`08`) titles come back from `GetDisplayMainTitle` as the file's bytes, not transcoded. Writing them verbatim made invalid JSON, so the theme writes such strings as `{ "bytes": "<hex>" }`. [#45](https://github.com/kthompson/stepntime/issues/45) made that the [format rule](/design/oracle-output#strings).
- **A negative `.sm` stop becomes a warp.** In `02-sm-gimmicks`, the negative stop shows up in `warps` (beat 20, length 0.375) and not in `stops`.
- **Duplicate tags: the last one wins.** `10-malformed-tags` has two `#TITLE`s, and the title is the second (`10 Malformed Tags`).
- **Legacy and bad values.** In `11-malformed-values`, `Trick` maps to `Difficulty_Medium` and `Heavy` to `Difficulty_Hard`. The non-numeric meter `abc` becomes 1. The junk `#BPMS`/`#STOPS` entries are dropped, leaving two BPMs and one stop.
- **Unterminated tags still load.** `09-malformed-missing-semicolon` loads both charts, with each tag ended at the next `#` line.

ITGmania's log (`Logs/log.txt`) also warns about the malformed inputs, for example `Unmatched 3 in "0300"`, `unmatched 2 at beat 12` and `unknown #SELECTABLE value`. The dumps don't capture these warnings.

## Conclusion and recommendation

**ADR-0007 holds.** A pure-Lua theme dumps everything format v1 asks for, headlessly, in about a second, deterministically, with no C++ changes. `GetRadarValues` is bound, so per-type counts are available to narrow down hash mismatches as the ADR planned. The song cache doesn't hold notes, so drop it as a localisation option. `Steps:GetNoteAnnotations()` is a better candidate, because it gives per-row beats. Consider adding it in a future format version if hash mismatches turn out to be hard to localise.

## Surprises and open questions

- **How to encode non-UTF-8 strings was a format decision:** [#45](https://github.com/kthompson/stepntime/issues/45) chose the hex-bytes object.
- ITGmania's bundled songs are always loaded alongside ours. That's harmless because the runner filters them, but the oracle still writes their dumps inside its scratch folder.
- Outside `run.sh`, radar values, note counts and the hash come from the song cache when it is warm. `run.sh` always starts with an empty cache, so its dumps are computed from the simfiles.

## Prototype code

None kept outside the tree. The theme is the deliverable, in [`tools/oracle-theme/`](https://github.com/kthompson/stepntime/tree/main/tools/oracle-theme).
