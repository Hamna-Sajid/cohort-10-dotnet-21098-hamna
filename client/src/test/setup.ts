import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach } from 'vitest'
import { setAccessToken, setUnauthorizedHandler } from '../api/client'

afterEach(() => {
  cleanup()
  localStorage.clear()
  // The API client is module state; reset it so no test inherits a previous test's token.
  setAccessToken(null)
  setUnauthorizedHandler(() => {})
})
