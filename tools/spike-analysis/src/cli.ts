import { readFileSync, writeFileSync } from 'node:fs'
import { renderReport } from './analyze.ts'
import { ResultsError, parseResults } from './results.ts'

const usage = 'usage: node src/cli.ts <results.json>... [--out report.md]'

const args = process.argv.slice(2)
const outIndex = args.indexOf('--out')
const out = outIndex >= 0 ? args[outIndex + 1] : undefined
const files = args.filter((_, i) => outIndex < 0 || (i !== outIndex && i !== outIndex + 1))

if (files.length === 0 || (outIndex >= 0 && !out)) {
  console.error(usage)
  process.exit(2)
}

try {
  const report = renderReport(files.map((file) => parseResults(readFileSync(file, 'utf8'), file)))
  if (out) writeFileSync(out, report)
  else process.stdout.write(report)
} catch (error) {
  console.error(error instanceof ResultsError ? error.message : error)
  process.exit(1)
}
