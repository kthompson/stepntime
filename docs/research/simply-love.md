# Simply Love expectations

What ITG players expect from [Simply Love](https://github.com/Simply-Love/Simply-Love-SM5) (`itgmania-release`) on [ITGmania](https://github.com/itgmania/itgmania). It feeds M3/M4 features and the [scoring spec](/design/scoring).

## Modes

- Current selectable modes are **Casual** and **ITG**. FA+ is a 15 ms W0 overlay within ITG mode; the standalone FA+ mode was removed in [5.4.0](https://github.com/Simply-Love/Simply-Love-SM5/releases/tag/5.4.0).
- Casual mode simplifies the flow and caps difficulty (default 10). ([guide](https://github.com/Simply-Love/Simply-Love-SM5/blob/itgmania-release/Other/Documentation/CasualMode-README.md))
- Constants: [SL_Init.lua](https://github.com/Simply-Love/Simply-Love-SM5/blob/itgmania-release/Scripts/SL_Init.lua), [SL-Helpers.lua](https://github.com/Simply-Love/Simply-Love-SM5/blob/itgmania-release/Scripts/SL-Helpers.lua).

## Player options

- **Field:** X/C/M speed, Mini, perspective, noteskin, judgment and hold-judgment graphics, combo font, background filter, field offset, per-player visual delay, music rate.
- **Gameplay:** turn and scroll mods; hiding receptors, background, combo, life bar, score, danger and explosions; life-meter style; FA+ and EX toggles.
- **Feedback:**
  - step stats or target-score graph; target grade, machine best or personal best;
  - subtractive scoring, pacemaker, NPS graph;
  - judgment tilt, column cues, column flashes;
  - error bars (colourful, monochrome, text; trimming; multiple ticks).
- **Reading aids:** measure counter (8th–32nd) with lookahead, measure lines.

([SL-PlayerOptions.lua](https://github.com/Simply-Love/Simply-Love-SM5/blob/itgmania-release/Scripts/SL-PlayerOptions.lua))

## Song select

- **Sorts:** series, group, title, artist, genre, BPM, length, meter, popularity, recent, top grade.
- Favourites and playlists; profile switching.
- **Search** by song or `pack/song`, with bracketed BPM and difficulty filters.
- **Chart pane:**
  - radar counts, local and online scores, rivals;
  - density graph and peak NPS;
  - **pattern analysis:** crossovers, footswitches, sideswitches, jacks, brackets, total stream.
- Shortcuts to the leaderboard, practice and test input.

([SortMenu](https://github.com/Simply-Love/Simply-Love-SM5/blob/itgmania-release/BGAnimations/ScreenSelectMusic%20overlay/SortMenu/default.lua), [DensityGraph](https://github.com/Simply-Love/Simply-Love-SM5/blob/itgmania-release/BGAnimations/ScreenSelectMusic%20overlay/PerPlayer/DensityGraph.lua))

## Evaluation

- Judgment and score panes, **per-column judgment counts**, machine and personal records.
- Scatter plot over chart density; life graph.
- **Offset histogram:** signed mean, mean absolute error, std-dev, max, median, mode. Misses are excluded.
- QR / automatic score upload with eligibility explanations.

## Online and events (functional equivalents to design for)

- **GrooveStats:** chart-identified score submission, global and local leaderboards, rivals, eligibility checks, QR login and upload.
- **ITL:** event charts award pass points plus accuracy-based points; tracks EX, clear type and modifier rules.
- **Stamina RPG:** event progress, quests, unlockable song downloads.
- **BoogieStats:** a proxy that records scores on unranked charts → we want ranked and unranked scores natively.
- Experimental online lobbies (Simply Love [5.9.0](https://github.com/Simply-Love/Simply-Love-SM5/releases/tag/5.9.0)).

## Other

- Test input screen (pad visualisation).
- Practice mode with NPS graph and position indicator.
- Courses, marathons, USB profiles.
- Global offset and visual-delay settings.
- **Pack sync bias** for the historical ITG 9 ms convention ([ITGmania 1.0](https://github.com/itgmania/itgmania/releases/tag/v1.0.0)).

## ITGmania engine changes players notice

- Mine fix, held-miss tracking, overlapping-hold fix.
- Per-player visual delay, per-player timing-window disabling.
- Note render ordering, song reload from song select.
- Later releases: technical-pattern analysis in the engine, routine/couples support. ([README](https://github.com/itgmania/itgmania/blob/release/README.md), [1.3.0](https://github.com/itgmania/itgmania/releases/tag/v1.3.0))
