import { useState, type FormEvent } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { useQuery } from '@tanstack/react-query'
import { ApiError, GATEWAY_URL } from '../api/client'
import { authApi } from '../api/endpoints'
import { useAuth } from '../auth/AuthContext'
import { Card } from '../components/ui'

const DEMO = [
  { email: 'customer@shiptrack.local', role: 'Customer' },
  { email: 'dispatcher@shiptrack.local', role: 'Dispatcher' },
  { email: 'admin@shiptrack.local', role: 'Admin' },
]

export function LoginPage() {
  const { login, register } = useAuth()
  const navigate = useNavigate()
  const from = (useLocation().state as { from?: string } | null)?.from ?? '/'
  const [mode, setMode] = useState<'login' | 'register'>('login')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [name, setName] = useState('')
  const [errors, setErrors] = useState<string[]>([])
  const [busy, setBusy] = useState(false)
  const providers = useQuery({ queryKey: ['providers'], queryFn: authApi.providers, retry: false })

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setErrors([])
    try {
      if (mode === 'login') await login(email, password)
      else await register(email, password, name)
      navigate(from, { replace: true })
    } catch (err) {
      if (err instanceof ApiError) {
        setErrors(err.validationMessages.length ? err.validationMessages : [err.status === 401 ? 'Invalid email or password.' : err.message])
      } else setErrors(['Could not reach the server. Is the gateway running on :8080?'])
    } finally {
      setBusy(false)
    }
  }

  const githubUrl = `${GATEWAY_URL}/api/auth/external/github?returnUrl=${encodeURIComponent(`${window.location.origin}/auth/callback`)}`

  return (
    <div className="auth-layout">
      <Card title={mode === 'login' ? 'Sign in' : 'Create an account'}>
        <form onSubmit={submit} className="form">
          {mode === 'register' && (
            <label>
              Display name
              <input value={name} onChange={(e) => setName(e.target.value)} required maxLength={100} autoComplete="name" />
            </label>
          )}
          <label>
            Email
            <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} required autoComplete="email" />
          </label>
          <label>
            Password
            <input
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              required
              minLength={8}
              autoComplete={mode === 'login' ? 'current-password' : 'new-password'}
            />
          </label>
          {errors.map((m) => (
            <p key={m} className="error" role="alert">
              {m}
            </p>
          ))}
          <button className="btn primary" disabled={busy}>
            {busy ? 'Please wait…' : mode === 'login' ? 'Sign in' : 'Create account'}
          </button>
        </form>

        {providers.data?.includes('github') && (
          <a className="btn github" href={githubUrl}>
            Continue with GitHub
          </a>
        )}

        <p className="muted">
          {mode === 'login' ? 'New here?' : 'Already registered?'}{' '}
          <button className="link" onClick={() => setMode(mode === 'login' ? 'register' : 'login')}>
            {mode === 'login' ? 'Create an account' : 'Sign in'}
          </button>
        </p>
      </Card>

      <Card title="Demo accounts">
        <p className="muted">Seeded by the Identity service in Development. Password: <code>Passw0rd!</code></p>
        <ul className="demo-list">
          {DEMO.map((d) => (
            <li key={d.email}>
              <button
                className="btn"
                onClick={() => {
                  setMode('login')
                  setEmail(d.email)
                  setPassword('Passw0rd!')
                }}
              >
                Use {d.role}
              </button>
              <code>{d.email}</code>
            </li>
          ))}
        </ul>
      </Card>
    </div>
  )
}
