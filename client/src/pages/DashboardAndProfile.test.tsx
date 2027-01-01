import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { App } from '../App'
import { admin, installFakeApi, json, makeTask, problem, signIn } from '../test/fakeApi'
import { renderWithProviders } from '../test/renderApp'

afterEach(() => vi.restoreAllMocks())

describe('dashboard', () => {
  it('tallies tasks by status and links each count to the filtered list', async () => {
    signIn()
    installFakeApi({
      tasks: [
        makeTask({ status: 'Pending' }),
        makeTask({ status: 'Pending', isOverdue: true }),
        makeTask({ status: 'InProgress' }),
        makeTask({ status: 'Completed' }),
      ],
    })
    renderWithProviders(<App />, { route: '/' })

    const tally = await screen.findByRole('region', { name: 'Task counts' })
    expect(within(tally).getByRole('link', { name: /02\s*Pending\s*50%/ })).toHaveAttribute('href', '/tasks?status=Pending')
    expect(within(tally).getByRole('link', { name: /01\s*In progress/ })).toHaveAttribute('href', '/tasks?status=InProgress')
    expect(within(tally).getByRole('img')).toHaveAccessibleName('2 pending, 1 in progress, 1 completed')
    expect(within(tally).getByRole('link', { name: '1 overdue' })).toHaveAttribute('href', '/tasks?overdue=true')
  })

  it('lists open work under "Up next" and finished work separately', async () => {
    signIn()
    installFakeApi({
      tasks: [
        makeTask({ title: 'Open item', status: 'Pending' }),
        makeTask({ title: 'Finished item', status: 'Completed' }),
      ],
    })
    renderWithProviders(<App />, { route: '/' })

    const upNext = await screen.findByRole('region', { name: 'Up next' })
    expect(await within(upNext).findByText('Open item')).toBeInTheDocument()
    expect(within(upNext).queryByText('Finished item')).not.toBeInTheDocument()
    const finished = screen.getByRole('region', { name: 'Recently struck through' })
    expect(await within(finished).findByText('Finished item')).toBeInTheDocument()
  })

  it('greets a new user with an empty page', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/' })

    expect(await screen.findByText('A clear page.')).toBeInTheDocument()
    expect(screen.getByText('Nothing overdue')).toBeInTheDocument()
  })

  it('tells admins the counts cover everyone', async () => {
    signIn(admin)
    const api = installFakeApi({ tasks: [makeTask()] })
    api.on('GET', /^\/dashboard\/summary$/, () =>
      json(200, { isAllTasks: true, total: 1, pending: 1, inProgress: 0, completed: 0, overdue: 0, dueThisWeek: 0 }),
    )
    renderWithProviders(<App />, { route: '/' })

    expect(await screen.findByText('1 task across everyone')).toBeInTheDocument()
    expect(screen.getByText('Overview · all tasks')).toBeInTheDocument()
  })
})

describe('profile', () => {
  it('shows the member card from /auth/me', async () => {
    signIn()
    const api = installFakeApi({ tasks: [makeTask({ status: 'Completed' }), makeTask()] })
    api.on('GET', /^\/auth\/me$/, () =>
      json(200, { id: 'abcdef12-0000', fullName: 'Sara Khan', email: 'sara@example.com', roles: ['User'], createdAt: '2026-11-01T09:00:00Z' }),
    )
    renderWithProviders(<App />, { route: '/profile' })

    const card = await screen.findByRole('article', { name: 'User details' })
    expect(within(card).getByRole('heading', { name: 'Sara Khan' })).toBeInTheDocument()
    expect(within(card).getByText('sara@example.com')).toBeInTheDocument()
    expect(within(card).getByText('ABCDEF12')).toBeInTheDocument()
    expect(await within(card).findByText('Tasks on file')).toBeInTheDocument()
  })

  it('signs out, forgets the session and returns to sign in', async () => {
    signIn()
    const api = installFakeApi()
    api.on('GET', /^\/auth\/me$/, () =>
      json(200, { id: 'u-sara', fullName: 'Sara Khan', email: 'sara@example.com', roles: ['User'], createdAt: '2026-11-01T09:00:00Z' }),
    )
    renderWithProviders(<App />, { route: '/profile' })

    await userEvent.click(await screen.findByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(localStorage.getItem('ledger.session')).toBeNull()
  })
})

describe('session handling', () => {
  it('ends the session when the API rejects the token', async () => {
    signIn()
    const api = installFakeApi()
    api.on('GET', /^\/dashboard\/summary$/, () => json(401, { status: 401, title: 'Unauthorized' }))
    renderWithProviders(<App />, { route: '/' })

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(localStorage.getItem('ledger.session')).toBeNull()
  })

  it('shows a not-found page for unknown addresses inside the app', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/no/such/page' })

    expect(await screen.findByText('Error 404')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back to the overview' })).toHaveAttribute('href', '/')
  })
})

describe('failed requests are reported, not shown as empty', () => {
  it('shows an error instead of "nothing waiting" when the task lists cannot load', async () => {
    signIn()
    const api = installFakeApi({ tasks: [makeTask({ title: 'Hidden', status: 'Completed' })] })
    api.on('GET', /^\/tasks$/, () => problem(500, 'The task list is down.'))
    renderWithProviders(<App />, { route: '/' })

    const upNext = await screen.findByRole('region', { name: 'Up next' })
    expect(await within(upNext).findByRole('alert')).toHaveTextContent('The task list is down.')
    expect(screen.queryByText('A clear page.')).not.toBeInTheDocument()
    const finished = screen.getByRole('region', { name: 'Recently struck through' })
    expect(within(finished).getByRole('alert')).toHaveTextContent('The task list is down.')
    expect(screen.queryByText('Completed tasks will collect here.')).not.toBeInTheDocument()
  })

  it('says "Up next" may be incomplete when only one open status failed', async () => {
    signIn()
    const api = installFakeApi({ tasks: [makeTask({ title: 'Started thing', status: 'InProgress' })] })
    api.on('GET', /^\/tasks$/, (call) =>
      call.query.get('status') === 'Pending' ? problem(500, 'Pending tasks are down.') : undefined,
    )
    renderWithProviders(<App />, { route: '/' })

    const upNext = await screen.findByRole('region', { name: 'Up next' })
    expect(await within(upNext).findByText('Started thing')).toBeInTheDocument()
    expect(within(upNext).getByRole('alert')).toHaveTextContent('Some tasks may be missing from this list.')
  })

  it('keeps Sign out on the profile page when the profile cannot load', async () => {
    signIn()
    const api = installFakeApi()
    api.on('GET', /^\/auth\/me$/, () => problem(500, 'Profile is down.'))
    renderWithProviders(<App />, { route: '/profile' })

    expect(await screen.findByRole('alert')).toHaveTextContent('Profile is down.')
    await userEvent.click(screen.getByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
  })

  it('explains missing task counts on the member card', async () => {
    signIn()
    const api = installFakeApi()
    api.on('GET', /^\/auth\/me$/, () =>
      json(200, { id: 'u-sara', fullName: 'Sara Khan', email: 'sara@example.com', roles: ['User'], createdAt: '2026-11-01T09:00:00Z' }),
    )
    api.on('GET', /^\/dashboard\/summary$/, () => problem(500, 'Counts are down.'))
    renderWithProviders(<App />, { route: '/profile' })

    const card = await screen.findByRole('article', { name: 'User details' })
    expect(await within(card).findByRole('alert')).toHaveTextContent('Task counts are not available.')
  })
})
