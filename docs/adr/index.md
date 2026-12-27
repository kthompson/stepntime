# Architecture decision records

We record significant decisions as ADRs ([ADR-0001](./0001-record-architecture-decisions)). Each is short, dated, and immutable once accepted. A changed decision gets a new ADR that supersedes the old one.

To add one, copy the [template](./template), take the next number, and add it to this table and to `docs/.vitepress/config.mts`.

| ADR | Title | Status |
|---|---|---|
| [0001](./0001-record-architecture-decisions) | Record architecture decisions | Accepted |
| [0002](./0002-import-stepmania-content-own-ui) | Import StepMania content, build our own UI | Accepted |
| [0003](./0003-no-cpp) | No C++ in our code; C libraries allowed | Accepted |
| [0004](./0004-language) | Strongly typed language: C# or Rust | **Proposed** (decided by M1 spike) |
| [0005](./0005-native-chart-format-yaml) | Native chart format: strict-subset YAML | Accepted (amended by [0015](./0015-one-file-per-song)) |
| [0006](./0006-rational-beat-positions) | Rational beat positions | Accepted |
| [0007](./0007-itgmania-reference-and-lua-oracle) | ITGmania as reference; Lua oracle for tests | Accepted |
| [0008](./0008-scoring-systems) | Scoring: ITG, FA+ and EX | Accepted |
| [0009](./0009-own-online-service) | Own online service, no GrooveStats | Accepted |
| [0010](./0010-platform-targets) | Platform targets | Accepted |
| [0011](./0011-monorepo-and-licence) | Monorepo and dual licence | Accepted |
| [0012](./0012-docs-vitepress) | Docs site with VitePress | Accepted |
| [0013](./0013-noteskin-converter) | Noteskins via a converter | Accepted |
| [0014](./0014-typescript-tooling) | TypeScript tooling: pnpm, Vite, React, React Router | Accepted |
| [0015](./0015-one-file-per-song) | One file per song | Accepted |
