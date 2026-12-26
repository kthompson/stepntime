# ADR-0001: Record architecture decisions

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

Step n Time starts as a solo project that should later be easy for contributors to join. Decisions made early (language, chart format, scoring) are expensive to revisit, and their reasoning is easily lost.

## Decision

We record significant decisions as Architecture Decision Records in `docs/adr/`, using the [template](./template). An ADR is short, numbered, dated and has a status. Accepted ADRs are not rewritten; a changed decision gets a new ADR that supersedes the old one. Experiments that inform an ADR are written up under `docs/experiments/` ([process](/process/experiments)).

## Consequences

- New contributors can read why things are the way they are.
- Writing an ADR adds a little overhead to each major decision.

## Alternatives considered

- **Decisions in issues/PR descriptions only:** hard to find and not versioned with the code.
- **One large design document:** tends to drift and hides which parts are settled.
