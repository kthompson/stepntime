import assert from 'node:assert/strict'
import { describe, it } from 'node:test'
import { assessRisk, classifyPaths, diffMaps, parseDeclaredRisk } from '../src/classify.ts'
import { MapError, checkMapPaths, loadPrimitivesMap, parsePrimitivesMap } from '../src/map.ts'

const yaml = `
version: 1
groups:
  - id: core
    name: Core
primitives:
  - id: timing
    group: core
    name: Timing
    status: planned
    summary: Timing engine.
    code:
      - core/
      - core/timing/
    docs: []
  - id: rational
    group: core
    name: Rational
    status: planned
    summary: Rationals.
    code:
      - core/rational/
      - README.md
    docs: []
`
const map = parsePrimitivesMap(yaml)

describe('parsePrimitivesMap', () => {
  it('rejects unknown groups, duplicate ids and bad statuses', () => {
    const bad = yaml.replace('group: core\n    name: Rational', 'group: nope\n    name: Rational').replace('id: rational', 'id: timing').replace('status: planned', 'status: maybe')
    assert.throws(
      () => parsePrimitivesMap(bad),
      (error: unknown) =>
        error instanceof MapError &&
        error.problems.some((p) => p.includes('unknown group nope')) &&
        error.problems.some((p) => p.includes('duplicate primitive id timing')) &&
        error.problems.some((p) => p.includes('status must be')),
    )
  })

  it('accepts the repo map and its paths', () => {
    assert.deepEqual(checkMapPaths(loadPrimitivesMap()), [])
  })
})

describe('classifyPaths', () => {
  it('uses the longest matching root and reports unmatched files', () => {
    const result = classifyPaths(['core/rational/r.rs', 'core/timing/t.rs', 'core/x.rs', 'README.md', 'README.md.bak', 'other.txt'], map)
    const byId = Object.fromEntries(result.matched.map((m) => [m.primitive.id, m.files]))
    assert.deepEqual(byId, { rational: ['core/rational/r.rs', 'README.md'], timing: ['core/timing/t.rs', 'core/x.rs'] })
    assert.deepEqual(result.unmatched, ['README.md.bak', 'other.txt'])
  })
})

describe('assessRisk', () => {
  const noDiff = { added: [], removed: [], reshaped: [] }

  it('detects composes for test-only changes and extends for implementation changes', () => {
    assert.equal(assessRisk(classifyPaths(['core/tests/a.rs', 'core/timing/t.test.ts'], map), noDiff, null).detected, 'composes')
    assert.equal(assessRisk(classifyPaths(['core/timing/t.rs'], map), noDiff, null).detected, 'extends')
  })

  it('forces adds when the map gains a primitive', () => {
    const base = parsePrimitivesMap(yaml.slice(0, yaml.indexOf('  - id: rational')))
    const diff = diffMaps(base, map)
    assert.deepEqual(diff.added, ['rational'])
    const result = assessRisk(classifyPaths(['core/rational/r.rs'], map), diff, 'composes')
    assert.equal(result.risk, 'adds')
    assert.deepEqual(result.errors, [])
  })

  it('errors when adds is declared without a map change', () => {
    const result = assessRisk(classifyPaths(['core/timing/t.rs'], map), noDiff, 'adds')
    assert.equal(result.errors.length, 1)
  })

  it('treats summary-only edits as no reshape', () => {
    const edited = parsePrimitivesMap(yaml.replace('summary: Timing engine.', 'summary: Something else.'))
    assert.deepEqual(diffMaps(map, edited), noDiff)
  })
})

describe('parseDeclaredRisk', () => {
  it('reads the highest checked risk from the PR template', () => {
    const body = '## Primitives\n\n- [x] composes — wires\n- [ ] extends — changes\n- [X] adds — new\n'
    assert.equal(parseDeclaredRisk(body), 'adds')
    assert.equal(parseDeclaredRisk('- [ ] composes\n- [ ] extends'), null)
  })
})
