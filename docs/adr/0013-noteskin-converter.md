# ADR-0013: Noteskins via a converter

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

Players care about noteskins. StepMania noteskins are directories of textures plus `metrics.ini` and Lua (`NoteSkin.lua`, element redirects, actor files). Running them directly would mean embedding Lua and part of the Actor API, which [ADR-0002](./0002-import-stepmania-content-own-ui) rules out.

## Decision

- Define our own noteskin format: textures and declarative metadata for receptors, taps per quantization, hold/roll bodies and caps, mines, lifts and explosions.
- Provide a **converter** (`snt noteskin-convert`) that translates common texture- and metrics-based StepMania noteskins to our format, statically evaluating the simple Lua patterns they use (redirects, rotations per column, quantization frames).
- The converter reports elements it can't convert instead of guessing.
- Start with StepMania's default noteskins and those most used with Simply Love.

## Consequences

- No Lua runtime in the game.
- Exotic, heavily scripted noteskins won't convert, or will convert only partially.

## Alternatives considered

- **Embed a Lua runtime (such as MoonSharp in C#) with a minimal noteskin API:** high compatibility cost, and reintroduces Lua.
- **Only support our own format:** players lose their favourite skins.
