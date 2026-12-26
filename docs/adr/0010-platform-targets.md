# ADR-0010: Platform targets

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

Most dance-game players (and cabinets) run Windows, but we don't want to box ourselves in. Development must work on Linux, macOS and Windows.

## Decision

- **Primary target:** Windows 10 1809+ (x64; ARM64 later).
- Linux and macOS **must keep building and passing tests in CI from day one**, even before they are release targets.
- Platform-specific code (audio devices, HID quirks, file locations) sits behind small interfaces with one implementation per OS.
- Audio on Windows uses WASAPI shared mode, with global and per-player audio/visual offsets and a calibration screen. Exclusive mode/ASIO is not a v1 goal.
- Distribution: GitHub releases (installer and portable) first, Steam later.

## Consequences

- CI runs a three-OS matrix.
- Native dependencies need builds for every OS.

## Alternatives considered

- **Windows-only:** simpler at first, but contradicts the portability goal.
- **Windows 7 support:** incompatible with current runtimes.
