# ADR-0011: Monorepo and dual licence

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

The game, core libraries, CLI tools, server and docs share models and evolve together. The project should be easy to contribute to and safe to use in other projects.

## Decision

- A single repository with top-level `core/`, `formats/`, `scoring/`, `game/`, `server/`, `cli/`, `tests/`, `schemas/`, `docs/` and `tools/` directories (final layout follows [ADR-0004](./0004-language)'s language conventions).
- Licence: dual **Apache-2.0 OR MIT**, at the user's option. Contributions are accepted under the same terms.
- We never commit or redistribute StepMania songs, music or packs. Test corpora stay local; CI uses CC or self-authored fixtures.
- Branches are kept to a single commit per change.

## Consequences

- Atomic changes across client, server and schema.
- One CI pipeline with path-based job filtering as it grows.

## Alternatives considered

- **Separate repositories:** versioning overhead for shared code.
- **GPL:** discourages reuse of the format and scoring libraries.
