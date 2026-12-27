# Primitives map

The primitives map names the system's building blocks — chart format, rational beats, timing engine, importers, scoring, gameplay and so on — and assigns each a set of **code roots**. It gives PR reviews a stable vocabulary for *what* a change touches and *how risky* it is.

The map is [`docs/contributing/architecture/primitives.yaml`](https://github.com/kthompson/stepntime/blob/main/docs/contributing/architecture/primitives.yaml). Most code roots are planned directories from [ADR-0011](/adr/0011-monorepo-and-licence) (`status: planned`) until the code lands.

## Risk labels

| Label | Meaning |
|---|---|
| `composes` | Wires existing primitives without changing them |
| `extends` | Changes a primitive's behavior, shape, or contract |
| `adds` | Introduces a new primitive — update the map in the same PR |

Authors check one risk in the PR template's **Primitives** section.

## The primitives workflow

On every pull request, `.github/workflows/primitives.yml` runs the classifier in `tools/primitives`:

1. Validates the map (unique ids, known groups, existing docs paths, existing code roots for `active` primitives).
2. Maps each changed file to a primitive by longest code-root prefix.
3. Detects a risk: `adds` if the map gains a primitive, `extends` if a primitive's non-test files change or a primitive is reshaped, otherwise `composes`. The declared risk wins, except that a new primitive always means `adds`, and `adds` without a map change fails the check.
4. Applies the matching `primitive:*` label and keeps one sticky comment listing the affected primitives, warnings and unmatched files.

Run it locally:

```sh
cd tools/primitives
pnpm install
pnpm check                                   # typecheck, tests, map validation
pnpm classify --base origin/main --head HEAD # summary for your branch
```

## When to edit the map

Only when adding, removing or materially reshaping a primitive (id, name, group, status, code roots or meaning). Ordinary feature work belongs in the linked docs, not in `summary`.

## Current map

<<< ./primitives.yaml
