import { describe, expect, it } from 'vitest'
import { isExpired, loadSession, saveSession, type Session } from './session'

const user = { id: '1', fullName: 'Sara Khan', email: 'sara@example.com', roles: ['User' as const], createdAt: '' }
const inOneHour = () => new Date(Date.now() + 3_600_000).toISOString()

describe('session storage', () => {
  it('saves and loads a valid session', () => {
    const session: Session = { accessToken: 'abc', expiresAt: inOneHour(), user }
    saveSession(session)
    expect(loadSession()).toEqual(session)
  })

  it('drops an expired session', () => {
    saveSession({ accessToken: 'abc', expiresAt: '2000-01-01T00:00:00Z', user })
    expect(loadSession()).toBeNull()
    expect(localStorage.getItem('ledger.session')).toBeNull()
  })

  it('drops corrupted data instead of crashing', () => {
    localStorage.setItem('ledger.session', '{not json')
    expect(loadSession()).toBeNull()
  })

  it('treats an unparseable expiry as expired', () => {
    expect(isExpired({ accessToken: 'abc', expiresAt: 'soon', user })).toBe(true)
  })
})
