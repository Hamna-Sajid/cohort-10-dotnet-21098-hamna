import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { App } from '../App'
import { admin, installFakeApi, makeTask, problem, signIn } from '../test/fakeApi'
import { renderWithProviders } from '../test/renderApp'

afterEach(() => vi.restoreAllMocks())

describe('new task form', () => {
  it('asks for a title before calling the API', async () => {
    signIn()
    const api = installFakeApi()
    renderWithProviders(<App />, { route: '/tasks/new' })

    await userEvent.type(screen.getByLabelText('Title'), '   ')
    await userEvent.click(screen.getByRole('button', { name: 'Add to ledger' }))

    expect(screen.getByText('Give the task a title.')).toBeInTheDocument()
    expect(api.callsTo('POST', '/tasks')).toHaveLength(0)
  })

  it('creates the task and opens its card', async () => {
    signIn()
    const api = installFakeApi()
    renderWithProviders(<App />, { route: '/tasks/new' })

    await userEvent.type(screen.getByLabelText('Title'), '  Renew passport  ')
    await userEvent.type(screen.getByLabelText(/Notes/), 'Photos first')
    await userEvent.click(await screen.findByLabelText('Work'))
    await userEvent.click(screen.getByRole('radio', { name: /High/ }))
    await userEvent.click(screen.getByRole('button', { name: 'Add to ledger' }))

    expect(await screen.findByRole('heading', { name: 'Renew passport' })).toBeInTheDocument()
    const [post] = api.callsTo('POST', '/tasks')
    expect(post.body).toMatchObject({
      title: 'Renew passport',
      description: 'Photos first',
      priority: 'High',
      status: 'Pending',
      categoryId: 'c-work',
    })
    // Regular users never send an assignee; the server assigns the task to them.
    expect(post.body).not.toHaveProperty('assignedToId')
  })

  it('shows server validation errors next to the field', async () => {
    signIn()
    const api = installFakeApi()
    api.on('POST', /^\/tasks$/, () => problem(400, 'Validation failed', { Title: ['Title is too long.'] }))
    renderWithProviders(<App />, { route: '/tasks/new' })

    await userEvent.type(screen.getByLabelText('Title'), 'Something')
    await userEvent.click(screen.getByRole('button', { name: 'Add to ledger' }))

    expect(await screen.findByText('Title is too long.')).toBeInTheDocument()
    expect(screen.getByLabelText('Title')).toHaveAttribute('aria-invalid', 'true')
  })

  it('shows a general error when the failure is not about one field', async () => {
    signIn()
    const api = installFakeApi()
    api.on('POST', /^\/tasks$/, () => problem(403, 'Only admins can assign tasks to other users.'))
    renderWithProviders(<App />, { route: '/tasks/new' })

    await userEvent.type(screen.getByLabelText('Title'), 'Something')
    await userEvent.click(screen.getByRole('button', { name: 'Add to ledger' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Only admins can assign tasks to other users.')
  })

  it('tells regular users the task will be theirs', () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/tasks/new' })

    expect(screen.getByText('This task will be assigned to you.')).toBeInTheDocument()
    expect(screen.queryByLabelText('Assigned to')).not.toBeInTheDocument()
  })

  it('lets admins assign the task to someone else', async () => {
    signIn(admin)
    const api = installFakeApi()
    renderWithProviders(<App />, { route: '/tasks/new' })

    const assignee = screen.getByLabelText('Assigned to')
    expect(await screen.findByRole('option', { name: 'Ada Admin (you)' })).toBeInTheDocument()
    await userEvent.selectOptions(assignee, 'Sara Khan')
    await userEvent.type(screen.getByLabelText('Title'), 'Onboard Sara')
    await userEvent.click(screen.getByRole('button', { name: 'Add to ledger' }))

    await screen.findByRole('heading', { name: 'Onboard Sara' })
    expect(api.callsTo('POST', '/tasks')[0].body).toMatchObject({ assignedToId: 'u-sara' })
  })
})

describe('edit task form', () => {
  it('starts from the saved task and sends a full update', async () => {
    signIn()
    const task = makeTask({ title: 'Old title', priority: 'Low', status: 'InProgress' })
    const api = installFakeApi({ tasks: [task] })
    renderWithProviders(<App />, { route: `/tasks/${task.id}/edit` })

    const title = await screen.findByLabelText('Title')
    expect(title).toHaveValue('Old title')
    expect(screen.getByRole('radio', { name: /Low/ })).toBeChecked()

    await userEvent.clear(title)
    await userEvent.type(title, 'New title')
    await userEvent.click(screen.getByLabelText('None'))
    await userEvent.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByRole('heading', { name: 'New title' })).toBeInTheDocument()
    await waitFor(() => expect(api.callsTo('PUT', `/tasks/${task.id}`)).toHaveLength(1))
    expect(api.callsTo('PUT', `/tasks/${task.id}`)[0].body).toMatchObject({
      title: 'New title',
      priority: 'Low',
      status: 'InProgress',
      categoryId: null,
    })
  })

  it('reports a task that does not exist', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/tasks/missing/edit' })

    expect(await screen.findByRole('alert')).toHaveTextContent('Task was not found.')
  })
})
