import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router'
import { setSession } from '../api/client'
import { authApi } from '../api/endpoints'
import { Spinner } from '../components/ui'

/** Receives tokens from the GitHub OAuth flow in the URL fragment (never sent to any server). */
export function AuthCallbackPage() {
  const navigate = useNavigate()
  const [params] = useState(() => new URLSearchParams(window.location.hash.slice(1)))
  const accessToken = params.get('access_token')
  const refreshToken = params.get('refresh_token')
  const [error, setError] = useState<string | null>(
    accessToken && refreshToken ? null : (params.get('error') ?? 'Sign-in was cancelled.'),
  )

  useEffect(() => {
    // Scrub tokens from the address bar and history immediately.
    window.history.replaceState(null, '', window.location.pathname)
    if (!accessToken || !refreshToken) return

    setSession({ accessToken, refreshToken, user: { id: '', email: '', displayName: '', roles: [] } })
    authApi
      .me()
      .then((user) => {
        setSession({ accessToken, refreshToken, user })
        navigate('/', { replace: true })
      })
      .catch(() => setError('Could not load your profile.'))
  }, [accessToken, refreshToken, navigate])

  return error ? <p className="error">{error}</p> : <Spinner label="Signing you in…" />
}
