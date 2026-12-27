import { readSecretFile } from './secrets.ts'
import type { Session } from './identity.ts'

/** A variable value, either literal or read from a secret file when it is applied. */
export type EnvValue = { literal: string } | { file: string }
export type EnvEntry = [name: string, value: EnvValue]

/** Placeholder token that makes gh fail rather than fall back to another account. */
export const unavailableToken = 'agent-identity-unavailable'

/** Git helper that tells git to stop asking for credentials. */
export const refuseCredentials = '!f() { echo quit=1; }; f'

/** POSIX single-quoting; also the quoting git uses in GIT_CONFIG_PARAMETERS. */
export function shQuote(value: string): string {
  return `'${value.replaceAll("'", `'\\''`)}'`
}

/**
 * Appends config that replaces every github.com credential helper with
 * `helper`. GIT_CONFIG_PARAMETERS is read after all other config (including
 * GIT_CONFIG_COUNT), and an empty helper value clears earlier helpers.
 */
export function credentialParameters(existing: string | undefined, helper: string): string {
  const added = [
    'credential.helper=',
    'credential.https://github.com.helper=',
    `credential.https://github.com.helper=${helper}`,
  ].map(shQuote)
  return [existing?.trim(), ...added].filter(Boolean).join(' ')
}

function noPrompts(): EnvEntry[] {
  return [
    ['GIT_TERMINAL_PROMPT', { literal: '0' }],
    ['GIT_ASKPASS', { literal: '' }],
    ['SSH_ASKPASS', { literal: '' }],
  ]
}

export interface SessionEnvOptions {
  /** Current GIT_CONFIG_PARAMETERS, preserved ahead of ours. */
  existingParameters: string | undefined
  /** Git credential helper (with leading `!`) that serves this identity's token. */
  credentialHelper: string
}

/** Variables that make gh and git act as `session`. Tokens are referenced by file, never inlined. */
export function sessionEnv(session: Session, options: SessionEnvOptions): EnvEntry[] {
  const token: EnvValue = { file: session.tokenFile }
  const entries: EnvEntry[] = [
    ['GH_TOKEN', token],
    ['GITHUB_TOKEN', token],
    ['STEPNTIME_AGENT_IDENTITY', { literal: session.identity.name }],
  ]
  if (session.identity.role === 'author') {
    entries.push(
      ['GIT_AUTHOR_NAME', { literal: session.gitName }],
      ['GIT_AUTHOR_EMAIL', { literal: session.gitEmail }],
      ['GIT_COMMITTER_NAME', { literal: session.gitName }],
      ['GIT_COMMITTER_EMAIL', { literal: session.gitEmail }],
      ['GIT_CONFIG_PARAMETERS', { literal: credentialParameters(options.existingParameters, options.credentialHelper) }],
    )
  } else {
    // Reviewers never push.
    entries.push(['GIT_CONFIG_PARAMETERS', { literal: credentialParameters(options.existingParameters, refuseCredentials) }])
  }
  return [...entries, ...noPrompts()]
}

/** Variables that make gh and git fail instead of acting as anyone else. */
export function failClosedEnv(existingParameters: string | undefined): EnvEntry[] {
  return [
    ['GH_TOKEN', { literal: unavailableToken }],
    ['GITHUB_TOKEN', { literal: unavailableToken }],
    ['STEPNTIME_AGENT_IDENTITY', { literal: '' }],
    ['GIT_CONFIG_PARAMETERS', { literal: credentialParameters(existingParameters, refuseCredentials) }],
    ...noPrompts(),
  ]
}

/** Renders entries as POSIX shell for `eval`. A failure renders a script that exits non-zero. */
export function renderSh(entries: EnvEntry[], failure?: string): string {
  const lines: string[] = []
  for (const [name, value] of entries) {
    if ('file' in value) {
      lines.push(`${name}="$(cat -- ${shQuote(value.file)})" || ${name}=${unavailableToken}`, `export ${name}`)
    } else {
      lines.push(`export ${name}=${shQuote(value.literal)}`)
    }
  }
  if (failure !== undefined) {
    lines.push(`printf '%s\\n' ${shQuote(`agent-identity: ${failure}`)} >&2`, 'false')
  }
  return `${lines.join('\n')}\n`
}

/** Resolves entries to concrete values for a child process. */
export function resolveEnv(entries: EnvEntry[]): Record<string, string> {
  const resolved: Record<string, string> = {}
  for (const [name, value] of entries) {
    if ('file' in value) {
      const secret = readSecretFile(value.file)
      resolved[name] = secret.ok ? secret.value : unavailableToken
    } else {
      resolved[name] = value.literal
    }
  }
  return resolved
}
