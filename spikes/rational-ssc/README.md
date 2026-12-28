# Spike: Rational + SSC tokenizer in C# and Rust

Throwaway code for [#18](https://github.com/kthompson/stepntime/issues/18), part of the [M1 stack spike](../../docs/experiments/0002-stack-spike.md). It lives only on the `spike/rational-ssc` branch.

Both ports implement the same thing:

- `Rational`: reduced 64-bit beat (ADR-0006) with checked arithmetic, comparison, `FromRow`, exact decimal parsing, and parsing and formatting of the chart format's `"W"` / `"W+N/D"` form.
- MSD tokenizer for `.sm` / `.ssc`: `#TAG:param:...;` over raw bytes, with StepMania's `MsdFile` recovery rules (comments, escapes, missing `;`, stray text, BOM, CRLF).

## Shared cases

`cases/*.json` is the single source of test cases. Both test suites load these files at run time:

- `rational.json`: parse (incl. error kinds `syntax`, `range`, `not_reduced`, `overflow`), format, construct, arithmetic, compare, `from_row`, decimal.
- `tokenize.json`: tokenizer edge cases. `input_hex` / `params_hex` carry non-UTF-8 bytes.
- `fixtures.json`: every song in `tests/fixtures/stepmania` (#11): a `NAME@line/params[!]` summary per tag, an FNV-1a digest of every name and param byte, and value checks for the Shift-JIS (07), Latin-1 (08) and malformed (09–11) songs taken independently from the raw bytes. Regenerate the summaries with `bench dump` from either port; both print identical output.

## Run

```sh
cd csharp && dotnet test Chart.Tests && dotnet run -c Release --project Bench
cd rust && cargo test && cargo run --release --bin bench
```
