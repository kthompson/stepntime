# ADR-0006: Rational beat positions

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

StepMania stores notes at 48 rows per beat (192 per measure) and timing segments as float beats. Some snaps (such as 1/20 and 1/28) can't be represented exactly, and float beats accumulate representation error. We want exact positions for any snap so that editing, hashing and round-tripping are lossless.

## Decision

- Every note and timing segment (BPM, stop, delay, warp, time signature, tickcount, combo, speed, scroll, fake, label, BG change) is positioned at a **reduced rational beat** (64-bit numerator/denominator with overflow checks; big-integer fallback in the importer only).
- In note blocks, the row count of each measure sets the denominator: beat = 4·measure + 4·row/rows.
- Values that are floats in the source (BPM, seconds) are stored as **decimal strings** and parsed exactly, so values never drift through float conversion.
- Gameplay converts to double-precision seconds **once at load time**.
- `.ssc` export snaps to 48 ticks per beat and **warns** for every note that can't be represented exactly.

## Consequences

- Lossless editing at any snap; stable chart hashes.
- Exporting charts with non-48-compatible snaps back to StepMania is lossy (with warnings).

## Alternatives considered

- **Fixed 48 ticks/beat:** StepMania-compatible, but can't represent every snap.
- **Fixed 960 ticks/beat:** covers more snaps, but is still not universal.
- **Float beats:** imprecise; unstable hashes.
