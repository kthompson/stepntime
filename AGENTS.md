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

## GitHub identities

Coding agents act on GitHub as **Cora** (`stepntime-cora`), never as Kevin, so that Kevin can review and approve their PRs. Setup and details: [Agent identities](docs/contributing/agent-identities.md).

- **Every** commit, push, PR creation or edit, PR or issue comment, and label or assignee change by a coding agent runs as Cora, through the helper in the same shell command (each tool call starts a fresh shell):
  ```sh
  eval "$(node tools/agent-identity/src/cli.ts env cora)" && git commit ... && git push ...
  node tools/agent-identity/src/cli.ts run cora -- gh pr create ...
  ```
- Don't use the app's built-in pull request tools (create or update PR, review-thread replies) or Agent merge: they act as Kevin. Use `gh` under Cora instead.
- Only the PR review gate uses **Sarah** (`env sarah`, security) and **Alex** (`env alex`, architecture). Coding agents never use them.
- Keep the `Co-authored-by: Copilot App <223556219+Copilot@users.noreply.github.com>` trailer on commits.
- If `node tools/agent-identity/src/cli.ts check cora` fails or `env` exits non-zero, **stop and report it**. Never fall back to Kevin's account, and never read, print or copy files in `~/.config/stepntime/`.
- Cora's token has no `workflow` scope, so pushes that change `.github/workflows/` are rejected. Describe the needed workflow change in the PR or an issue for Kevin.

## Validation

```sh
# docs site
cd docs && pnpm install && pnpm build
# repo tooling (primitives map + classifier)
cd tools/primitives && pnpm install && pnpm check
# agent identity helper
cd tools/agent-identity && pnpm install && pnpm check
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
