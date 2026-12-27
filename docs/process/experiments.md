# Experiments

Experiments, spikes, benchmarks and corpus/oracle test runs are **delegated**: each runs in its own sub-agent or child session with a written brief. The main line of work owns the plan, the ADRs and integration.

## Brief

Every experiment starts with a brief that states:

- **Question** — the decision the experiment informs (link the ADR).
- **Scope** — what to build or run, and what is out of scope. Prototype code is throwaway.
- **Measurements** — what to measure and how (tools, sample sizes, hardware).
- **Exit criteria** — what result would support or reject each option.
- **Time box.**

## Report

Each experiment produces a report in `docs/experiments/NNNN-short-name.md`, started from the [report template](../experiments/template) and listed in the [experiment reports](../experiments/) index. It contains:

- the brief (copied);
- environment (OS, hardware, versions);
- results: raw numbers, plus how they were obtained so they can be reproduced;
- conclusion and recommendation;
- anything surprising or unresolved.

The ADR it informs links to the report. Prototype code is not merged into the main tree; if it's worth keeping, link to a tagged branch.
