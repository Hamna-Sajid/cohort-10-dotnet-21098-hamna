import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { App } from '../App'
import { admin, installFakeApi, makeTask, problem, signIn } from '../test/fakeApi'
import { renderWithProviders } from '../test/renderApp'

afterEach(() => vi.restoreAllMocks())

describe('task list', () => {
  it('shows the cards returned by the API with a count', async () => {
    signIn()
    installFakeApi({ tasks: [makeTask({ title: 'Pay rent' }), makeTask({ title: 'Book dentist' })] })
    renderWithProviders(<App />, { route: '/tasks' })

    expect(await screen.findByText('Pay rent')).toBeInTheDocument()
    expect(screen.getByText('Book dentist')).toBeInTheDocument()
    expect(screen.getByText('2 entries')).toBeInTheDocument()
  })

  it('offers to write the first entry when there are no tasks', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/tasks' })

    expect(await screen.findByText('Nothing written down yet.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Write the first entry' })).toHaveAttribute('href', '/tasks/new')
  })

  it('sends the search to the API once typing pauses', async () => {
    signIn()
    const api = installFakeApi({ tasks: [makeTask({ title: 'Pay rent' }), makeTask({ title: 'Book dentist' })] })
    renderWithProviders(<App />, { route: '/tasks' })
    await screen.findByText('Pay rent')

    await userEvent.type(screen.getByLabelText('Search tasks'), 'rent')

    await waitFor(() => expect(screen.queryByText('Book dentist')).not.toBeInTheDocument())
    const searches = api.callsTo('GET', '/tasks').map((c) => c.query.get('search'))
    // Debounced: one request for the whole word, none for "r", "re", "ren".
    expect(searches.filter(Boolean)).toEqual(['rent'])
  })

  it('filters by status and can clear every filter', async () => {
    signIn()
    const api = installFakeApi({
      tasks: [makeTask({ title: 'Started', status: 'InProgress' }), makeTask({ title: 'Not yet', status: 'Pending' })],
    })
    renderWithProviders(<App />, { route: '/tasks' })
    await screen.findByText('Not yet')

    const status = screen.getByRole('group', { name: 'Status' })
    await userEvent.click(within(status).getByLabelText('In progress'))

    await waitFor(() => expect(screen.queryByText('Not yet')).not.toBeInTheDocument())
    expect(api.calls.at(-1)?.query.get('status')).toBe('InProgress')

    await userEvent.click(screen.getByRole('button', { name: /Clear filters/ }))
    expect(await screen.findByText('Not yet')).toBeInTheDocument()
  })

  it('explains when filters match nothing', async () => {
    signIn()
    installFakeApi({ tasks: [makeTask({ title: 'Pay rent' })] })
    renderWithProviders(<App />, { route: '/tasks?search=zzz' })

    expect(await screen.findByText('No cards match.')).toBeInTheDocument()
    expect(screen.getByLabelText('Search tasks')).toHaveValue('zzz')
  })

  it('advances a task straight from its card', async () => {
    signIn()
    const task = makeTask({ title: 'Pay rent', status: 'Pending' })
    const api = installFakeApi({ tasks: [task] })
    renderWithProviders(<App />, { route: '/tasks' })

    await userEvent.click(await screen.findByRole('button', { name: /Status: Pending/ }))

    await waitFor(() => expect(api.callsTo('PATCH', `/tasks/${task.id}/status`)).toHaveLength(1))
    expect(api.callsTo('PATCH', `/tasks/${task.id}/status`)[0].body).toEqual({ status: 'InProgress' })
    expect(await screen.findByRole('button', { name: /Status: In progress/ })).toBeInTheDocument()
  })

  it('shows the server message when the list cannot load', async () => {
    signIn()
    const api = installFakeApi()
    api.on('GET', /^\/tasks$/, () => problem(500, 'The ledger is unavailable.'))
    renderWithProviders(<App />, { route: '/tasks' })

    expect(await screen.findByRole('alert')).toHaveTextContent('The ledger is unavailable.')
  })

  it('only admins get the assignee filter and see who owns each card', async () => {
    signIn(admin)
    installFakeApi({ tasks: [makeTask({ title: 'Pay rent' })] })
    renderWithProviders(<App />, { route: '/tasks' })

    await screen.findByText('Pay rent')
    expect(screen.getByRole('combobox', { name: 'Assigned to' })).toBeInTheDocument()
    expect(screen.getByTitle('Assigned to Sara Khan')).toBeInTheDocument()
  })

  it('regular users do not get the assignee filter', async () => {
    signIn()
    installFakeApi({ tasks: [makeTask({ title: 'Pay rent' })] })
    renderWithProviders(<App />, { route: '/tasks' })

    await screen.findByText('Pay rent')
    expect(screen.queryByRole('combobox', { name: 'Assigned to' })).not.toBeInTheDocument()
  })

  it('pages through long lists', async () => {
    signIn()
    const tasks = Array.from({ length: 14 }, (_, i) => makeTask({ title: `Task ${String(i + 1).padStart(2, '0')}` }))
    installFakeApi({ tasks })
    renderWithProviders(<App />, { route: '/tasks' })

    const pager = await screen.findByRole('navigation', { name: 'Pagination' })
    expect(within(pager).getByText('Page 1 of 2')).toBeInTheDocument()
    expect(within(pager).getByRole('button', { name: /Previous/ })).toBeDisabled()

    await userEvent.click(within(pager).getByRole('button', { name: /Next/ }))

    expect(await screen.findByText('Task 14')).toBeInTheDocument()
    expect(screen.queryByText('Task 01')).not.toBeInTheDocument()
    expect(screen.getByText('Page 2 of 2')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Next/ })).toBeDisabled()
  })
})

describe('task list: keeping the URL and the screen in step', () => {
  it('clears the search box when the Tasks link drops the search', async () => {
    signIn()
    installFakeApi({ tasks: [makeTask({ title: 'Pay rent' }), makeTask({ title: 'Book dentist' })] })
    renderWithProviders(<App />, { route: '/tasks?search=rent' })
    expect(await screen.findByText('Pay rent')).toBeInTheDocument()
    expect(screen.getByLabelText('Search tasks')).toHaveValue('rent')

    await userEvent.click(within(screen.getByRole('navigation', { name: 'Main' })).getByRole('link', { name: 'Tasks' }))

    expect(await screen.findByText('Book dentist')).toBeInTheDocument()
    expect(screen.getByLabelText('Search tasks')).toHaveValue('')
  })

  it('keeps a filter picked while the search was still waiting to be sent', async () => {
    signIn()
    const api = installFakeApi({ tasks: [makeTask({ title: 'Pay rent', status: 'Pending' })] })
    renderWithProviders(<App />, { route: '/tasks' })
    await screen.findByText('Pay rent')

    await userEvent.type(screen.getByLabelText('Search tasks'), 'rent')
    await userEvent.click(screen.getByRole('radio', { name: 'Pending' }))

    await waitFor(() =>
      expect(api.callsTo('GET', '/tasks').some((c) => c.query.get('search') === 'rent')).toBe(true),
    )
    const last = api.callsTo('GET', '/tasks').at(-1)
    expect(last?.query.get('search')).toBe('rent')
    expect(last?.query.get('status')).toBe('Pending')
    expect(screen.getByRole('radio', { name: 'Pending' })).toBeChecked()
  })

  it('moves back to the last page with cards when the current page is empty', async () => {
    signIn()
    const tasks = Array.from({ length: 13 }, (_, i) => makeTask({ title: `Task ${String(i + 1).padStart(2, '0')}` }))
    installFakeApi({ tasks })
    renderWithProviders(<App />, { route: '/tasks?page=3' })

    expect(await screen.findByText('Task 13')).toBeInTheDocument()
    expect(screen.getByText('Page 2 of 2')).toBeInTheDocument()
    expect(screen.queryByText('No cards match.')).not.toBeInTheDocument()
  })
})
