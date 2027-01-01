import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { App } from '../App'
import { renderWithProviders } from '../test/renderApp'

const authResponse = {
  accessToken: 'token',
  expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
  user: { id: 'u1', fullName: 'Sara Khan', email: 'sara@example.com', roles: ['User'], createdAt: '2026-12-01T00:00:00Z' },
}

function respond(status: number, body: unknown) {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

afterEach(() => vi.restoreAllMocks())

describe('sign in', () => {
  it('redirects signed-out visitors to the login page', () => {
    renderWithProviders(<App />, { route: '/tasks' })
    expect(screen.getByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
  })

  it('shows the server message when credentials are wrong', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(respond(401, { detail: 'Invalid email or password.' }))
    renderWithProviders(<App />, { route: '/login' })

    await userEvent.type(screen.getByLabelText('Email'), 'sara@example.com')
    await userEvent.type(screen.getByLabelText('Password'), 'wrong')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Invalid email or password.')
  })

  it('signs in and lands on the overview', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = String(input)
      if (url.endsWith('/api/auth/login')) return respond(200, authResponse)
      if (url.includes('/api/dashboard/summary'))
        return respond(200, { isAllTasks: false, total: 0, pending: 0, inProgress: 0, completed: 0, overdue: 0, dueThisWeek: 0 })
      return respond(200, { items: [], page: 1, pageSize: 6, totalCount: 0, totalPages: 0 })
    })
    renderWithProviders(<App />, { route: '/login' })

    await userEvent.type(screen.getByLabelText('Email'), 'sara@example.com')
    await userEvent.type(screen.getByLabelText('Password'), 'Passw0rdOk')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByText('Sara')).toBeInTheDocument()
    expect(localStorage.getItem('ledger.session')).toContain('token')
  })

  it('returns to the page the visitor was trying to open', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = String(input)
      if (url.endsWith('/api/auth/login')) return respond(200, authResponse)
      if (url.includes('/api/categories')) return respond(200, [])
      return respond(200, { items: [], page: 1, pageSize: 12, totalCount: 0, totalPages: 0 })
    })
    renderWithProviders(<App />, { route: '/tasks/import' })

    await userEvent.type(screen.getByLabelText('Email'), 'sara@example.com')
    await userEvent.type(screen.getByLabelText('Password'), 'Passw0rdOk')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('heading', { name: 'File a stack' })).toBeInTheDocument()
  })
})

describe('sign up', () => {
  it('checks the password policy before calling the server', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch')
    renderWithProviders(<App />, { route: '/register' })

    await userEvent.type(screen.getByLabelText('Full name'), 'Sara Khan')
    await userEvent.type(screen.getByLabelText('Email'), 'sara@example.com')
    await userEvent.type(screen.getByLabelText('Password'), 'weakpass')
    await userEvent.type(screen.getByLabelText('Confirm password'), 'weakpass')
    await userEvent.click(screen.getByRole('button', { name: 'Create account' }))

    expect(screen.getByText(/Needs an uppercase letter, a digit/)).toBeInTheDocument()
    expect(fetchSpy).not.toHaveBeenCalled()
  })

  it('flags mismatched passwords', async () => {
    renderWithProviders(<App />, { route: '/register' })

    await userEvent.type(screen.getByLabelText('Password'), 'Passw0rdOk')
    await userEvent.type(screen.getByLabelText('Confirm password'), 'Passw0rdNo')

    expect(screen.getByText('Passwords do not match.')).toBeInTheDocument()
  })

  it('flags an empty confirmation once the form is submitted', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch')
    renderWithProviders(<App />, { route: '/register' })

    await userEvent.type(screen.getByLabelText('Full name'), 'Sara Khan')
    await userEvent.type(screen.getByLabelText('Email'), 'sara@example.com')
    await userEvent.type(screen.getByLabelText('Password'), 'Passw0rdOk')
    expect(screen.queryByText('Passwords do not match.')).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Create account' }))

    expect(screen.getByText('Passwords do not match.')).toBeInTheDocument()
    expect(fetchSpy).not.toHaveBeenCalled()
  })
})
