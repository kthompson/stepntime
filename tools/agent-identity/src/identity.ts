import { appPermissions, identityFiles, repo } from './config.ts'
import type { Identity } from './config.ts'
import { appJwt, describeError } from './github.ts'
import type { Api } from './github.ts'
import { readSecretFile, writeSecretFile } from './secrets.ts'

export interface Deps {
  api: Api
  dir: string
  /** Current time in milliseconds. */
  now: () => number
}

export type Outcome<T> = { ok: true; value: T } | { ok: false; problem: string }

/** What a shell needs to act as an identity. Holds file paths, never tokens. */
export interface Session {
  identity: Identity
  /** Actual login, e.g. `stepntime-cora` or `stepntime-sarah[bot]`. */
  login: string
  tokenFile: string
  gitName: string
  gitEmail: string
}

const expiryWarningDays = 14
const dayMs = 24 * 60 * 60 * 1000

function noreplyEmail(id: number, login: string): string {
  return `${id}+${login}@users.noreply.github.com`
}

function sameLogin(a: string, b: string): boolean {
  return a.toLowerCase() === b.toLowerCase()
}

interface UserInfo {
  login: string
  id: number
}

function asUser(body: unknown): UserInfo | null {
  const user = body as { login?: unknown; id?: unknown } | null
  return typeof user?.login === 'string' && typeof user.id === 'number' ? { login: user.login, id: user.id } : null
}

async function userSession(identity: Identity, deps: Deps): Promise<Outcome<Session & { token: string }>> {
  const tokenFile = identityFiles(identity, deps.dir).token
  const secret = readSecretFile(tokenFile)
  if (!secret.ok) return secret
  const response = await deps.api('/user', { auth: secret.value })
  const user = response.status === 200 ? asUser(response.body) : null
  if (!user) return { ok: false, problem: `${identity.name}: token rejected (${describeError(response)})` }
  if (!sameLogin(user.login, identity.login)) {
    return { ok: false, problem: `${identity.name}: token belongs to ${user.login}, expected ${identity.login}` }
  }
  return {
    ok: true,
    value: {
      identity,
      login: user.login,
      tokenFile,
      gitName: identity.displayName,
      gitEmail: noreplyEmail(user.id, user.login),
      token: secret.value,
    },
  }
}

export interface InstallationToken {
  token: string
  expiresAt: string
  permissions: Record<string, string>
}

/** Mints a repo-scoped installation token for an app identity and saves it to its run file. */
export async function mintInstallationToken(identity: Identity, deps: Deps): Promise<Outcome<InstallationToken>> {
  const files = identityFiles(identity, deps.dir)
  const appId = readSecretFile(files.appId, 'id')
  if (!appId.ok) return appId
  const key = readSecretFile(files.privateKey, 'pem')
  if (!key.ok) return key
  let jwt: string
  try {
    jwt = appJwt(appId.value, key.value, Math.floor(deps.now() / 1000))
  } catch {
    return { ok: false, problem: `${files.privateKey} could not sign a JWT; download a new private key` }
  }

  const app = await deps.api('/app', { auth: jwt })
  const slug = (app.body as { slug?: unknown } | null)?.slug
  if (app.status !== 200 || typeof slug !== 'string') {
    return { ok: false, problem: `${identity.name}: app ${appId.value} rejected its key (${describeError(app)})` }
  }
  if (!sameLogin(slug, identity.login)) {
    return { ok: false, problem: `${identity.name}: App ID ${appId.value} is ${slug}, expected ${identity.login}` }
  }

  const installation = await deps.api(`/repos/${repo.owner}/${repo.name}/installation`, { auth: jwt })
  const installationId = (installation.body as { id?: unknown } | null)?.id
  if (installation.status !== 200 || typeof installationId !== 'number') {
    return { ok: false, problem: `${identity.name}: ${slug} is not installed on ${repo.owner}/${repo.name} (${describeError(installation)})` }
  }

  const permissions = appPermissions[identity.role]
  const minted = await deps.api(`/app/installations/${installationId}/access_tokens`, {
    auth: jwt,
    method: 'POST',
    body: { repositories: [repo.name], permissions },
  })
  const body = minted.body as { token?: unknown; expires_at?: unknown; permissions?: unknown } | null
  if (minted.status !== 201 || typeof body?.token !== 'string') {
    const wanted = Object.entries(permissions).map(([name, level]) => `${name}:${level}`).join(', ')
    return { ok: false, problem: `${identity.name}: could not mint a token with ${wanted} (${describeError(minted)})` }
  }
  writeSecretFile(files.installationToken, body.token)
  return {
    ok: true,
    value: {
      token: body.token,
      expiresAt: typeof body.expires_at === 'string' ? body.expires_at : 'unknown',
      permissions: (body.permissions ?? {}) as Record<string, string>,
    },
  }
}

async function appSession(identity: Identity, deps: Deps): Promise<Outcome<Session & { token: string }>> {
  const minted = await mintInstallationToken(identity, deps)
  if (!minted.ok) return minted
  const login = `${identity.login}[bot]`
  const bot = await deps.api(`/users/${encodeURIComponent(login)}`, { auth: minted.value.token })
  const user = bot.status === 200 ? asUser(bot.body) : null
  if (!user) return { ok: false, problem: `${identity.name}: could not look up ${login} (${describeError(bot)})` }
  return {
    ok: true,
    value: {
      identity,
      login: user.login,
      tokenFile: identityFiles(identity, deps.dir).installationToken,
      gitName: identity.displayName,
      gitEmail: noreplyEmail(user.id, user.login),
      token: minted.value.token,
    },
  }
}

/** Authenticates an identity. For apps this also refreshes the installation token file. */
export async function resolveSession(identity: Identity, deps: Deps): Promise<Outcome<Session & { token: string }>> {
  return identity.kind === 'user' ? userSession(identity, deps) : appSession(identity, deps)
}

export type CheckStatus = 'OK' | 'WARN' | 'FAIL'

export interface CheckLine {
  status: CheckStatus
  message: string
}

/** Parses GitHub's `github-authentication-token-expiration` header, e.g. `2027-03-26 18:00:00 -0800`. */
export function parseExpiry(header: string): Date | null {
  const match = /^(\d{4}-\d{2}-\d{2}) (\d{2}:\d{2}:\d{2}) ?(UTC|[+-]\d{2}:?\d{2})?$/.exec(header.trim())
  if (!match) return null
  const [, date, time, zone] = match
  const offset = !zone || zone === 'UTC' ? 'Z' : zone.includes(':') ? zone : `${zone.slice(0, 3)}:${zone.slice(3)}`
  const parsed = new Date(`${date}T${time}${offset}`)
  return Number.isNaN(parsed.getTime()) ? null : parsed
}

function scopeLines(header: string | null): CheckLine[] {
  if (header === null) return [{ status: 'OK', message: 'fine-grained token' }]
  const scopes = header.split(',').map((scope) => scope.trim()).filter(Boolean)
  const lines: CheckLine[] = []
  if (scopes.includes('workflow')) {
    lines.push({ status: 'WARN', message: 'token has the workflow scope, so agent pushes can change .github/workflows' })
  }
  const extra = scopes.filter((scope) => scope !== 'public_repo' && scope !== 'workflow')
  if (extra.length > 0) lines.push({ status: 'WARN', message: `token has scopes beyond public_repo: ${extra.join(', ')}` })
  if (lines.length === 0) lines.push({ status: 'OK', message: `scopes: ${scopes.join(', ') || '(none)'}` })
  return lines
}

function expiryLine(header: string | null, now: number): CheckLine {
  if (header === null) return { status: 'WARN', message: 'token never expires; set an expiry and rotate it' }
  const expiry = parseExpiry(header)
  if (!expiry) return { status: 'WARN', message: `unrecognised token expiry: ${header}` }
  const days = Math.floor((expiry.getTime() - now) / dayMs)
  const date = expiry.toISOString().slice(0, 10)
  if (days < expiryWarningDays) return { status: 'WARN', message: `token expires in ${days} days (${date}); rotate it` }
  return { status: 'OK', message: `token expires ${date}` }
}

async function checkUser(identity: Identity, deps: Deps): Promise<CheckLine[]> {
  const session = await userSession(identity, deps)
  if (!session.ok) return [{ status: 'FAIL', message: session.problem }]
  const lines: CheckLine[] = [{ status: 'OK', message: `authenticates as ${session.value.login}` }]
  const repoResponse = await deps.api(`/repos/${repo.owner}/${repo.name}`, { auth: session.value.token })
  const canPush = (repoResponse.body as { permissions?: { push?: unknown } } | null)?.permissions?.push === true
  lines.push(
    canPush
      ? { status: 'OK', message: `has write access to ${repo.owner}/${repo.name}` }
      : { status: 'FAIL', message: `no write access to ${repo.owner}/${repo.name}; accept the collaborator invite (Write role)` },
  )
  lines.push(...scopeLines(repoResponse.headers.get('x-oauth-scopes')))
  lines.push(expiryLine(repoResponse.headers.get('github-authentication-token-expiration'), deps.now()))
  lines.push({ status: 'OK', message: `commits as ${session.value.gitName} <${session.value.gitEmail}>` })
  return lines
}

async function checkApp(identity: Identity, deps: Deps): Promise<CheckLine[]> {
  const session = await appSession(identity, deps)
  if (!session.ok) return [{ status: 'FAIL', message: session.problem }]
  const permissions = Object.entries(appPermissions[identity.role]).map(([name, level]) => `${name}:${level}`).join(', ')
  return [
    { status: 'OK', message: `acts as ${session.value.login}` },
    { status: 'OK', message: `installed on ${repo.owner}/${repo.name} with ${permissions}` },
  ]
}

export async function checkIdentity(identity: Identity, deps: Deps): Promise<CheckLine[]> {
  return identity.kind === 'user' ? checkUser(identity, deps) : checkApp(identity, deps)
}
