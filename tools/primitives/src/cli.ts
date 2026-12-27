#!/usr/bin/env node
/**
 * Usage:
 *   node src/cli.ts check
 *   node src/cli.ts classify [--base <ref>] [--head <ref>] [--body-file <file>]
 *                            [--json <out>] [--markdown <out>]
 *   git diff --name-only main...HEAD | node src/cli.ts classify --stdin
 *
 * classify compares the map at <base> with the working tree's map, so run it
 * with <head> checked out. Exits 1 if the map is invalid or the risk is
 * inconsistent with the map (outputs are still written).
 */
import { execFileSync } from 'node:child_process'
import { readFileSync, writeFileSync } from 'node:fs'
import { parseArgs } from 'node:util'
import { assessRisk, classifyPaths, diffMaps, parseDeclaredRisk, renderMarkdown } from './classify.ts'
import { MapError, checkMapPaths, loadPrimitivesMap, mapRelativePath, parsePrimitivesMap, repoRoot } from './map.ts'
import type { PrimitivesMap } from './map.ts'

function git(args: string[]): string {
  return execFileSync('git', args, { cwd: repoRoot, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] })
}

function loadBaseMap(base: string): PrimitivesMap | null {
  let text: string
  try {
    text = git(['show', `${base}:${mapRelativePath}`])
  } catch {
    return null
  }
  try {
    return parsePrimitivesMap(text)
  } catch {
    return null
  }
}

function fail(message: string): never {
  console.error(message)
  process.exit(1)
}

function loadHeadMap(): PrimitivesMap {
  try {
    const map = loadPrimitivesMap()
    const problems = checkMapPaths(map)
    if (problems.length > 0) throw new MapError(problems)
    return map
  } catch (error) {
    fail(error instanceof Error ? error.message : String(error))
  }
}

const [command, ...rest] = process.argv.slice(2)

if (command === 'check') {
  const map = loadHeadMap()
  console.log(`${mapRelativePath}: ${map.primitives.length} primitives in ${map.groups.length} groups, OK`)
} else if (command === 'classify') {
  const { values } = parseArgs({
    args: rest,
    options: {
      base: { type: 'string', default: 'main' },
      head: { type: 'string', default: 'HEAD' },
      stdin: { type: 'boolean', default: false },
      'body-file': { type: 'string' },
      json: { type: 'string' },
      markdown: { type: 'string' },
    },
  })

  const map = loadHeadMap()
  const paths = values.stdin
    ? readFileSync(0, 'utf8').split(/\r?\n/)
    : git(['diff', '--name-only', '--no-renames', `${values.base}...${values.head}`]).split(/\r?\n/)
  const changed = paths.map((path) => path.trim()).filter(Boolean)

  const classification = classifyPaths(changed, map)
  const diff = diffMaps(loadBaseMap(values.base), map)
  const declared = values['body-file'] ? parseDeclaredRisk(readFileSync(values['body-file'], 'utf8')) : null
  const assessment = assessRisk(classification, diff, declared)
  const markdown = renderMarkdown(classification, diff, assessment)

  if (values.markdown) writeFileSync(values.markdown, markdown)
  if (values.json) {
    const json = {
      risk: assessment.risk,
      label: `primitive:${assessment.risk}`,
      detected: assessment.detected,
      declared: assessment.declared,
      errors: assessment.errors,
      warnings: assessment.warnings,
      mapChanges: diff,
      matched: classification.matched.map(({ primitive, files }) => ({ id: primitive.id, group: primitive.group, files })),
      unmatched: classification.unmatched,
    }
    writeFileSync(values.json, `${JSON.stringify(json, null, 2)}\n`)
  }
  if (!values.markdown) process.stdout.write(markdown)
  else console.log(`risk: ${assessment.risk} (${classification.matched.map((m) => m.primitive.id).join(', ') || 'no primitives'})`)

  if (assessment.errors.length > 0) fail(assessment.errors.join('\n'))
} else {
  fail('usage: cli.ts check | classify [--base ref] [--head ref] [--stdin] [--body-file f] [--json f] [--markdown f]')
}
