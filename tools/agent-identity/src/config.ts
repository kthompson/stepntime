import { homedir } from 'node:os'
import { join } from 'node:path'

export const repo = { owner: 'kthompson', name: 'stepntime' } as const

export type Role = 'author' | 'reviewer'

/**
 * `user` identities are machine accounts with a personal access token.
 * `app` identities are GitHub Apps; the helper mints a short-lived
 * installation token from the app's private key.
 */
export interface Identity {
  name: string
  kind: 'user' | 'app'
  role: Role
  /** GitHub login for a user, or the app's slug (it acts as `<slug>[bot]`). */
  login: string
  displayName: string
  focus: string
}

// Edit `login` here if you register a different account or app name.
export const identities: readonly Identity[] = [
  { name: 'cora', kind: 'user', role: 'author', login: 'stepntime-cora', displayName: 'Cora', focus: 'coding' },
  { name: 'sarah', kind: 'app', role: 'reviewer', login: 'stepntime-sarah', displayName: 'Sarah', focus: 'security review' },
  { name: 'alex', kind: 'app', role: 'reviewer', login: 'stepntime-alex', displayName: 'Alex', focus: 'architecture review' },
]

/** Installation token permissions requested for app identities, by role. */
export const appPermissions: Record<Role, Record<string, 'read' | 'write'>> = {
  author: { contents: 'write', pull_requests: 'write', issues: 'write', metadata: 'read' },
  reviewer: { pull_requests: 'write', issues: 'write', contents: 'read', metadata: 'read' },
}

export function findIdentity(name: string): Identity | undefined {
  return identities.find((identity) => identity.name === name)
}

export function configDir(env: NodeJS.ProcessEnv = process.env): string {
  if (env.STEPNTIME_CONFIG_DIR) return env.STEPNTIME_CONFIG_DIR
  return join(env.XDG_CONFIG_HOME || join(homedir(), '.config'), 'stepntime')
}

export interface IdentityFiles {
  /** user: the personal access token. */
  token: string
  /** app: the numeric App ID (not secret). */
  appId: string
  /** app: the app's private key (.pem). */
  privateKey: string
  /** app: the most recently minted installation token (expires after an hour). */
  installationToken: string
}

export function identityFiles(identity: Identity, dir: string = configDir()): IdentityFiles {
  return {
    token: join(dir, `${identity.name}-token`),
    appId: join(dir, `${identity.name}-app-id`),
    privateKey: join(dir, `${identity.name}-key.pem`),
    installationToken: join(dir, 'run', `${identity.name}-token`),
  }
}
