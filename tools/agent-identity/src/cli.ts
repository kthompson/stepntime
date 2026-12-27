#!/usr/bin/env node
/**
 * Usage (from the repo root):
 *   node tools/agent-identity/src/cli.ts check [name...]
 *   eval "$(node tools/agent-identity/src/cli.ts env <name>)"
 *   node tools/agent-identity/src/cli.ts run <name> -- <command> [args...]
 *   node tools/agent-identity/src/cli.ts list
 *
 * git calls `credential <name> get` itself once `env` or `run` has set up the
 * credential helper. No subcommand prints a token.
 */
import { spawnSync } from 'node:child_process'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { configDir, findIdentity, identities, identityFiles } from './config.ts'
import type { Identity } from './config.ts'
import { credentialResponse, parseCredentialRequest } from './credential.ts'
import { createApi } from './github.ts'
import { checkIdentity, resolveSession } from './identity.ts'
import type { Deps } from './identity.ts'
import { readSecretFile } from './secrets.ts'
import { failClosedEnv, renderSh, resolveEnv, sessionEnv, shQuote } from './shell.ts'
import type { EnvEntry } from './shell.ts'

const names = identities.map((identity) => identity.name).join('|')
const usage = `usage: cli.ts check [${names}...] | env <${names}> | run <${names}> -- <command...> | list`

function deps(): Deps {
  return { api: createApi(), dir: configDir(), now: Date.now }
}

function identityArg(name: string | undefined): Identity {
  const identity = name === undefined ? undefined : findIdentity(name)
  if (!identity) {
    console.error(name === undefined ? usage : `unknown identity "${name}"; expected one of ${names}`)
    process.exit(2)
  }
  return identity
}

async function sessionEntries(identity: Identity): Promise<{ entries: EnvEntry[]; problem?: string }> {
  const existing = process.env.GIT_CONFIG_PARAMETERS
  let session
  try {
    session = await resolveSession(identity, deps())
  } catch (error) {
    session = { ok: false as const, problem: `${identity.name}: ${error instanceof Error ? error.message : String(error)}` }
  }
  if (!session.ok) return { entries: failClosedEnv(existing), problem: session.problem }
  const cli = fileURLToPath(import.meta.url)
  const credentialHelper = `!${shQuote(process.execPath)} ${shQuote(cli)} credential ${identity.name}`
  return { entries: sessionEnv(session.value, { existingParameters: existing, credentialHelper }) }
}

async function check(requested: string[]): Promise<number> {
  const selected = requested.length > 0 ? requested.map(identityArg) : identities
  let failed = false
  for (const identity of selected) {
    console.log(`${identity.displayName} (${identity.name}, ${identity.focus}, ${identity.kind} ${identity.login})`)
    let lines
    try {
      lines = await checkIdentity(identity, deps())
    } catch (error) {
      lines = [{ status: 'FAIL' as const, message: error instanceof Error ? error.message : String(error) }]
    }
    for (const line of lines) {
      console.log(`  ${line.status.padEnd(4)} ${line.message}`)
      if (line.status === 'FAIL') failed = true
    }
  }
  console.log(failed ? 'FAIL' : 'OK')
  return failed ? 1 : 0
}

function credential(identity: Identity, operation: string | undefined): number {
  if (operation !== 'get') return 0
  const request = parseCredentialRequest(readFileSync(0, 'utf8'))
  let answer: { username: string; token: string } | null = null
  if (identity.role === 'author') {
    const files = identityFiles(identity)
    const secret = readSecretFile(identity.kind === 'user' ? files.token : files.installationToken)
    if (secret.ok) answer = { username: identity.kind === 'user' ? identity.login : 'x-access-token', token: secret.value }
    else console.error(`agent-identity: ${secret.problem}`)
  }
  process.stdout.write(credentialResponse(request, answer))
  return 0
}

const [command, ...rest] = process.argv.slice(2)

switch (command) {
  case 'check':
    process.exitCode = await check(rest)
    break
  case 'env': {
    const { entries, problem } = await sessionEntries(identityArg(rest[0]))
    process.stdout.write(renderSh(entries, problem))
    process.exitCode = problem === undefined ? 0 : 1
    break
  }
  case 'run': {
    const identity = identityArg(rest[0])
    const separator = rest.indexOf('--')
    const argv = separator === -1 ? rest.slice(1) : rest.slice(separator + 1)
    const [program, ...args] = argv
    if (program === undefined) {
      console.error(usage)
      process.exit(2)
    }
    const { entries, problem } = await sessionEntries(identity)
    if (problem !== undefined) {
      console.error(`agent-identity: ${problem}`)
      process.exitCode = 1
      break
    }
    const child = spawnSync(program, args, { stdio: 'inherit', env: { ...process.env, ...resolveEnv(entries) } })
    if (child.error) console.error(`agent-identity: ${child.error.message}`)
    process.exitCode = child.status ?? 1
    break
  }
  case 'credential':
    process.exitCode = credential(identityArg(rest[0]), rest[1])
    break
  case 'list':
    for (const identity of identities) {
      console.log(`${identity.name}\t${identity.role}\t${identity.kind}\t${identity.login}\t${identity.displayName} (${identity.focus})`)
    }
    console.log(`config: ${configDir()}`)
    break
  default:
    console.error(usage)
    process.exitCode = 2
}
