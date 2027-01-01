import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach, vi } from 'vitest'
import { setAccessToken, setUnauthorizedHandler } from '../api/client'
import { liveHub } from './fakeLiveHub'

// No real SignalR in unit tests; see fakeLiveHub.ts.
vi.mock('../live/connection', () => import('./fakeLiveHub'))

afterEach(() => {
  cleanup()
  localStorage.clear()
  liveHub.reset()
  // The API client is module state; reset it so no test inherits a previous test's token.
  setAccessToken(null)
  setUnauthorizedHandler(() => {})
})
