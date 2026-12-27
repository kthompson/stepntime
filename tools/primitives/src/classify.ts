import type { Primitive, PrimitivesMap } from './map.ts'

export const risks = ['composes', 'extends', 'adds'] as const
export type Risk = (typeof risks)[number]

export interface MatchedPrimitive {
  primitive: Primitive
  files: string[]
}

export interface Classification {
  matched: MatchedPrimitive[]
  unmatched: string[]
}

export function normalizePath(path: string): string {
  return path.trim().replaceAll('\\', '/').replace(/^\.\//, '')
}

/** Directory roots end with `/`; other roots match the exact file. */
export function pathMatchesRoot(file: string, root: string): boolean {
  return root.endsWith('/') ? file.startsWith(root) : file === root
}

/**
 * Longest-prefix match: each path belongs to the primitive(s) whose matching
 * code root is longest. Equal-length ties go to every tied primitive.
 */
export function classifyPaths(paths: string[], map: PrimitivesMap): Classification {
  const byId = new Map<string, MatchedPrimitive>()
  const unmatched: string[] = []

  for (const rawPath of paths) {
    const file = normalizePath(rawPath)
    if (!file || file.endsWith('/')) continue

    let best = -1
    let winners: Primitive[] = []
    for (const primitive of map.primitives) {
      for (const root of primitive.code) {
        if (!pathMatchesRoot(file, root)) continue
        if (root.length > best) {
          best = root.length
          winners = [primitive]
        } else if (root.length === best && !winners.includes(primitive)) {
          winners.push(primitive)
        }
      }
    }

    if (winners.length === 0) {
      unmatched.push(file)
      continue
    }
    for (const primitive of winners) {
      const entry = byId.get(primitive.id) ?? { primitive, files: [] }
      entry.files.push(file)
      byId.set(primitive.id, entry)
    }
  }

  const matched = [...byId.values()].sort((a, b) => a.primitive.id.localeCompare(b.primitive.id))
  return { matched, unmatched }
}

export interface MapDiff {
  added: string[]
  removed: string[]
  reshaped: string[]
}

/** Compares primitive ids and shapes (everything except `summary`) between two maps. */
export function diffMaps(base: PrimitivesMap | null, head: PrimitivesMap): MapDiff {
  const shape = (p: Primitive) => JSON.stringify([p.group, p.name, p.status, [...p.code].sort(), [...p.docs].sort()])
  const baseById = new Map((base?.primitives ?? []).map((p) => [p.id, p]))
  const headIds = new Set(head.primitives.map((p) => p.id))
  const added: string[] = []
  const reshaped: string[] = []
  for (const primitive of head.primitives) {
    const before = baseById.get(primitive.id)
    if (!before) added.push(primitive.id)
    else if (shape(before) !== shape(primitive)) reshaped.push(primitive.id)
  }
  const removed = [...baseById.keys()].filter((id) => !headIds.has(id))
  return { added, removed, reshaped }
}

/** Reads the checked risk boxes from the PR template's Primitives section. */
export function parseDeclaredRisk(body: string): Risk | null {
  let declared: Risk | null = null
  for (const match of body.matchAll(/^\s*[-*]\s*\[[xX]\]\s*`?(composes|extends|adds)\b/gm)) {
    const risk = match[1] as Risk
    if (declared === null || riskRank(risk) > riskRank(declared)) declared = risk
  }
  return declared
}

export function riskRank(risk: Risk): number {
  return risks.indexOf(risk)
}

const testPattern = /(^|\/)(tests?|fixtures|__tests__)\/|\.(test|spec)\.[^/]+$/

export function isTestFile(file: string): boolean {
  return testPattern.test(file)
}

export interface Assessment {
  risk: Risk
  detected: Risk
  declared: Risk | null
  errors: string[]
  warnings: string[]
}

/**
 * Detected risk: `adds` when the map gains primitives; `extends` when a
 * primitive's non-test files change or a primitive is reshaped/removed;
 * otherwise `composes`. A declared risk wins unless the map proves `adds`.
 */
export function assessRisk(classification: Classification, diff: MapDiff, declared: Risk | null): Assessment {
  const errors: string[] = []
  const warnings: string[] = []

  let detected: Risk = 'composes'
  if (diff.added.length > 0) detected = 'adds'
  else if (
    diff.removed.length > 0 ||
    diff.reshaped.length > 0 ||
    classification.matched.some((entry) => entry.files.some((file) => !isTestFile(file)))
  ) {
    detected = 'extends'
  }

  let risk = declared ?? detected
  if (diff.added.length > 0 && risk !== 'adds') {
    warnings.push(`Declared \`${risk}\`, but the map adds ${diff.added.map((id) => `\`${id}\``).join(', ')}; using \`adds\`.`)
    risk = 'adds'
  }
  if (risk === 'adds' && diff.added.length === 0) {
    errors.push('Risk is `adds` but `primitives.yaml` gains no primitive. Add the new primitive to the map in this PR.')
  }
  if (declared === null) warnings.push('No risk checked in the PR body; using the detected risk.')
  else if (riskRank(declared) < riskRank(detected)) {
    warnings.push(`Declared \`${declared}\` is lower than detected \`${detected}\`; reviewer please confirm.`)
  }
  if (classification.unmatched.length > 0) {
    warnings.push(
      `${classification.unmatched.length} file(s) match no primitive. If they introduce a new primitive, add it to the map and use \`adds\`.`,
    )
  }
  return { risk, detected, declared, errors, warnings }
}

export const commentMarker = '<!-- stepntime-primitives -->'

const riskMeaning: Record<Risk, string> = {
  composes: 'wires existing primitives without changing them',
  extends: "changes a primitive's behavior, shape, or contract",
  adds: 'introduces a new primitive',
}

export function renderMarkdown(classification: Classification, diff: MapDiff, assessment: Assessment): string {
  const lines = [
    commentMarker,
    '### Primitives',
    '',
    `**Risk: \`${assessment.risk}\`** — ${riskMeaning[assessment.risk]}.`,
    `Detected: \`${assessment.detected}\` · Declared: ${assessment.declared ? `\`${assessment.declared}\`` : '_none_'}`,
    '',
  ]

  if (classification.matched.length > 0) {
    lines.push('| Primitive | Group | Status | Files |', '|---|---|---|---|')
    for (const { primitive, files } of classification.matched) {
      const shown = files.slice(0, 5).map((file) => `\`${file}\``).join('<br>')
      const more = files.length > 5 ? `<br>… +${files.length - 5} more` : ''
      lines.push(`| \`${primitive.id}\` ${primitive.name} | ${primitive.group} | ${primitive.status} | ${shown}${more} |`)
    }
    lines.push('')
  } else {
    lines.push('_No changed files map to a primitive._', '')
  }

  const mapChanges = [
    ['Added', diff.added],
    ['Reshaped', diff.reshaped],
    ['Removed', diff.removed],
  ] as const
  if (mapChanges.some(([, ids]) => ids.length > 0)) {
    lines.push('**Map changes:**')
    for (const [label, ids] of mapChanges) {
      if (ids.length > 0) lines.push(`- ${label}: ${ids.map((id) => `\`${id}\``).join(', ')}`)
    }
    lines.push('')
  }

  for (const error of assessment.errors) lines.push(`> [!CAUTION]\n> ${error}`, '')
  for (const warning of assessment.warnings) lines.push(`> [!NOTE]\n> ${warning}`, '')

  if (classification.unmatched.length > 0) {
    lines.push('<details><summary>Unmatched files</summary>', '')
    for (const file of classification.unmatched.slice(0, 30)) lines.push(`- \`${file}\``)
    if (classification.unmatched.length > 30) lines.push(`- … +${classification.unmatched.length - 30} more`)
    lines.push('', '</details>', '')
  }

  lines.push('<sub>Map: `docs/contributing/architecture/primitives.yaml` · updated on every push.</sub>')
  return `${lines.join('\n')}\n`
}
