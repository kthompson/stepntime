# Contributing

Step n Time is built mostly by coding agents, with Kevin making product decisions. The standing agent instructions are in [`AGENTS.md`](https://github.com/kthompson/stepntime/blob/main/AGENTS.md); this page summarises the workflow.

## Tracking work

- **Issues** track tasks, bugs and decisions. Each belongs to a roadmap [milestone](/guide/roadmap) (M0–M7).
- **PRs** deliver one slice of work, link their issue with `Closes #N`, and are kept to **one commit**. Merges are squash-only.
- [ADRs](/adr/) are the decision record. A change to an accepted decision needs a new ADR.

## Agent identities

Agents act on GitHub as their own identities, not as Kevin. **Cora** commits, pushes and opens PRs. **Sarah** (security) and **Alex** (architecture) review them. Kevin approves and merges. See [Agent identities](./agent-identities) for the setup and the helper.

## Labels

| Label | Meaning |
|---|---|
| `agent-ready` | Scoped and safe for an agent to pick up |
| `in-progress` | Someone is working on it |
| `needs-decision` | A product decision is needed from Kevin |
| `blocked` | Waiting on something else (usually a decision) |
| `tracking` | Epic or daily review issue |
| `bug` | Something isn't working |
| `primitive:composes` / `primitive:extends` / `primitive:adds` | PR risk against the [primitives map](./architecture/primitives) |

## Product decisions

Agents don't guess product choices — gameplay feel, scoring, UX, format and licensing decisions, or anything that would change an accepted ADR. They file a **Decision needed** issue (label `needs-decision`) with the options and a recommendation, and work on something else meanwhile.

## Merge policy

PRs that only touch docs, tests or tooling may be merged by an agent once CI passes. PRs that change product behavior wait for Kevin's review and merge.
