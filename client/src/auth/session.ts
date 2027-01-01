import type { AuthResponse, User } from '../api/types'

const STORAGE_KEY = 'ledger.session'

export interface Session {
  accessToken: string
  expiresAt: string
  user: User
}

export function fromAuthResponse(response: AuthResponse): Session {
  return { accessToken: response.accessToken, expiresAt: response.expiresAt, user: response.user }
}

export function isExpired(session: Session, now: number = Date.now()): boolean {
  const expires = Date.parse(session.expiresAt)
  return Number.isNaN(expires) || expires <= now
}

/** Reads the saved session; drops it if it is malformed or already expired. */
export function loadSession(): Session | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    if (!raw) return null
    const session = JSON.parse(raw) as Session
    if (!session.accessToken || !session.user || isExpired(session)) {
      localStorage.removeItem(STORAGE_KEY)
      return null
    }
    return session
  } catch {
    localStorage.removeItem(STORAGE_KEY)
    return null
  }
}

export function saveSession(session: Session | null): void {
  if (session) localStorage.setItem(STORAGE_KEY, JSON.stringify(session))
  else localStorage.removeItem(STORAGE_KEY)
}
