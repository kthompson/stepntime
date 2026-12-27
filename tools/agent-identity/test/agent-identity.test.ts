import assert from 'node:assert/strict'
import { execFileSync, spawnSync } from 'node:child_process'
import { createVerify, generateKeyPairSync } from 'node:crypto'
import { chmodSync, mkdtempSync, readFileSync, statSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { describe, it } from 'node:test'
import { findIdentity, identityFiles } from '../src/config.ts'
import type { Identity } from '../src/config.ts'
import { credentialResponse, parseCredentialRequest } from '../src/credential.ts'
import { appJwt } from '../src/github.ts'
import type { Api, ApiResponse } from '../src/github.ts'
import { checkIdentity, parseExpiry, resolveSession } from '../src/identity.ts'
import type { Deps } from '../src/identity.ts'
import { readSecretFile } from '../src/secrets.ts'
import { failClosedEnv, renderSh, sessionEnv, shQuote } from '../src/shell.ts'

const coraToken = 'ghp_testCoraTokenValue0123456789'
const now = Date.parse('2027-01-01T00:00:00Z')
const cora = findIdentity('cora') as Identity
const sarah = findIdentity('sarah') as Identity

function tempDir(): string {
  return mkdtempSync(join(tmpdir(), 'agent-identity-'))
}

function writeSecret(path: string, value: string, mode = 0o600): void {
  writeFileSync(path, value)
  chmodSync(path, mode)
}

function response(status: number, body: unknown, headers: Record<string, string> = {}): ApiResponse {
  return { status, body, headers: new Headers(headers) }
}

function fakeApi(routes: Record<string, (auth: string, body: unknown) => ApiResponse>): Api {
  return async (path, { auth, method = 'GET', body }) => {
    const route = routes[`${method} ${path}`]
    return route ? route(auth, body) : response(404, { message: 'Not Found' })
  }
}

function userRoutes(overrides: { login?: string; push?: boolean; scopes?: string; expiry?: string | null } = {}) {
  const authed = (auth: string) => auth === coraToken
  const expiry = overrides.expiry === undefined ? '2027-03-26 18:00:00 -0800' : overrides.expiry
  return fakeApi({
    'GET /user': (auth) =>
      authed(auth) ? response(200, { login: overrides.login ?? 'stepntime-cora', id: 4242 }) : response(401, { message: 'Bad credentials' }),
    'GET /repos/kthompson/stepntime': (auth) =>
      authed(auth)
        ? response(
            200,
            { permissions: { push: overrides.push ?? true } },
            { 'x-oauth-scopes': overrides.scopes ?? 'public_repo', ...(expiry === null ? {} : { 'github-authentication-token-expiration': expiry }) },
          )
        : response(401, { message: 'Bad credentials' }),
  })
}

function userDeps(dir: string, api: Api): Deps {
  writeSecret(identityFiles(cora, dir).token, `${coraToken}\n`)
  return { api, dir, now: () => now }
}

describe('readSecretFile', () => {
  it('reads a single-line token with mode 600', () => {
    const path = join(tempDir(), 'token')
    writeSecret(path, `${coraToken}\n`)
    assert.deepEqual(readSecretFile(path), { ok: true, value: coraToken })
  })

  it('reports missing, loose permissions, empty and malformed files without their contents', () => {
    const dir = tempDir()
    assert.match((readSecretFile(join(dir, 'nope')) as { problem: string }).problem, /is missing/)

    const loose = join(dir, 'loose')
    writeSecret(loose, coraToken, 0o644)
    const looseResult = readSecretFile(loose) as { ok: false; problem: string }
    assert.match(looseResult.problem, /mode 644; run: chmod 600/)

    const empty = join(dir, 'empty')
    writeSecret(empty, '\n')
    assert.match((readSecretFile(empty) as { problem: string }).problem, /is empty/)

    const twoLines = join(dir, 'two')
    writeSecret(twoLines, `${coraToken}\nsecond-secret-line\n`)
    const twoResult = readSecretFile(twoLines) as { ok: false; problem: string }
    assert.match(twoResult.problem, /only the value, on one line/)
    for (const problem of [looseResult.problem, twoResult.problem]) {
      assert.ok(!problem.includes(coraToken) && !problem.includes('second-secret-line'))
    }
  })

  it('validates App IDs and PEM keys', () => {
    const dir = tempDir()
    const id = join(dir, 'id')
    writeSecret(id, 'abc', 0o644)
    assert.match((readSecretFile(id, 'id') as { problem: string }).problem, /numeric App ID/)
    writeSecret(id, '123\n', 0o644)
    assert.deepEqual(readSecretFile(id, 'id'), { ok: true, value: '123' })
    const pem = join(dir, 'key.pem')
    writeSecret(pem, 'not a key')
    assert.match((readSecretFile(pem, 'pem') as { problem: string }).problem, /not a PEM private key/)
  })
})

describe('check (user identity)', () => {
  it('passes for the expected account with write access and public_repo only', async () => {
    const lines = await checkIdentity(cora, userDeps(tempDir(), userRoutes()))
    assert.deepEqual(
      lines.map((line) => line.status),
      ['OK', 'OK', 'OK', 'OK', 'OK'],
    )
    assert.match(lines[0]!.message, /authenticates as stepntime-cora/)
    assert.match(lines[3]!.message, /expires 2027-03-27/)
    assert.match(lines[4]!.message, /Cora <4242\+stepntime-cora@users\.noreply\.github\.com>/)
    assert.ok(lines.every((line) => !line.message.includes(coraToken)))
  })

  it('fails when the token belongs to someone else', async () => {
    const lines = await checkIdentity(cora, userDeps(tempDir(), userRoutes({ login: 'kthompson' })))
    assert.deepEqual(lines, [{ status: 'FAIL', message: 'cora: token belongs to kthompson, expected stepntime-cora' }])
  })

  it('fails without write access and warns about broad scopes and expiry', async () => {
    const api = userRoutes({ push: false, scopes: 'repo, workflow', expiry: '2027-01-05 00:00:00 UTC' })
    const lines = await checkIdentity(cora, userDeps(tempDir(), api))
    assert.deepEqual(
      lines.map((line) => line.status),
      ['OK', 'FAIL', 'WARN', 'WARN', 'WARN', 'OK'],
    )
    assert.match(lines[2]!.message, /workflow scope/)
    assert.match(lines[3]!.message, /beyond public_repo: repo/)
    assert.match(lines[4]!.message, /expires in 4 days/)
  })

  it('fails on a missing token file without calling the API', async () => {
    const api: Api = async () => assert.fail('API called')
    const lines = await checkIdentity(cora, { api, dir: tempDir(), now: () => now })
    assert.equal(lines[0]!.status, 'FAIL')
    assert.match(lines[0]!.message, /cora-token is missing/)
  })
})

describe('parseExpiry', () => {
  it('parses GitHub expiry headers', () => {
    assert.equal(parseExpiry('2027-03-26 18:00:00 -0800')?.toISOString(), '2027-03-27T02:00:00.000Z')
    assert.equal(parseExpiry('2027-03-26 18:00:00 UTC')?.toISOString(), '2027-03-26T18:00:00.000Z')
    assert.equal(parseExpiry('soon'), null)
  })
})

describe('app identities', () => {
  const { privateKey, publicKey } = generateKeyPairSync('rsa', { modulusLength: 2048 })
  const pem = privateKey.export({ type: 'pkcs8', format: 'pem' }).toString()

  it('signs a verifiable RS256 app JWT', () => {
    const jwt = appJwt('123', pem, 1_000_000)
    const [header, payload, signature] = jwt.split('.') as [string, string, string]
    assert.deepEqual(JSON.parse(Buffer.from(header, 'base64url').toString()), { alg: 'RS256', typ: 'JWT' })
    assert.deepEqual(JSON.parse(Buffer.from(payload, 'base64url').toString()), { iat: 999_940, exp: 1_000_540, iss: '123' })
    const verifier = createVerify('RSA-SHA256')
    verifier.update(`${header}.${payload}`)
    assert.ok(verifier.verify(publicKey, Buffer.from(signature, 'base64url')))
  })

  it('mints a repo-scoped reviewer token and saves it with mode 600', async () => {
    const dir = tempDir()
    const files = identityFiles(sarah, dir)
    writeSecret(files.appId, '123\n', 0o644)
    writeSecret(files.privateKey, pem)
    let requested: unknown
    const api = fakeApi({
      'GET /app': () => response(200, { slug: 'stepntime-sarah' }),
      'GET /repos/kthompson/stepntime/installation': () => response(200, { id: 77 }),
      'POST /app/installations/77/access_tokens': (_auth, body) => {
        requested = body
        return response(201, { token: 'ghs_installationToken', expires_at: '2027-01-01T01:00:00Z' })
      },
      'GET /users/stepntime-sarah%5Bbot%5D': (auth) =>
        auth === 'ghs_installationToken' ? response(200, { login: 'stepntime-sarah[bot]', id: 99 }) : response(401, {}),
    })
    const session = await resolveSession(sarah, { api, dir, now: () => now })
    assert.ok(session.ok)
    assert.equal(session.value.login, 'stepntime-sarah[bot]')
    assert.equal(session.value.tokenFile, files.installationToken)
    assert.deepEqual(requested, {
      repositories: ['stepntime'],
      permissions: { pull_requests: 'write', issues: 'write', contents: 'read', metadata: 'read' },
    })
    assert.equal(readFileSync(files.installationToken, 'utf8'), 'ghs_installationToken\n')
    assert.equal(statSync(files.installationToken).mode & 0o777, 0o600)
  })

  it('fails when the App ID belongs to a different app', async () => {
    const dir = tempDir()
    const files = identityFiles(sarah, dir)
    writeSecret(files.appId, '123')
    writeSecret(files.privateKey, pem)
    const api = fakeApi({ 'GET /app': () => response(200, { slug: 'stepntime-alex' }) })
    const lines = await checkIdentity(sarah, { api, dir, now: () => now })
    assert.deepEqual(lines, [{ status: 'FAIL', message: 'sarah: App ID 123 is stepntime-alex, expected stepntime-sarah' }])
  })
})

describe('credential helper', () => {
  it('answers only HTTPS github.com requests', () => {
    const request = parseCredentialRequest('protocol=https\nhost=github.com\npath=kthompson/stepntime.git\n\n')
    assert.equal(credentialResponse(request, { username: 'stepntime-cora', token: 't' }), 'username=stepntime-cora\npassword=t\n')
    assert.equal(credentialResponse(request, null), 'quit=1\n')
    assert.equal(credentialResponse(parseCredentialRequest('protocol=https\nhost=example.com\n'), { username: 'u', token: 't' }), '')
  })
})

describe('shell environment', () => {
  function evalInSh(script: string, after: string, env: Record<string, string> = {}) {
    return spawnSync('sh', ['-c', `eval "$SCRIPT"; status=$?; ${after}; exit $status`], {
      encoding: 'utf8',
      env: { PATH: process.env.PATH ?? '', HOME: tempDir(), SCRIPT: script, ...env },
    })
  }

  it('quotes arbitrary strings for sh', () => {
    const value = `it's "quoted" $HOME \`x\``
    assert.equal(execFileSync('sh', ['-c', `printf %s ${shQuote(value)}`], { encoding: 'utf8' }), value)
  })

  it('sets gh and git to the author identity and replaces earlier credential helpers', () => {
    const dir = tempDir()
    const tokenFile = join(dir, 'cora-token')
    writeSecret(tokenFile, `${coraToken}\n`)
    const helper = `!f() { echo "username=it's ours"; echo password=p; }; f`
    const entries = sessionEnv(
      { identity: cora, login: 'stepntime-cora', tokenFile, gitName: 'Cora', gitEmail: '4242+stepntime-cora@users.noreply.github.com' },
      { existingParameters: `'credential.https://github.com.helper=copilot'`, credentialHelper: helper },
    )
    const script = renderSh(entries)
    assert.ok(!script.includes(coraToken), 'token must not be inlined')
    const result = evalInSh(
      script,
      [
        'printf "%s\\n" "$GH_TOKEN"',
        'git var GIT_AUTHOR_IDENT | cut -d" " -f1-2',
        'git var GIT_COMMITTER_IDENT | cut -d" " -f1-2',
        'git config --get-all credential.https://github.com.helper | tail -n 1',
        "printf 'protocol=https\\nhost=github.com\\n\\n' | git credential fill | head -n 3 | tail -n 1",
      ].join('; '),
      { GIT_CONFIG_COUNT: '1', GIT_CONFIG_KEY_0: 'credential.helper', GIT_CONFIG_VALUE_0: '!echo username=global' },
    )
    assert.equal(result.status, 0, result.stderr)
    assert.deepEqual(result.stdout.trim().split('\n'), [
      coraToken,
      'Cora <4242+stepntime-cora@users.noreply.github.com>',
      'Cora <4242+stepntime-cora@users.noreply.github.com>',
      helper,
      "username=it's ours",
    ])
  })

  it('fails closed: eval exits non-zero, gh gets a dead token and git refuses credentials', () => {
    const script = renderSh(failClosedEnv(undefined), 'cora: token rejected')
    const result = evalInSh(
      script,
      [
        'printf "%s\\n" "$GH_TOKEN" "$GITHUB_TOKEN"',
        "printf 'protocol=https\\nhost=github.com\\n\\n' | git credential fill >/dev/null 2>&1; echo fill=$?",
      ].join('; '),
      { GH_TOKEN: 'kevins-token' },
    )
    assert.equal(result.status, 1)
    assert.match(result.stderr, /agent-identity: cora: token rejected/)
    assert.deepEqual(result.stdout.trim().split('\n'), ['agent-identity-unavailable', 'agent-identity-unavailable', 'fill=128'])
  })

  it('keeps reviewers from pushing', () => {
    const entries = sessionEnv(
      { identity: sarah, login: 'stepntime-sarah[bot]', tokenFile: '/nonexistent', gitName: 'Sarah', gitEmail: 'x' },
      { existingParameters: undefined, credentialHelper: '!unused' },
    )
    assert.ok(!entries.some(([name]) => name.startsWith('GIT_AUTHOR')))
    const result = evalInSh(renderSh(entries), 'git config --get-all credential.https://github.com.helper | tail -n 1; printf "%s\\n" "$GH_TOKEN"')
    assert.deepEqual(result.stdout.trim().split('\n'), ['!f() { echo quit=1; }; f', 'agent-identity-unavailable'])
  })
})
