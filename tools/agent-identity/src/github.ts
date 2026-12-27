import { createSign } from 'node:crypto'

export interface ApiResponse {
  status: number
  headers: Headers
  body: unknown
}

export interface ApiRequest {
  /** Installation token, personal access token or app JWT. */
  auth: string
  method?: string
  body?: unknown
}

export type Api = (path: string, request: ApiRequest) => Promise<ApiResponse>

export function createApi(fetchImpl: typeof fetch = fetch, base = 'https://api.github.com'): Api {
  return async (path, { auth, method = 'GET', body }) => {
    const response = await fetchImpl(`${base}${path}`, {
      method,
      headers: {
        Accept: 'application/vnd.github+json',
        Authorization: `Bearer ${auth}`,
        'User-Agent': 'stepntime-agent-identity',
        'X-GitHub-Api-Version': '2022-11-28',
        ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
      },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
    const text = await response.text()
    let parsed: unknown = null
    try {
      parsed = text ? JSON.parse(text) : null
    } catch {
      parsed = text
    }
    return { status: response.status, headers: response.headers, body: parsed }
  }
}

/** Short API error description; GitHub error bodies never echo the credential. */
export function describeError(response: ApiResponse): string {
  const message = (response.body as { message?: unknown } | null)?.message
  return typeof message === 'string' ? `HTTP ${response.status}: ${message}` : `HTTP ${response.status}`
}

function base64url(input: string | Buffer): string {
  return Buffer.from(input).toString('base64url')
}

/** RS256 JWT that authenticates as a GitHub App for up to ten minutes. */
export function appJwt(appId: string, privateKeyPem: string, nowSeconds = Math.floor(Date.now() / 1000)): string {
  const header = base64url(JSON.stringify({ alg: 'RS256', typ: 'JWT' }))
  // Backdate iat to allow for clock drift, as GitHub recommends.
  const payload = base64url(JSON.stringify({ iat: nowSeconds - 60, exp: nowSeconds + 540, iss: appId }))
  const signer = createSign('RSA-SHA256')
  signer.update(`${header}.${payload}`)
  return `${header}.${payload}.${signer.sign(privateKeyPem).toString('base64url')}`
}
