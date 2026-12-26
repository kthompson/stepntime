# Scoring

Reference values from current Simply Love (`itgmania-release`) on ITGmania. Decision: [ADR-0008](/adr/0008-scoring-systems).

## Timing windows

Effective window = `base × timingWindowScale + 1.5 ms` (ITGmania `src/Player.cpp`). The values below are **± ms at scale 1.0**, with the add already included.

| Window | Judgment | ITG | Casual |
|---|---|---:|---:|
| W0 (FA+ overlay) | Fantastic (white/blue) | 15 | — |
| W1 | Fantastic | 23 | 23 |
| W2 | Excellent | 44.5 | 44.5 |
| W3 | Great | 103.5 | 103.5 |
| W4 | Decent | 136.5 | 103.5 |
| W5 | Way Off | 181.5 | 103.5 |

| Window | Base (ms) |
|---|---:|
| Hold | 320 |
| Mine | 70 |
| Roll | 350 |

FA+ is shown as a W0 split of the Fantastic window inside ITG mode, so the outer Way Off window is kept. The historical standalone FA+ mode (W1..W5 = 15 / 23 / 44.5 / 103.5 / 136.5) is not offered.

## ITG dance points (DP%)

| W1 | W2 | W3 | W4 | W5 | Miss | Held | Let go | Mine hit |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 5 | 4 | 2 | 0 | −6 | −12 | 5 | 0 | −6 |

Percentage = earned DP ÷ maximum possible DP.

## EX score

| W0 | W1 (outside W0) | W2 | W3 | W4 / W5 / Miss | Held hold/roll | Dropped hold/roll | Mine hit |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 3.5 | 3 | 2 | 1 | 0 | 1 | 0 | −1 |

- Denominator = `3.5 × (taps and holds) + 1 × (holds + rolls)`.
- The percentage is floored to two decimal places and clamped at ≥ 0.

## Casual weights (M4)

| W1 | W2 | W3 | W4 | W5 | Miss | Held | Let go | Mine hit |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 3 | 2 | 1 | 0 | 0 | 0 | 3 | 0 | −1 |

## Engine behaviour adopted from ITGmania

- **Mine fix:** mines are judged correctly when a panel is already held.
- **Overlapping-hold fix.**
- **Held-miss tracking:** records notes missed while the panel was held, for pad diagnosis.
- **Per-player visual delay** and **per-player timing-window disabling**.

## Sources

- Simply-Love-SM5 `Scripts/SL_Init.lua` (windows, weights), `Scripts/SL-Helpers.lua` (W0, EX calculation).
- ITGmania `src/Player.cpp` (window calculation).
- Full citations: [Simply Love expectations](/research/simply-love).
