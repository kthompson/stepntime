# Oracle output format

The JSON contract between the ITGmania oracle theme (`tools/oracle-theme`) and the corpus tests that compare our importer against it. Decision: [ADR-0007](/adr/0007-itgmania-reference-and-lua-oracle). Research and gaps: [ITGmania Lua oracle](/research/itgmania-oracle).

Every field below comes from a Lua binding that exists in ITGmania `release` at commit `8a3bf88`. The binding is named in each table; source files are in ITGmania's `src/`.

## Files

- One UTF-8 JSON file per song, at `<group>/<song folder>.json` under the oracle's output folder. `<group>` is `Song:GetGroupName()`; `<song folder>` is the last component of `Song:GetSongDir()`.
- Written with `RageFileUtil.CreateRageFile()` → `Open`, `Write`, `Close` (`RageFile.cpp`).
- Object keys are camelCase. A key is never omitted: a value the binding can't supply is `null`, and an empty list is `[]`.

### Numbers

ITGmania stores timing as C++ `float`, and `lua_pushnumber` widens it to a double exactly. The theme writes every number with `string.format("%.17g", x)`, so parsing the JSON gives back the same double and so the same float. Comparisons must allow for float rounding; the tolerance belongs to the corpus tests, not to this format. Non-finite values are written as the strings `"inf"`, `"-inf"` and `"nan"`.

### Strings

ITGmania keeps simfile tag text as the raw bytes it read: it doesn't transcode Shift-JIS or Latin-1 tags ([Experiment 0001](/experiments/0001-oracle-theme#results)). A string value that isn't valid UTF-8 is written as an object holding its bytes in lowercase hex, so it round-trips exactly:

```json
"title": { "bytes": "303820436166e9204661e7616465" }
```

That is `08 Café Façade` in Latin-1. Any field typed `string` below may take this form. Valid UTF-8 strings are written as ordinary JSON strings. Decided in [#45](https://github.com/kthompson/stepntime/issues/45).

### Enums

Enum values are written exactly as Lua returns them, for example `"StepsType_Dance_Single"`, `"Difficulty_Edit"`, `"PlayerNumber_P1"`.

## Versioning

`version` is an integer, starting at `1`. Adding a field bumps it; so does any change to a field's meaning or shape. The corpus tests reject a version they don't know.

## Top level

| Field | Type | Meaning | Binding |
|---|---|---|---|
| `version` | integer | Format version, `1`. | — (constant in the theme) |
| `itgmania.version` | string | Build version string, e.g. `"1.3.0-BETA-git-8a3bf8884a"`. | `ProductVersion()` (`LuaManager.cpp`) |
| `itgmania.commit` | string | Full commit SHA of the ITGmania build. Not exposed to Lua: the oracle runner passes it to the theme from the checkout it built. Must match the short hash inside `itgmania.version` when that contains one. | — (runner input) |
| `environment` | object | Settings that change what the bindings return. See [Environment](#environment). | |
| `pack` | object | The song's group. See [Pack](#pack). | |
| `song` | object | See [Song](#song). | |
| `charts` | array | One entry per chart, in `Song:GetAllSteps()` order. See [Charts](#charts). | `Song:GetAllSteps()` |

### Environment

| Field | Type | Meaning | Binding |
|---|---|---|---|
| `globalOffsetSeconds` | number | Global offset preference (ITGmania default −0.008). `GetElapsedTimeFromBeat` subtracts `musicRate × globalOffsetSeconds` from every result (`TimingData.cpp`). | `PREFSMAN:GetPreference("GlobalOffsetSeconds")` |
| `musicRate` | number | Current music rate; the theme leaves it at `1`. | `GAMESTATE:GetSongOptionsObject("ModsLevel_Current"):MusicRate()` |
| `defaultSyncOffset` | string | `"SyncOffset_ITG"` or `"SyncOffset_NULL"`: the group offset given to packs without a `Pack.ini` (`Group.cpp`). | `PREFSMAN:GetPreference("DefaultSyncOffset")` |
| `showNativeLanguage` | boolean | Must be `true`, so `GetDisplay*` titles return the native (not transliterated) text (`Song.cpp`). | `PREFSMAN:GetPreference("ShowNativeLanguage")` |

### Pack

| Field | Type | Meaning | Binding |
|---|---|---|---|
| `name` | string | Group (pack folder) name. | `Song:GetGroupName()` |
| `hasPackIni` | boolean | Whether a valid `Pack.ini` was read. | `SONGMAN:GetGroup(song):HasPackIni()` |
| `syncOffset` | number | Group offset added to every song and chart offset: −0.009 for `SyncOffset=ITG`, 0 for `SyncOffset=NULL`, from `defaultSyncOffset` without a `Pack.ini`. | `SONGMAN:GetGroup(song):GetSyncOffset()` |

`pack` is `null` if `SONGMAN:GetGroup` returns `nil`.

## Song

| Field | Type | Meaning | Binding |
|---|---|---|---|
| `songDir` | string | Song folder, as a RageFile path (e.g. `/Songs/Pack/Song/`). Asset paths below are under it. | `Song:GetSongDir()` |
| `songFilePath` | string | The simfile ITGmania loaded. | `Song:GetSongFilePath()` |
| `title` | string | Main title. | `Song:GetDisplayMainTitle()` |
| `subtitle` | string | Subtitle. | `Song:GetDisplaySubTitle()` |
| `artist` | string | Artist. | `Song:GetDisplayArtist()` |
| `transliteration.title` | string | Transliterated title (falls back to `title`). | `Song:GetTranslitMainTitle()` |
| `transliteration.subtitle` | string | Transliterated subtitle. | `Song:GetTranslitSubTitle()` |
| `transliteration.artist` | string | Transliterated artist. | `Song:GetTranslitArtist()` |
| `genre` | string | Genre. | `Song:GetGenre()` |
| `origin` | string | Origin. | `Song:GetOrigin()` |
| `assets.music` | string \| null | Music file. | `Song:GetMusicPath()` |
| `assets.previewMusic` | string \| null | Preview music file. | `Song:GetPreviewMusicPath()` |
| `assets.banner` | string \| null | Banner. | `Song:GetBannerPath()` |
| `assets.background` | string \| null | Background. | `Song:GetBackgroundPath()` |
| `assets.jacket` | string \| null | Jacket. | `Song:GetJacketPath()` |
| `assets.cdTitle` | string \| null | CD title. | `Song:GetCDTitlePath()` |
| `assets.lyrics` | string \| null | Lyrics file. | `Song:GetLyricsPath()` |
| `preview.start` | number | Sample start, seconds. | `Song:GetSampleStart()` |
| `preview.length` | number | Sample length, seconds. | `Song:GetSampleLength()` |
| `displayBpm` | [number, number] | Display BPM range (min, max). | `Song:GetDisplayBpms()` |
| `displayBpmFlags.constant` / `.random` / `.secret` | boolean | Display BPM kind. | `Song:IsDisplayBpmConstant()`, `IsDisplayBpmRandom()`, `IsDisplayBpmSecret()` |
| `firstBeat` / `lastBeat` | number | First and last beat with notes. | `Song:GetFirstBeat()`, `GetLastBeat()` |
| `firstSecond` / `lastSecond` | number | The same, in seconds. | `Song:GetFirstSecond()`, `GetLastSecond()` |
| `musicLengthSeconds` | number | Music length. | `Song:MusicLengthSeconds()` |
| `bgChanges` | array | Layer-1 background changes. See [BG changes](#bg-changes). | `Song:GetBGChanges()` |
| `timing` | object | Song timing. See [Timing](#timing). | `Song:GetTimingData()` |

Missing assets: the path bindings return an empty string or `nil` when there is no file; both are written as `null`.

### BG changes

Each entry is `Song:GetBGChanges()`'s table copied field for field (`Song.cpp`). Only layer 1 is bound; layer 2 and foreground changes aren't reachable from Lua.

| Field | Type | Lua key |
|---|---|---|
| `startBeat` | number | `start_beat` |
| `rate` | number | `rate` |
| `transition` | string | `transition` |
| `effect` | string | `effect` |
| `file1` | string | `file1` |
| `file2` | string | `file2` |
| `color1` | string | `color1` |
| `color2` | string | `color2` |

## Timing

The same shape for the song's timing and each chart's timing. Segment lists come from the structured form of each `TimingData` getter (pass `true`), which returns `{beat, value…}` arrays from each segment's `GetValues()` (`TimingData.cpp`, `TimingSegments.cpp`). The theme names the values:

| Field | Entry fields | Binding (`TimingData:`…`(true)`) |
|---|---|---|
| `bpms` | `beat`, `bpm` | `GetBPMsAndTimes` |
| `stops` | `beat`, `seconds` | `GetStops` |
| `delays` | `beat`, `seconds` | `GetDelays` |
| `warps` | `beat`, `length` (beats) | `GetWarps` |
| `fakes` | `beat`, `length` (beats) | `GetFakes` |
| `timeSignatures` | `beat`, `numerator`, `denominator` | `GetTimeSignatures` |
| `tickcounts` | `beat`, `ticks` | `GetTickcounts` |
| `combos` | `beat`, `hit`, `miss` | `GetCombos` |
| `speeds` | `beat`, `ratio`, `delay`, `unit` (0 = beats, 1 = seconds) | `GetSpeeds` |
| `scrolls` | `beat`, `ratio` | `GetScrolls` |
| `labels` | `beat`, `label` (string) | `GetLabels` |

Plus:

| Field | Type | Meaning | Binding |
|---|---|---|---|
| `timeAtBeat0` | number | Raw `GetElapsedTimeFromBeat(0)`. | `TimingData:GetElapsedTimeFromBeat(0)` |
| `offset` | number | Derived offset, with `#OFFSET`'s sign: `−(timeAtBeat0 + musicRate × globalOffsetSeconds)`. | — (derived) |

There's no `Song:GetOffset` binding, so `offset` is derived. `GetElapsedTimeFromBeat(0)` is `−(#OFFSET + group offset) − musicRate × GlobalOffsetSeconds` (`TimingData.cpp`), so undoing the global offset leaves **`offset` = `#OFFSET` + `pack.syncOffset`: it includes the pack's sync offset.** Compare it with our effective offset plus the [`syncBias`](/design/chart-format#pack-snt-yaml) adjustment, not with `timing.offset` alone. A stop or delay at beat 0 may make the derivation ambiguous; the corpus tests check those charts against the segment lists.

## Charts

| Field | Type | Meaning | Binding |
|---|---|---|---|
| `index` | integer | 0-based position in `Song:GetAllSteps()`. | `Song:GetAllSteps()` |
| `stepsType` | string | e.g. `"StepsType_Dance_Single"`. | `Steps:GetStepsType()` |
| `difficulty` | string | e.g. `"Difficulty_Hard"`, `"Difficulty_Edit"`. | `Steps:GetDifficulty()` |
| `meter` | integer | Meter. | `Steps:GetMeter()` |
| `description` | string | Description; an edit chart's `custom` id is derived from it ([Conversion](/design/chart-format#conversion)). | `Steps:GetDescription()` |
| `chartName` | string | SSC `#CHARTNAME`. | `Steps:GetChartName()` |
| `chartStyle` | string | SSC `#CHARTSTYLE`. | `Steps:GetChartStyle()` |
| `credit` | string | Step author. | `Steps:GetAuthorCredit()` |
| `filename` | string | File the chart was loaded from. | `Steps:GetFilename()` |
| `displayBpm` | [number, number] | Chart display BPM range. | `Steps:GetDisplayBpms()` |
| `displayBpmFlags` | object | As for the song. | `Steps:IsDisplayBpmConstant()`, `IsDisplayBpmRandom()`, `IsDisplayBpmSecret()` |
| `usesOwnTiming` | boolean | Whether the chart has split timing. | `Song:IsStepsUsingDifferentTiming(steps)` |
| `timing` | object | The chart's **effective** timing: its own when `usesOwnTiming`, otherwise the song's (`Steps::GetTimingData`). Same shape as [Timing](#timing). | `Steps:GetTimingData()` |
| `grooveStats.hash` | string | GrooveStats chart hash: 16 hex characters. | `Steps:GetGrooveStatsHash()` |
| `grooveStats.version` | integer | Hash algorithm version (3 at `8a3bf88`). | `Steps:GetGrooveStatsHashVersion()` |
| `radar` | object | Per-player radar values, keyed `"PlayerNumber_P1"` and `"PlayerNumber_P2"`. See [Radar](#radar). | `Steps:GetRadarValues(pn)` |
| `notesPerMeasure` | object | Per-player note counts per measure, same keys, each an array of integers. | `Steps:GetNotesPerMeasure(pn)` |
| `timeSamples` | array | Sampled beat → time pairs. See [Time samples](#time-samples). | `TimingData:GetElapsedTimeFromBeat` |

Both players are dumped because routine (composite) charts split into a different part per player (`Steps.cpp`); for other charts the two are equal.

### Radar

`Steps:GetRadarValues(pn)` returns a `RadarValues` object whose only method is `GetValue(category)` (`RadarValues.cpp`). The theme writes one key per `RadarCategory` (`GameConstantsAndTypes.cpp`), named as in ITGmania:

`Stream`, `Voltage`, `Air`, `Freeze`, `Chaos` (0–1 ratings), and the counts `Notes`, `TapsAndHolds`, `Jumps`, `Holds`, `Mines`, `Hands`, `Rolls`, `Lifts`, `Fakes`.

With no per-note binding ([gap](/research/itgmania-oracle#gaps)), the counts and `notesPerMeasure` are how the corpus tests narrow down a GrooveStats hash mismatch.

### Time samples

`GetElapsedTimeFromBeat` on the chart's effective timing, at each of these beats, in ascending order without duplicates:

- every integer beat from 0 to `ceil(song.lastBeat)`;
- the `beat` of every `bpms`, `stops`, `delays`, `warps` and `fakes` entry;
- the end beat (`beat + length`) of every warp.

Each entry is `{ "beat": number, "time": number }`, where `time` is the raw binding result (global offset included, as in `timeAtBeat0`).

## Example

A one-chart song in a pack with `SyncOffset=ITG`, `#OFFSET:-0.100`, 120 BPM and a 0.5 s stop at beat 8. `timeSamples` is shortened.

```json
{
  "version": 1,
  "itgmania": {
    "version": "1.3.0-BETA-git-8a3bf8884a",
    "commit": "8a3bf8884acdcb69363f7f0ea592138e398c71e4"
  },
  "environment": {
    "globalOffsetSeconds": 0,
    "musicRate": 1,
    "defaultSyncOffset": "SyncOffset_ITG",
    "showNativeLanguage": true
  },
  "pack": { "name": "Example Pack", "hasPackIni": true, "syncOffset": -0.008999999612569809 },
  "song": {
    "songDir": "/Songs/Example Pack/Example Song/",
    "songFilePath": "/Songs/Example Pack/Example Song/song.ssc",
    "title": "Example Song",
    "subtitle": "(Extended Mix)",
    "artist": "Example Artist",
    "transliteration": { "title": "Example Song", "subtitle": "(Extended Mix)", "artist": "Example Artist" },
    "genre": "Trance",
    "origin": "",
    "assets": {
      "music": "/Songs/Example Pack/Example Song/music.ogg",
      "previewMusic": "/Songs/Example Pack/Example Song/music.ogg",
      "banner": "/Songs/Example Pack/Example Song/banner.png",
      "background": "/Songs/Example Pack/Example Song/bg.png",
      "jacket": null,
      "cdTitle": null,
      "lyrics": null
    },
    "preview": { "start": 45.119998931884766, "length": 12 },
    "displayBpm": [120, 120],
    "displayBpmFlags": { "constant": true, "random": false, "secret": false },
    "firstBeat": 0,
    "lastBeat": 63,
    "firstSecond": 0.10899999737739563,
    "lastSecond": 32.109001159667969,
    "musicLengthSeconds": 40,
    "bgChanges": [
      {
        "startBeat": 0, "rate": 1, "transition": "", "effect": "",
        "file1": "bg.png", "file2": "", "color1": "", "color2": ""
      }
    ],
    "timing": {
      "bpms": [{ "beat": 0, "bpm": 120 }],
      "stops": [{ "beat": 8, "seconds": 0.5 }],
      "delays": [],
      "warps": [],
      "fakes": [],
      "timeSignatures": [{ "beat": 0, "numerator": 4, "denominator": 4 }],
      "tickcounts": [{ "beat": 0, "ticks": 4 }],
      "combos": [{ "beat": 0, "hit": 1, "miss": 1 }],
      "speeds": [{ "beat": 0, "ratio": 1, "delay": 0, "unit": 0 }],
      "scrolls": [{ "beat": 0, "ratio": 1 }],
      "labels": [{ "beat": 0, "label": "Song Start" }],
      "timeAtBeat0": 0.10899999737739563,
      "offset": -0.10899999737739563
    }
  },
  "charts": [
    {
      "index": 0,
      "stepsType": "StepsType_Dance_Single",
      "difficulty": "Difficulty_Hard",
      "meter": 9,
      "description": "",
      "chartName": "",
      "chartStyle": "",
      "credit": "Simfile author",
      "filename": "/Songs/Example Pack/Example Song/song.ssc",
      "displayBpm": [120, 120],
      "displayBpmFlags": { "constant": true, "random": false, "secret": false },
      "usesOwnTiming": false,
      "timing": { "...": "same as song.timing" },
      "grooveStats": { "hash": "0123456789abcdef", "version": 3 },
      "radar": {
        "PlayerNumber_P1": {
          "Stream": 0.52, "Voltage": 0.41, "Air": 0.12, "Freeze": 0.05, "Chaos": 0.18,
          "Notes": 256, "TapsAndHolds": 240, "Jumps": 16, "Holds": 4, "Mines": 8,
          "Hands": 0, "Rolls": 0, "Lifts": 0, "Fakes": 0
        },
        "PlayerNumber_P2": { "...": "same as P1" }
      },
      "notesPerMeasure": {
        "PlayerNumber_P1": [16, 16, 8, 16],
        "PlayerNumber_P2": [16, 16, 8, 16]
      },
      "timeSamples": [
        { "beat": 0, "time": 0.10899999737739563 },
        { "beat": 1, "time": 0.60899996757507324 },
        { "beat": 9, "time": 5.1090002059936523 }
      ]
    }
  ]
}
```

`"..."` entries are elisions for this page; a real dump repeats the full object. Here `offset` = `#OFFSET` (−0.100) + `pack.syncOffset` (−0.009) = −0.109, so beat 0 is at 0.109 s.
