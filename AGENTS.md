# Agent instructions

Standing instructions for coding agents (and humans) working in this repo. Keep this file lean; details live in the [docs site](docs/) and the [ADRs](docs/adr/index.md).

## Sources of truth

- **ADRs in `docs/adr/` are the decision record.** Read the relevant ones before starting. Never contradict an accepted ADR; a changed decision needs a new ADR that supersedes it, and that is a product decision (see below).
- [Roadmap](docs/guide/roadmap.md) and milestones order the work. [Design docs](docs/design/) hold specs.
- [`docs/contributing/architecture/primitives.yaml`](docs/contributing/architecture/primitives.yaml) maps the system's primitives to code roots.

## Picking up work

1. Take an open issue labelled `agent-ready` that is not `in-progress`, `blocked` or `needs-decision`. Prefer the lowest open milestone.
2. Label it `in-progress` and assign yourself (or note the session) before starting.
3. Work on a branch named after the issue, e.g. `42-rational-type`.
4. If the issue is too big for one PR, split it: file follow-up issues and do the first slice.

## Pull requests

- **One commit per branch.** Amend and force-push (`git commit --amend`, `git push --force-with-lease`) instead of stacking fixup commits. Merges are squash-only.
- Link the issue with `Closes #N` in the PR body.
- Fill in the PR template, including the **Primitives** section: risk (`composes` / `extends` / `adds`) and affected primitive ids. The primitives workflow labels the PR and posts a summary; `adds` must update `primitives.yaml` in the same PR.
- Run validation before pushing (see below) and keep CI green.
- **Merge policy:** PRs that only touch docs, tests or tooling may be merged by the agent once CI passes. PRs that change product behavior wait for Kevin's review and merge.

## Validation

```sh
# docs site
cd docs && pnpm install && pnpm build
# repo tooling (primitives map + classifier)
cd tools/primitives && pnpm install && pnpm check
# M1 spike analysis script
cd tools/spike-analysis && pnpm install && pnpm check
```

Add language-specific commands here once [ADR-0004](docs/adr/0004-language.md) is decided.

## Stop and ask: product decisions

Don't guess product choices. Stop, file (or comment on) an issue labelled `needs-decision` that lists the options with pros/cons and your recommendation, label the blocked work `blocked`, and move on to other work. Product decisions include:

- gameplay feel: timing windows, judgments, life, input handling, defaults players notice;
- scoring rules and their presentation;
- UX, UI layout and visual design;
- chart/file format choices (field names, versions, compatibility);
- licensing and dependencies with licence implications;
- anything that would change an accepted ADR.

Implementation details within an accepted design (naming, internal structure, tests) are yours to decide.

## Hard rules

- No C++ in our code ([ADR-0003](docs/adr/0003-no-cpp.md)).
- Never commit StepMania songs, music or packs; CI uses CC or self-authored fixtures ([ADR-0011](docs/adr/0011-monorepo-and-licence.md)).
- TypeScript uses pnpm, Vite and `strict` mode ([ADR-0014](docs/adr/0014-typescript-tooling.md)).
