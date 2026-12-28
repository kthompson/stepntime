import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { describe, it } from 'node:test'
import { analyze, checkCriteria, renderReport } from '../src/analyze.ts'
import { ResultsError, parseResults, type Results } from '../src/results.ts'

const sampleText = readFileSync(new URL('../samples/synthetic.json', import.meta.url), 'utf8')
const sample = () => parseResults(sampleText, 'synthetic.json')

/** Cells of the first data row under a `### title` table. */
function row(report: string, title: string, label: string): string[] {
  const section = report.split('### ').find((s) => s.startsWith(`${title}\n`))
  assert.ok(section, `missing table ${title}`)
  const line = section.split('\n').find((l) => l.startsWith(`| ${label} |`))
  assert.ok(line, `missing row ${label} in ${title}`)
  return line.slice(2, -2).split(' | ')
}

describe('renderReport on the synthetic sample', () => {
  const report = renderReport([sample()])

  it('produces every report table', () => {
    for (const title of ['Exit criteria', 'Environment', 'Audio clock and latency', 'Input timestamps', 'Judgment', 'Frames and GC', 'Video drift', 'Decoding', 'Dev loop (clean / incremental build, s)', 'Licence']) {
      assert.match(report, new RegExp(`^### ${title.replace(/[()/]/g, '\\$&')}$`, 'm'))
    }
  })

  it('computes the exit criteria', () => {
    assert.deepEqual(row(report, 'Exit criteria', 'b'), ['b', '✅ 0.125 ms', '❌ 1', '❌ 4/5', '✅ 12.00 ms', '✅', '✅ 3/3'])
  })

  it('computes clock, input, judgment, frame and video statistics', () => {
    assert.deepEqual(row(report, 'Audio clock and latency', 'b'), ['b', '8', '0.7', '0.250', '0.250', '50.0', '20.0', '21.5'])
    assert.deepEqual(row(report, 'Input timestamps', 'b'), ['b', 'os', '8', '0.050', '0.200', '1.000', '3.000'])
    assert.deepEqual(row(report, 'Judgment', 'b'), ['b', '10.000', '10.000', '4', '0.125', '0.375', '0.500'])
    assert.deepEqual(row(report, 'Frames and GC', 'b'), ['b', '12', '16.67', '40.00', '40.00', '25.00', '1', '2', '1.20', '2.00'])
    assert.deepEqual(row(report, 'Video drift', 'b'), ['b', '30', '3.00', '12.00', '3.00', '33.33'])
    assert.deepEqual(row(report, 'Decoding', 'b'), ['b', '✅', '✅', '✅', '✅', '❌ no Opus decoder'])
  })
})

describe('multiple results files', () => {
  it('adds one row per file, sorted, and shows missing sections as n/a', () => {
    const d: Results = { ...sample(), prototype: { ...sample().prototype, id: 'd', variant: 'stock' }, gc: null, video: null, audioClock: null, latency: null }
    const report = renderReport([d, sample()])
    const exit = report.split('### Frames and GC')[0]!
    assert.ok(exit.indexOf('| b |') < exit.indexOf('| d (stock) |'))
    assert.deepEqual(row(report, 'Video drift', 'd (stock)'), ['d (stock)', 'n/a', 'n/a', 'n/a', 'n/a', 'n/a'])
    assert.equal(row(report, 'Exit criteria', 'd (stock)')[4], '❌ n/a ms')
    assert.equal(checkCriteria(analyze(d)).videoSync, false)
  })
})

describe('parseResults', () => {
  it('rejects files that are not results v1', () => {
    const bad = JSON.stringify({ ...JSON.parse(sampleText), format: 'other', version: 2, input: { timestampSource: 'x', calibrationOffsetMs: 0, events: [{}] } })
    assert.throws(
      () => parseResults(bad, 'bad.json'),
      (error: unknown) =>
        error instanceof ResultsError &&
        error.problems.some((p) => p.startsWith('format')) &&
        error.problems.some((p) => p.startsWith('version')) &&
        error.problems.some((p) => p.startsWith('input.timestampSource')) &&
        error.problems.some((p) => p.startsWith('input.events[0]')),
    )
  })
})
