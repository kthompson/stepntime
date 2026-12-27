import { existsSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { parse } from 'yaml'

export const repoRoot = resolve(import.meta.dirname, '../../..')
export const mapRelativePath = 'docs/contributing/architecture/primitives.yaml'
export const defaultMapPath = resolve(repoRoot, mapRelativePath)

export type PrimitiveStatus = 'planned' | 'active'

export interface Group {
  id: string
  name: string
}

export interface Primitive {
  id: string
  group: string
  name: string
  status: PrimitiveStatus
  summary: string
  code: string[]
  docs: string[]
}

export interface PrimitivesMap {
  version: number
  groups: Group[]
  primitives: Primitive[]
}

export class MapError extends Error {
  readonly problems: string[]
  constructor(problems: string[]) {
    super(`invalid primitives map:\n${problems.map((p) => `  - ${p}`).join('\n')}`)
    this.problems = problems
  }
}

const idPattern = /^[a-z0-9]+(-[a-z0-9]+)*$/
const statuses: readonly string[] = ['planned', 'active']

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function stringList(value: unknown, where: string, problems: string[]): string[] {
  if (!Array.isArray(value) || value.some((item) => typeof item !== 'string' || !item)) {
    problems.push(`${where} must be a list of non-empty strings`)
    return []
  }
  return value as string[]
}

/** Parses and structurally validates the map. Throws MapError on any problem. */
export function parsePrimitivesMap(text: string): PrimitivesMap {
  const problems: string[] = []
  const raw: unknown = parse(text)
  if (!isRecord(raw)) throw new MapError(['top level must be a map'])

  if (raw.version !== 1) problems.push('version must be 1')

  const groups: Group[] = []
  if (!Array.isArray(raw.groups)) problems.push('groups must be a list')
  for (const [index, entry] of (Array.isArray(raw.groups) ? raw.groups : []).entries()) {
    if (!isRecord(entry) || typeof entry.id !== 'string' || typeof entry.name !== 'string') {
      problems.push(`groups[${index}] needs string id and name`)
      continue
    }
    if (groups.some((group) => group.id === entry.id)) problems.push(`duplicate group id ${entry.id}`)
    groups.push({ id: entry.id, name: entry.name })
  }

  const primitives: Primitive[] = []
  if (!Array.isArray(raw.primitives)) problems.push('primitives must be a list')
  for (const [index, entry] of (Array.isArray(raw.primitives) ? raw.primitives : []).entries()) {
    if (!isRecord(entry) || typeof entry.id !== 'string') {
      problems.push(`primitives[${index}] needs a string id`)
      continue
    }
    const where = `primitive ${entry.id}`
    if (!idPattern.test(entry.id)) problems.push(`${where}: id must be kebab-case`)
    if (primitives.some((primitive) => primitive.id === entry.id)) problems.push(`duplicate primitive id ${entry.id}`)
    for (const key of ['group', 'name', 'summary'] as const) {
      if (typeof entry[key] !== 'string' || !entry[key]) problems.push(`${where}: ${key} must be a non-empty string`)
    }
    if (typeof entry.group === 'string' && !groups.some((group) => group.id === entry.group)) {
      problems.push(`${where}: unknown group ${entry.group}`)
    }
    if (typeof entry.status !== 'string' || !statuses.includes(entry.status)) {
      problems.push(`${where}: status must be one of ${statuses.join(', ')}`)
    }
    const code = stringList(entry.code, `${where}: code`, problems)
    const docs = stringList(entry.docs, `${where}: docs`, problems)
    if (code.length === 0) problems.push(`${where}: needs at least one code root`)
    for (const path of [...code, ...docs]) {
      if (path.startsWith('/') || path.startsWith('./') || path.includes('\\') || path.split('/').includes('..')) {
        problems.push(`${where}: path ${path} must be repo-relative with / separators`)
      }
    }
    primitives.push({
      id: entry.id,
      group: String(entry.group ?? ''),
      name: String(entry.name ?? ''),
      status: (entry.status as PrimitiveStatus) ?? 'planned',
      summary: String(entry.summary ?? ''),
      code,
      docs,
    })
  }

  const allowedKeys = new Set(['version', 'groups', 'primitives'])
  for (const key of Object.keys(raw)) {
    if (!allowedKeys.has(key)) problems.push(`unknown top-level key ${key}`)
  }

  if (problems.length > 0) throw new MapError(problems)
  return { version: 1, groups, primitives }
}

export function loadPrimitivesMap(mapPath: string = defaultMapPath): PrimitivesMap {
  return parsePrimitivesMap(readFileSync(mapPath, 'utf8'))
}

/**
 * Every `docs` path must be an existing file. Code roots of `active`
 * primitives must exist; `planned` primitives may point at future directories.
 */
export function checkMapPaths(map: PrimitivesMap, root: string = repoRoot): string[] {
  const problems: string[] = []
  for (const primitive of map.primitives) {
    for (const doc of primitive.docs) {
      if (!existsSync(resolve(root, doc))) problems.push(`primitive ${primitive.id}: docs path ${doc} does not exist`)
    }
    if (primitive.status !== 'active') continue
    for (const code of primitive.code) {
      if (!existsSync(resolve(root, code))) {
        problems.push(`primitive ${primitive.id}: active code root ${code} does not exist (mark it planned?)`)
      }
    }
  }
  return problems
}
