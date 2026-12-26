# ADR-0009: Own online service, no GrooveStats

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

ITGmania + Simply Love integrate with GrooveStats (score submission, leaderboards, rivals, QR uploads) and event services (ITL, Stamina RPG). We want online features but control over our own data, ranking rules and chart registry.

## Decision

Build our own service (M6) and do **not** integrate with GrooveStats. Planned features:

- accounts and profiles, with OAuth (Discord/GitHub/Steam), device tokens, and QR/device-code login for cabinets;
- per-chart leaderboards keyed by our `chartId`, scoring mode and rate, with **ranked and unranked** charts (any chart can record scores; curated packs are ranked);
- replays (input-event logs) **re-simulated server-side** with the shared scoring library, for anti-cheat and eligibility checks;
- a step-file registry (upload, version history, schema validation, ratings and comments) that **never stores audio**;
- friends, rivals and cloud profile sync.

**Stack:** PostgreSQL. The server language follows the client ([ADR-0004](./0004-language)): ASP.NET Core for C#, axum for Rust. Any web frontends follow [ADR-0014](./0014-typescript-tooling).

## Consequences

- We own ranking rules, chart identity and moderation.
- We also own hosting, abuse handling and the costs that come with them.
- Players can't carry their GrooveStats history over.

## Alternatives considered

- **GrooveStats integration:** existing community, but external control and API dependence.
- **Both:** doubles integration work. Can be revisited.
