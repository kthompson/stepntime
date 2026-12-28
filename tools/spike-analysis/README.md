# Spike analysis

Turns M1 stack spike results files into the Markdown tables for the [spike report](../../docs/experiments/0002-stack-spike.md). The results file format and the definition of each number are in the [harness spec](../../docs/experiments/0002-stack-spike-harness.md).

```sh
pnpm install
pnpm report samples/synthetic.json              # print the tables
pnpm report results-*.json --out report.md      # one row per results file
pnpm check                                      # typecheck and tests
```

`samples/synthetic.json` is a made-up results file for the tests; its numbers come from no real run.
