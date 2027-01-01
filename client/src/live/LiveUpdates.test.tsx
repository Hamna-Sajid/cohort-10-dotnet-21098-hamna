import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { App } from '../App'
import { installFakeApi, makeTask, signIn } from '../test/fakeApi'
import { liveHub } from '../test/fakeLiveHub'
import { renderWithProviders } from '../test/renderApp'
import { describeChange } from './useLiveUpdates'

afterEach(() => vi.restoreAllMocks())

const notices = () => screen.getByRole('region', { name: 'Live updates' })

describe('describeChange', () => {
  const base = { taskId: 't1', title: 'Pay rent', status: 'Pending' as const, actorId: 'u1', actorName: 'Ada Admin', count: 1 }

  it.each([
    ['Created', 'Ada Admin added “Pay rent”'],
    ['Updated', 'Ada Admin edited “Pay rent”'],
    ['Deleted', 'Ada Admin deleted “Pay rent”'],
  ] as const)('%s', (kind, text) => {
    expect(describeChange({ ...base, kind })).toBe(text)
  })

  it('names the new status', () => {
    expect(describeChange({ ...base, kind: 'StatusChanged', status: 'InProgress' })).toBe('Ada Admin moved “Pay rent” to in progress')
  })

  it('counts imported tasks', () => {
    expect(describeChange({ ...base, kind: 'Imported', title: '', count: 12 })).toBe('Ada Admin imported 12 tasks')
    expect(describeChange({ ...base, kind: 'Imported', title: '', count: 1 })).toBe('Ada Admin imported 1 task')
  })

  it('copes with an unknown actor', () => {
    expect(describeChange({ ...base, kind: 'Created', actorName: null })).toBe('Someone added “Pay rent”')
  })
})

describe('live updates', () => {
  it('connects once signed in and shows that it is live', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/' })

    expect(await screen.findByTitle('Changes by others appear as they happen.')).toHaveTextContent('Live')
    expect(liveHub.isConnected).toBe(true)
  })

  it('does not connect on the sign-in page', () => {
    installFakeApi()
    renderWithProviders(<App />, { route: '/login' })

    expect(liveHub.starts).toBe(0)
  })

  it('refreshes the list and announces a change made by someone else', async () => {
    signIn()
    const task = makeTask({ title: 'Pay rent', status: 'Pending' })
    const api = installFakeApi({ tasks: [task] })
    renderWithProviders(<App />, { route: '/tasks' })
    await screen.findByRole('button', { name: /Status: Pending/ })

    // Someone else completes the task on the server...
    api.store.set(task.id, { ...task, status: 'Completed' })
    liveHub.emit({ kind: 'StatusChanged', taskId: task.id, title: 'Pay rent', status: 'Completed' })

    // ...the card updates without a reload, and a notice says who did it.
    expect(await screen.findByRole('button', { name: /Status: Completed/ })).toBeInTheDocument()
    const link = within(notices()).getByRole('link', { name: 'Ada Admin moved “Pay rent” to completed' })
    expect(link).toHaveAttribute('href', `/tasks/${task.id}`)
  })

  it('refreshes but stays quiet about your own changes', async () => {
    signIn()
    const api = installFakeApi({ tasks: [makeTask({ title: 'Pay rent' })] })
    renderWithProviders(<App />, { route: '/tasks' })
    await screen.findByText('Pay rent')
    const before = api.callsTo('GET', '/tasks').length

    liveHub.emit({ kind: 'Updated', taskId: 'x', actorId: 'u-sara', actorName: 'Sara Khan' })

    await waitFor(() => expect(api.callsTo('GET', '/tasks').length).toBeGreaterThan(before))
    expect(within(notices()).queryByText(/Sara Khan/)).not.toBeInTheDocument()
  })

  it('keeps the dashboard counts current', async () => {
    signIn()
    const api = installFakeApi()
    renderWithProviders(<App />, { route: '/' })
    await screen.findByText('A clear page.')

    const added = makeTask({ title: 'Fresh from admin' })
    api.store.set(added.id, added)
    liveHub.emit({ kind: 'Created', taskId: added.id, title: added.title })

    expect(await screen.findByRole('link', { name: /01\s*Pending/ })).toBeInTheDocument()
    expect(within(notices()).getByText('Ada Admin added “Fresh from admin”')).toBeInTheDocument()
  })

  it('does not link to a deleted task, and notices can be dismissed', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/' })
    await screen.findByText('A clear page.')

    liveHub.emit({ kind: 'Deleted', taskId: 'gone', title: 'Old task' })

    const notice = within(notices()).getByText('Ada Admin deleted “Old task”')
    expect(within(notices()).queryByRole('link')).not.toBeInTheDocument()
    await userEvent.click(within(notices()).getByRole('button', { name: 'Dismiss' }))
    expect(notice).not.toBeInTheDocument()
  })

  it('says a task was reassigned away without linking to it or showing its title', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/' })
    await screen.findByText('A clear page.')

    liveHub.emit({ kind: 'Unassigned', taskId: 'moved', title: '' })

    expect(within(notices()).getByText('Ada Admin reassigned one of your tasks to someone else')).toBeInTheDocument()
    expect(within(notices()).queryByRole('link')).not.toBeInTheDocument()
  })

  it('links an import notice to the task list', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/' })
    await screen.findByText('A clear page.')

    liveHub.emit({ kind: 'Imported', taskId: '00000000-0000-0000-0000-000000000000', title: '', count: 5 })

    expect(within(notices()).getByRole('link', { name: 'Ada Admin imported 5 tasks' })).toHaveAttribute('href', '/tasks')
  })

  it('shows at most three notices, newest last', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/' })
    await screen.findByText('A clear page.')

    for (const n of [1, 2, 3, 4]) liveHub.emit({ kind: 'Created', taskId: `t${n}`, title: `Task ${n}` })

    const texts = within(notices()).getAllByRole('link').map((a) => a.textContent)
    expect(texts).toEqual(['Ada Admin added “Task 2”', 'Ada Admin added “Task 3”', 'Ada Admin added “Task 4”'])
  })

  it('shows connection trouble and catches up after reconnecting', async () => {
    signIn()
    const api = installFakeApi()
    renderWithProviders(<App />, { route: '/' })
    await screen.findByText('A clear page.')

    liveHub.setStatus('reconnecting')
    expect(screen.getByText('Reconnecting')).toBeInTheDocument()
    liveHub.setStatus('offline')
    expect(screen.getByTitle('Live updates are paused. Refresh to see the latest.')).toHaveTextContent('Offline')

    const before = api.callsTo('GET', '/dashboard/summary').length
    liveHub.setStatus('live')
    liveHub.resync()
    await waitFor(() => expect(api.callsTo('GET', '/dashboard/summary').length).toBeGreaterThan(before))
  })

  it('disconnects when the user signs out', async () => {
    signIn()
    const api = installFakeApi()
    api.on('GET', /^\/auth\/me$/, () =>
      new Response(JSON.stringify({ id: 'u-sara', fullName: 'Sara Khan', email: 's@x', roles: ['User'], createdAt: '2026-11-01T00:00:00Z' }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      }),
    )
    renderWithProviders(<App />, { route: '/profile' })

    await userEvent.click(await screen.findByRole('button', { name: 'Sign out' }))

    await screen.findByRole('heading', { name: 'Sign in' })
    expect(liveHub.isConnected).toBe(false)
  })
})
