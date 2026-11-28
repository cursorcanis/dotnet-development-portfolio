import type { TokenResponse, UserProfile } from './types'

/** Browser URL of the gateway, used only for full-page OAuth redirects (API calls stay same-origin via the proxy). */
export const GATEWAY_URL: string = import.meta.env.VITE_GATEWAY_URL ?? 'http://localhost:8080'

const STORAGE_KEY = 'shiptrack.session'

export interface Session {
  accessToken: string
  refreshToken: string
  user: UserProfile
}

export class ApiError extends Error {
  readonly status: number
  readonly problem: Record<string, unknown> | null

  constructor(status: number, problem: Record<string, unknown> | null) {
    super(
      (problem?.detail as string) ??
        (problem?.title as string) ??
        (status === 401 ? 'Please sign in again.' : `Request failed (${status})`),
    )
    this.status = status
    this.problem = problem
  }

  /** Flattens ASP.NET ValidationProblemDetails into readable lines. */
  get validationMessages(): string[] {
    const errors = this.problem?.errors as Record<string, string[]> | undefined
    return errors ? Object.values(errors).flat() : []
  }
}

// ---- session store (tiny observable, no extra dependency) ----
type Listener = (s: Session | null) => void
const listeners = new Set<Listener>()
let session: Session | null = readSession()

function readSession(): Session | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    return raw ? (JSON.parse(raw) as Session) : null
  } catch {
    return null
  }
}

export function getSession() {
  return session
}

export function setSession(next: Session | null) {
  session = next
  try {
    if (next) localStorage.setItem(STORAGE_KEY, JSON.stringify(next))
    else localStorage.removeItem(STORAGE_KEY)
  } catch {
    /* storage unavailable (private mode) — keep in memory only */
  }
  listeners.forEach((l) => l(next))
}

export function onSessionChange(listener: Listener) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

export function sessionFromTokens(t: TokenResponse): Session {
  return { accessToken: t.accessToken, refreshToken: t.refreshToken, user: t.user }
}

// ---- fetch wrapper with transparent refresh ----
let refreshing: Promise<boolean> | null = null

async function refresh(): Promise<boolean> {
  const current = session
  if (!current?.refreshToken) return false
  // De-duplicate: many parallel 401s trigger exactly one refresh call.
  refreshing ??= (async () => {
    try {
      const res = await fetch('/api/auth/refresh', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ refreshToken: current.refreshToken }),
      })
      if (!res.ok) {
        setSession(null)
        return false
      }
      setSession(sessionFromTokens((await res.json()) as TokenResponse))
      return true
    } finally {
      refreshing = null
    }
  })()
  return refreshing
}

export interface RequestOptions extends Omit<RequestInit, 'body'> {
  body?: unknown
}

export async function api<T>(path: string, options: RequestOptions = {}, retry = true): Promise<T> {
  const headers = new Headers(options.headers)
  if (options.body !== undefined) headers.set('Content-Type', 'application/json')
  if (session?.accessToken) headers.set('Authorization', `Bearer ${session.accessToken}`)

  const res = await fetch(path, {
    ...options,
    headers,
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
  })

  if (res.status === 401 && retry && session?.refreshToken && (await refresh())) {
    return api<T>(path, options, false)
  }

  if (!res.ok) {
    let problem: Record<string, unknown> | null = null
    try {
      problem = (await res.json()) as Record<string, unknown>
    } catch {
      /* empty body */
    }
    throw new ApiError(res.status, problem)
  }

  if (res.status === 204 || res.headers.get('content-length') === '0') return undefined as T
  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}
