# Oracle dumps

ITGmania's view of the [fixture pack](../stepmania/README.md), in the [oracle output format](../../../docs/design/oracle-output.md) (version 1). Corpus tests compare our importer against these files. They are committed because the songs are self-authored ([ADR-0011](../../../docs/adr/0011-monorepo-and-licence.md)). Never add dumps of real packs here.

```
tests/fixtures/oracle/
  SntFixtures/<song folder>.json     one file per song in tests/fixtures/stepmania/SntFixtures
```

They were made with ITGmania `release` at `8a3bf8884acdcb69363f7f0ea592138e398c71e4`, recorded in each file's `itgmania` field. Findings: [Experiment 0001](../../../docs/experiments/0001-oracle-theme.md).

## Regenerating

Do this after changing a fixture song or the [oracle theme](../../../tools/oracle-theme/README.md):

```sh
tools/oracle-theme/run.sh <itgmania checkout> tests/fixtures/oracle tests/fixtures/stepmania/SntFixtures
```

The [theme README](../../../tools/oracle-theme/README.md#build-itgmania) covers building ITGmania. The output is deterministic, so an unchanged song gives an unchanged file.

Don't edit these files by hand. They record what ITGmania does, including how it recovers from the malformed songs.
