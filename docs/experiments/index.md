# Experiments

Reports from delegated experiments, spikes, benchmarks and corpus/oracle runs. Each one informs a decision; the ADR it informs links back to the report. See [Experiments process](../process/experiments) for how they're run.

Start a new report from the [template](./template), saved as `docs/experiments/NNNN-short-name.md`, and add it to the list below and to the sidebar in `docs/.vitepress/config.mts`.

## Reports

- [0001: Oracle theme](./0001-oracle-theme): a pure-Lua ITGmania theme dumps the oracle format headlessly. `GetRadarValues` is bound; the song cache holds no notes. Informs [ADR-0007](../adr/0007-itgmania-reference-and-lua-oracle).
- [0002: M1 stack spike](./0002-stack-spike) (planned): brief, plus its [measurement harness](./0002-stack-spike-harness).
