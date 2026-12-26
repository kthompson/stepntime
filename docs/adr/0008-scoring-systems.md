# ADR-0008: Scoring: ITG, FA+ and EX

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

ITG players expect Simply Love's scoring on ITGmania: ITG dance-point percentage, an FA+ 15 ms window, and EX score. Leaderboards are only meaningful if every client and the server compute scores identically.

## Decision

- Support **ITG (DP%)**, **FA+** and **EX** scoring, matching current Simply Love behaviour. FA+ is a 15 ms "W0" window layered on top of ITG mode, as Simply Love does today, rather than a separate mode that drops the outer window.
- Window sizes, weights and formulas are specified in [Scoring](/design/scoring).
- Scoring lives in an engine-free library that the server shares to re-simulate replays ([ADR-0009](./0009-own-online-service)).
- ITGmania's gameplay fixes are adopted as defaults: the mine fix, the overlapping-hold fix, held-miss tracking, per-player visual delay and per-player window disabling.
- A casual mode (simplified windows and weights) is planned for M4.

## Consequences

- Scores are comparable with players' ITGmania experience.
- Constants must be pinned with tests against the reference definitions.

## Alternatives considered

- **Our own scoring system only:** players would lose their familiar benchmarks.
- **Etterna Wife / DDR money score:** different communities; may be added later.
