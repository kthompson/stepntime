# ITGmania Lua oracle

**Question:** can a pure-Lua script running inside ITGmania dump enough data to act as a reference oracle for our importer? → **Yes, with gaps.** Used by [ADR-0007](/adr/0007-itgmania-reference-and-lua-oracle).

Source: ITGmania `release` branch, commit `8a3bf88`.

## Reachable from Lua

| Data | Binding (ITGmania `src/`) |
|---|---|
| Titles, subtitles, artists (+ transliterations) | `Song:GetDisplayMainTitle`, `GetMainTitle`, `GetTranslitMainTitle`, … (`Song.cpp` ~2378) |
| Music, preview, assets | `GetMusicPath`, `GetSampleStart`, `GetSampleLength`, `GetBannerPath`, `GetBackgroundPath` |
| BG changes | `Song:GetBGChanges()` → `{start_beat, rate, transition, effect, file1, file2, color1, color2}` |
| Charts | `Song:GetAllSteps()`; `Song:IsStepsUsingDifferentTiming(steps)` |
| Chart metadata | `Steps:GetStepsType`, `GetDifficulty`, `GetMeter`, `GetDescription`, `GetAuthorCredit` |
| Timing segments | `TimingData:GetBPMsAndTimes`, `GetStops`, `GetDelays`, `GetWarps`, `GetFakes`, `GetTimeSignatures`, `GetTickcounts`, `GetCombos`, `GetSpeeds`, `GetScrolls`, `GetLabels`. Pass `true` for structured arrays (`TimingData.cpp` ~1174–1400) |
| Beat ↔ time | `GetElapsedTimeFromBeat`, `GetBeatFromElapsedTime` |
| Chart hash | `Steps:GetGrooveStatsHash()`, `GetGrooveStatsHashVersion()` |
| File output | `RageFileUtil.CreateRageFile()` → `Open`, `Write`/`PutLine`, `Flush`, `Close` (`RageFile.cpp`) |

## Gaps

- **No Lua `NoteData` binding.** `Steps::GetNoteData()` is C++-only, and `GetSMNoteData` is commented out. Individual notes can't be enumerated from Lua.
- **No `Song:GetOffset`.** Derive it from `GetElapsedTimeFromBeat(0)` (verify with segments at beat 0). The derived offset **includes the pack's sync offset**: ITGmania adds the group offset (−0.009 s for `Pack.ini` `SyncOffset=ITG`, 0 for `SyncOffset=NULL`, the `DefaultSyncOffset` preference when there is no `Pack.ini`) to the song offset (`src/TimingData.cpp`, `src/Group.cpp`). The oracle must record each pack's sync setting and compare against our offset plus the [`syncBias`](/design/chart-format#pack-snt-yaml) adjustment.
- **Edit charts.** `GetDifficulty` returns `Difficulty_Edit`; our importer maps these to `custom` charts with an `id` derived from `GetDescription` ([Conversion](/design/chart-format#conversion)).
- **No headless script runner.** `CommandLineActions.cpp` handles only `--ExportLuaInformation` and `--version`. Run the dump from a minimal theme on startup; it runs without a display under `xvfb-run` ([Experiment 0001](/experiments/0001-oracle-theme#running)).
- **Text isn't transcoded.** Non-UTF-8 tags (Shift-JIS, Latin-1) come back from Lua as raw bytes ([Experiment 0001](/experiments/0001-oracle-theme#engine-behavior-the-dumps-record)).

## Note verification without per-note data

The GrooveStats hash (version 3, `Steps::CalculateGrooveStatsHash`) is:

```
SHA1( minimized SM note string            // each measure reduced to its minimal row count, no comments
    + join(",", "beat=bpm" for each BPM segment, NormalizeDecimal) )
→ hex → first 16 characters
```

Reproducing this exactly lets an equal hash prove identical notes and BPMs. To narrow down mismatches:

- per-type counts via `Steps:GetRadarValues` (bound; [Experiment 0001](/experiments/0001-oracle-theme#open-question-1-is-steps-getradarvalues-bound));
- diffs of our `.ssc` re-export;
- per-row beats via `Steps:GetNoteAnnotations` (bound, not yet in the [format](/design/oracle-output)).

ITGmania's song cache files don't help: they hold derived stats and the hash, but no notes ([Experiment 0001](/experiments/0001-oracle-theme#open-question-2-does-the-song-cache-hold-parsed-note-data)).

## Running

1. Initialise ITGmania's submodules and build it once (test-only; [ADR-0003](/adr/0003-no-cpp)).
2. Run `tools/oracle-theme/run.sh <itgmania checkout> <output dir> <pack dir>...`. It installs the theme in a scratch user folder and links the packs into it.
3. The theme dumps JSON per song to the output folder ([format](/design/oracle-output)) and exits. See the [theme README](https://github.com/kthompson/stepntime/tree/main/tools/oracle-theme) for build and run details.
