import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { App } from '../App'
import { installFakeApi, makeTask, problem, signIn } from '../test/fakeApi'
import { renderWithProviders } from '../test/renderApp'

afterEach(() => vi.restoreAllMocks())

describe('task detail', () => {
  it('shows the task with its facts', async () => {
    signIn()
    const task = makeTask({ title: 'Renew passport', priority: 'Critical', isOverdue: true })
    installFakeApi({ tasks: [task] })
    renderWithProviders(<App />, { route: `/tasks/${task.id}` })

    expect(await screen.findByRole('heading', { name: 'Renew passport' })).toBeInTheDocument()
    expect(screen.getByText('Numbers from finance first.')).toBeInTheDocument()
    expect(screen.getByText('Late')).toBeInTheDocument()
    const facts = screen.getByRole('complementary', { name: 'Details' })
    expect(within(facts).getByText('Critical')).toBeInTheDocument()
    expect(within(facts).getAllByText('Sara Khan')).toHaveLength(2) // assignee and author
    expect(screen.getByRole('link', { name: 'Edit' })).toHaveAttribute('href', `/tasks/${task.id}/edit`)
    expect(document.title).toContain('Renew passport')
  })

  it('moves the task to another status', async () => {
    signIn()
    const task = makeTask({ status: 'Pending' })
    const api = installFakeApi({ tasks: [task] })
    renderWithProviders(<App />, { route: `/tasks/${task.id}` })

    const statuses = await screen.findByRole('radiogroup')
    await userEvent.click(within(statuses).getByLabelText('Completed'))

    await waitFor(() => expect(within(statuses).getByLabelText('Completed')).toBeChecked())
    expect(api.callsTo('PATCH', `/tasks/${task.id}/status`)[0].body).toEqual({ status: 'Completed' })
  })

  it('asks before deleting, and can be talked out of it', async () => {
    signIn()
    const task = makeTask()
    const api = installFakeApi({ tasks: [task] })
    renderWithProviders(<App />, { route: `/tasks/${task.id}` })

    await userEvent.click(await screen.findByRole('button', { name: 'Delete' }))
    await userEvent.click(screen.getByRole('button', { name: 'Keep' }))

    expect(screen.getByRole('button', { name: 'Delete' })).toBeInTheDocument()
    expect(api.callsTo('DELETE', `/tasks/${task.id}`)).toHaveLength(0)
  })

  it('deletes after confirmation and returns to the list', async () => {
    signIn()
    const task = makeTask({ title: 'Throw away' })
    const api = installFakeApi({ tasks: [task] })
    renderWithProviders(<App />, { route: `/tasks/${task.id}` })

    await userEvent.click(await screen.findByRole('button', { name: 'Delete' }))
    await userEvent.click(screen.getByRole('button', { name: 'Yes, delete' }))

    expect(await screen.findByText('Nothing written down yet.')).toBeInTheDocument()
    expect(api.callsTo('DELETE', `/tasks/${task.id}`)).toHaveLength(1)
  })

  it('stays on the card and explains when deleting fails', async () => {
    signIn()
    const task = makeTask({ title: 'Stubborn' })
    const api = installFakeApi({ tasks: [task] })
    api.on('DELETE', /^\/tasks\//, () => problem(500, 'Could not delete right now.'))
    renderWithProviders(<App />, { route: `/tasks/${task.id}` })

    await userEvent.click(await screen.findByRole('button', { name: 'Delete' }))
    await userEvent.click(screen.getByRole('button', { name: 'Yes, delete' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not delete right now.')
    expect(screen.getByRole('heading', { name: 'Stubborn' })).toBeInTheDocument()
  })

  it('reports a missing task with a way back', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/tasks/does-not-exist' })

    expect(await screen.findByRole('alert')).toHaveTextContent('Task was not found.')
    expect(screen.getByRole('link', { name: /Back to all tasks/ })).toHaveAttribute('href', '/tasks')
  })
})
