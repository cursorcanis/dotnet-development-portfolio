import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { getSession, onSessionChange, sessionFromTokens, setSession, type Session } from '../api/client'
import { authApi } from '../api/endpoints'

interface AuthState {
  session: Session | null
  isOperations: boolean
  login: (email: string, password: string) => Promise<void>
  register: (email: string, password: string, displayName: string) => Promise<void>
  logout: () => Promise<void>
}

const AuthContext = createContext<AuthState | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [session, setLocal] = useState<Session | null>(getSession())

  // Keep React state in sync with refreshes/sign-outs that happen inside the API client.
  useEffect(() => {
    const off = onSessionChange(setLocal)
    return () => {
      off()
    }
  }, [])

  const value = useMemo<AuthState>(
    () => ({
      session,
      isOperations: !!session?.user.roles.some((r) => r === 'Dispatcher' || r === 'Admin'),
      login: async (email, password) => setSession(sessionFromTokens(await authApi.login(email, password))),
      register: async (email, password, name) =>
        setSession(sessionFromTokens(await authApi.register(email, password, name))),
      logout: async () => {
        const token = getSession()?.refreshToken
        setSession(null)
        if (token) await authApi.logout(token).catch(() => undefined)
      },
    }),
    [session],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAuth() {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside <AuthProvider>')
  return ctx
}
