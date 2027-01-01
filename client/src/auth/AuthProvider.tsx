import { useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { setAccessToken, setUnauthorizedHandler } from '../api/client'
import { authApi } from '../api/endpoints'
import type { LoginInput, RegisterInput } from '../api/types'
import { AuthContext, type AuthContextValue } from './context'
import { fromAuthResponse, loadSession, saveSession, type Session } from './session'

export function AuthProvider({ children }: Readonly<{ children: ReactNode }>) {
  const queryClient = useQueryClient()
  const [session, setSession] = useState<Session | null>(() => {
    // Hand the token to the API client before any child renders: children start their
    // queries in effects, which run before this provider's own effects.
    const saved = loadSession()
    setAccessToken(saved?.accessToken ?? null)
    return saved
  })

  const applySession = useCallback(
    (next: Session | null) => {
      setAccessToken(next?.accessToken ?? null)
      saveSession(next)
      setSession(next)
      // Never show one user's cached tasks to the next person who signs in.
      if (!next) queryClient.clear()
    },
    [queryClient],
  )

  const logout = useCallback(() => applySession(null), [applySession])
  // Only ever called after a response arrives, by which time effects have run.
  useEffect(() => setUnauthorizedHandler(logout), [logout])

  // Sign out exactly when the token expires instead of waiting for a failed request.
  useEffect(() => {
    if (!session) return undefined
    const remaining = Date.parse(session.expiresAt) - Date.now()
    const timer = window.setTimeout(logout, Math.max(remaining, 0))
    return () => window.clearTimeout(timer)
  }, [session, logout])

  const login = useCallback(
    async (input: LoginInput) => {
      const response = await authApi.login(input)
      applySession(fromAuthResponse(response))
      return response.user
    },
    [applySession],
  )

  const register = useCallback(
    async (input: RegisterInput) => {
      const response = await authApi.register(input)
      applySession(fromAuthResponse(response))
      return response.user
    },
    [applySession],
  )

  const value = useMemo<AuthContextValue>(
    () => ({
      user: session?.user ?? null,
      isAdmin: session?.user.roles.includes('Admin') ?? false,
      login,
      register,
      logout,
    }),
    [session, login, register, logout],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}
