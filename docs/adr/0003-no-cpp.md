# ADR-0003: No C++ in our code; C libraries allowed

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

StepMania and ITGmania are large C++ code bases. We want a memory-safe, strongly typed code base that is pleasant to maintain. Some of the best media libraries (FFmpeg, miniaudio, SDL3, libopus, Chromaprint), though, are C.

## Decision

- Our own code is not written in C++.
- We may depend on **C** libraries through FFI where they are the best option (FFmpeg for video, miniaudio for audio, SDL3 for windowing/input, codec libraries).
- Building third-party C++ projects for *testing* (such as ITGmania for the [oracle](./0007-itgmania-reference-and-lua-oracle)) is allowed; we never ship or link their code.

## Consequences

- Native libraries must be built or fetched for each platform in CI and packaged per OS.
- FFI boundaries need careful ownership and threading rules, documented at each binding.

## Alternatives considered

- **Pure managed/safe code only:** no adequate video decoding, and weaker audio device support.
- **Allow C++:** contradicts a core project goal.
