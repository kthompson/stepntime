/** Parses git's credential helper input (`key=value` lines). */
export function parseCredentialRequest(text: string): Record<string, string> {
  const request: Record<string, string> = {}
  for (const line of text.split(/\r?\n/)) {
    const index = line.indexOf('=')
    if (index > 0) request[line.slice(0, index)] = line.slice(index + 1)
  }
  return request
}

/**
 * Answers a git `get` request for github.com over HTTPS. Returns nothing for
 * other hosts, and `quit=1` when the token is unavailable so git doesn't try
 * other credentials.
 */
export function credentialResponse(request: Record<string, string>, credential: { username: string; token: string } | null): string {
  if (request.protocol !== 'https' || request.host !== 'github.com') return ''
  if (!credential) return 'quit=1\n'
  return `username=${credential.username}\npassword=${credential.token}\n`
}
