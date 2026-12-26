# ADR-0014: TypeScript tooling

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

Some parts of the project will be TypeScript even though the game client won't be: the docs site, and later the registry/leaderboard website, admin tools and possibly a web spectator. A consistent toolchain avoids churn.

## Decision

For any TypeScript in the repo:

- **pnpm** for package management (workspaces when there is more than one package);
- **Vite** for building and dev servers;
- **React** with **React Router** for web applications;
- TypeScript `strict` mode.

VitePress ([ADR-0012](./0012-docs-vitepress)) is Vite-based, so it fits; it is the exception that uses Vue internally for the docs theme.

## Consequences

- One package manager and build tool across all web packages.
- Contributors need Node.js and pnpm (via Corepack).

## Alternatives considered

- **npm / yarn:** pnpm is faster and stricter about dependencies.
- **Next.js / Remix-style frameworks:** more server coupling than we need; React Router covers routing, and the server is separate.
