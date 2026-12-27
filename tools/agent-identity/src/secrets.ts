import { chmodSync, mkdirSync, readFileSync, renameSync, statSync, writeFileSync } from 'node:fs'
import { dirname } from 'node:path'

export type SecretResult = { ok: true; value: string } | { ok: false; problem: string }

/**
 * Reads a secret from a file that only its owner can access. Problems never
 * include the file's contents.
 */
export function readSecretFile(path: string, kind: 'token' | 'pem' | 'id' = 'token'): SecretResult {
  let mode: number
  try {
    const stats = statSync(path)
    if (!stats.isFile()) return { ok: false, problem: `${path} is not a regular file` }
    mode = stats.mode & 0o777
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code === 'ENOENT') return { ok: false, problem: `${path} is missing` }
    return { ok: false, problem: `${path} cannot be read (${(error as NodeJS.ErrnoException).code ?? 'error'})` }
  }
  if (kind !== 'id' && process.platform !== 'win32' && (mode & 0o077) !== 0) {
    return { ok: false, problem: `${path} has mode ${mode.toString(8).padStart(3, '0')}; run: chmod 600 ${path}` }
  }
  let text: string
  try {
    text = readFileSync(path, 'utf8')
  } catch (error) {
    return { ok: false, problem: `${path} cannot be read (${(error as NodeJS.ErrnoException).code ?? 'error'})` }
  }
  if (kind === 'pem') {
    if (!/-----BEGIN [A-Z ]*PRIVATE KEY-----/.test(text)) return { ok: false, problem: `${path} is not a PEM private key` }
    return { ok: true, value: text }
  }
  const value = text.replace(/\r?\n$/, '')
  if (value === '') return { ok: false, problem: `${path} is empty` }
  if (/\s/.test(value)) return { ok: false, problem: `${path} must hold only the value, on one line` }
  if (kind === 'id' && !/^\d+$/.test(value)) return { ok: false, problem: `${path} must hold the numeric App ID` }
  return { ok: true, value }
}

/** Writes a secret atomically with mode 600, creating its directory with mode 700. */
export function writeSecretFile(path: string, value: string): void {
  mkdirSync(dirname(path), { recursive: true, mode: 0o700 })
  const temp = `${path}.${process.pid}.tmp`
  writeFileSync(temp, `${value}\n`, { mode: 0o600 })
  chmodSync(temp, 0o600)
  renameSync(temp, path)
}
