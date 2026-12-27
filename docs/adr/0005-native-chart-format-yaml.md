# ADR-0005: Native chart format: strict-subset YAML

- **Status:** Accepted; file layout amended by [ADR-0015](./0015-one-file-per-song)
- **Date:** 2026-12-26

## Context

We need one chart format to serve as the game's load format, the editor's save format, and what the online registry stores and validates. StepMania's formats are loosely specified. They carry decades of quirks and float-based timing, and they mix song and chart concerns. The format should be readable, diff cleanly in Git and in the registry, validate against a schema, and convert easily to and from `.sm`/`.ssc`.

## Decision

Use a **strict subset of YAML 1.2** in a **hybrid** style:

- Metadata, timing segments and per-chart info are structured YAML maps.
- Note data is a YAML literal block scalar (`|`) of SM/SSC-style measure rows (`1001`, `0M00`, `,` between measures).
- **Subset:** no anchors, aliases, custom tags, flow-style collections or multi-document streams. Free text and version-like strings are always quoted.
- **Loading:** safe loader → node tree → validation against a **versioned JSON Schema** → typed model. A subset linter enforces the rules independently of the YAML library.
- **Writing:** our own canonical emitter, with stable key order, quoting and indentation, LF line endings, and minimal rows per measure. Canonical output is byte-stable.
- Every file has an integer top-level `version`. Readers migrate older versions forward; writers always emit the current version.
- A binary cache (keyed by file hash + format version) speeds up library scans. YAML stays the source of truth.

The full specification is in [Native chart format](/design/chart-format).

## Consequences

- Readable, diff-friendly charts that are easy to review in the registry.
- YAML libraries in both candidate languages lean toward YAML 1.1 semantics (for example, `no` → false), so the linter and quoting rules are mandatory.
- Writing our own emitter is extra work, but it guarantees canonical output.

## Alternatives considered

- **Pure JSON:** verbose, poor diffs for note data, no comments.
- **SSC-like custom text format:** needs a bespoke parser and tooling, with no schema ecosystem.
- **Binary:** not reviewable or diffable; fine as a cache, not as the shared format.
- **TOML:** awkward for long block content and nested arrays of tables.
