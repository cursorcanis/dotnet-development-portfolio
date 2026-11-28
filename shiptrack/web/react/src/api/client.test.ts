import { afterEach, describe, expect, it, vi } from 'vitest'
import { api, ApiError, getSession, setSession } from './client'

const user = { id: 'u1', email: 'a@b.c', displayName: 'A', roles: ['Customer'] }

function json(status: number, body: unknown) {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

describe('api client', () => {
  afterEach(() => {
    vi.restoreAllMocks()
    setSession(null)
  })

  it('sends the bearer token', async () => {
    setSession({ accessToken: 'access-1', refreshToken: 'refresh-1', user })
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(json(200, { ok: true }))

    await api('/api/orders')

    const headers = fetchMock.mock.calls[0][1]!.headers as Headers
    expect(headers.get('Authorization')).toBe('Bearer access-1')
  })

  it('refreshes once on 401 and retries the original request', async () => {
    setSession({ accessToken: 'expired', refreshToken: 'refresh-1', user })
    const fetchMock = vi
      .spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(json(401, {}))
      .mockResolvedValueOnce(json(200, { accessToken: 'access-2', refreshToken: 'refresh-2', expiresAt: '', user }))
      .mockResolvedValueOnce(json(200, { value: 42 }))

    const result = await api<{ value: number }>('/api/orders')

    expect(result.value).toBe(42)
    expect(fetchMock).toHaveBeenCalledTimes(3)
    expect(fetchMock.mock.calls[1][0]).toBe('/api/auth/refresh')
    expect(getSession()?.accessToken).toBe('access-2')
  })

  it('clears the session when refresh fails', async () => {
    setSession({ accessToken: 'expired', refreshToken: 'revoked', user })
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(json(401, {})).mockResolvedValueOnce(json(401, {}))

    await expect(api('/api/orders')).rejects.toBeInstanceOf(ApiError)
    expect(getSession()).toBeNull()
  })

  it('exposes validation messages from ProblemDetails', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      json(400, { title: 'Validation failed', errors: { Email: ['Email is required.'], Password: ['Too short.'] } }),
    )

    const err = await api('/api/auth/register', { method: 'POST', body: {} }).catch((e: unknown) => e)

    expect(err).toBeInstanceOf(ApiError)
    expect((err as ApiError).validationMessages).toEqual(['Email is required.', 'Too short.'])
  })
})
