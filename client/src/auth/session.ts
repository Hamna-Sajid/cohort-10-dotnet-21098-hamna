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

const isText = (value: unknown): value is string => typeof value === 'string' && value.length > 0

/** True when a parsed record has every field the app reads, so a bad record cannot crash it later. */
function isSession(value: unknown): value is Session {
  if (typeof value !== 'object' || value === null) return false
  const { accessToken, expiresAt, user } = value as Partial<Record<keyof Session, unknown>>
  if (!isText(accessToken) || !isText(expiresAt) || typeof user !== 'object' || user === null) return false
  const { id, fullName, email, roles } = user as Partial<Record<keyof User, unknown>>
  return (
    isText(id) &&
    typeof fullName === 'string' &&
    typeof email === 'string' &&
    Array.isArray(roles) &&
    roles.every((role) => typeof role === 'string')
  )
}

/**
 * Storage can be unavailable (blocked cookies, private modes, a full quota) and then every
 * call throws. The session still works in memory; it just is not remembered after a reload.
 */
function tryStorage<T>(action: () => T, fallback: T): T {
  try {
    return action()
  } catch {
    return fallback
  }
}

const forget = () => tryStorage(() => localStorage.removeItem(STORAGE_KEY), undefined)

/** Reads the saved session; drops it if it is malformed or already expired. */
export function loadSession(): Session | null {
  const raw = tryStorage(() => localStorage.getItem(STORAGE_KEY), null)
  if (!raw) return null

  const parsed = tryStorage<unknown>(() => JSON.parse(raw), null)
  if (!isSession(parsed) || isExpired(parsed)) {
    forget()
    return null
  }
  return parsed
}

export function saveSession(session: Session | null): void {
  if (session) tryStorage(() => localStorage.setItem(STORAGE_KEY, JSON.stringify(session)), undefined)
  else forget()
}
