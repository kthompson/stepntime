# ADR-0012: Docs site with VitePress

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

We want design docs, ADRs, the chart format spec and (later) player and contributor guides in the repository as Markdown, published as a website.

## Decision

- Use [VitePress](https://vitepress.dev/) in `docs/`, managed with pnpm ([ADR-0014](./0014-typescript-tooling)).
- Markdown in the repo is the source of truth. The site is built in CI; dead links fail the build.
- Sidebar entries for ADRs are maintained in `docs/.vitepress/config.mts` alongside `docs/adr/index.md`.

## Consequences

- Docs live next to the code and change in the same commits.
- Docs builds need Node.js.

## Alternatives considered

- **Docusaurus:** heavier, React-based; more than we need for docs.
- **mdBook:** good for Rust projects, but less flexible theming and no Vite/Vue ecosystem.
- **GitHub wiki:** not versioned with the code.
