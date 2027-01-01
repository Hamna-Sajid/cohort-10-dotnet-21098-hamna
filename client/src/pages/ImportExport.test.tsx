import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fileNameFrom } from '../api/client'
import { App } from '../App'
import { saveFile } from '../lib/download'
import { admin, installFakeApi, makeTask, problem, signIn } from '../test/fakeApi'
import { renderWithProviders } from '../test/renderApp'

vi.mock('../lib/download', () => ({ saveFile: vi.fn() }))

beforeEach(() => vi.mocked(saveFile).mockClear())
afterEach(() => vi.restoreAllMocks())

const csvFile = (content = 'Title\nOne\nTwo\n', name = 'tasks.csv') => new File([content], name, { type: 'text/csv' })

describe('export', () => {
  it('downloads the current filtered list in the chosen format', async () => {
    signIn()
    const api = installFakeApi({ tasks: [makeTask({ title: 'Pay rent', status: 'Pending' })] })
    renderWithProviders(<App />, { route: '/tasks?status=Pending&sortBy=Title&sortDescending=false&page=2' })
    await screen.findByRole('group', { name: 'Export these tasks' })

    await userEvent.click(screen.getByRole('button', { name: 'Export as CSV' }))

    await waitFor(() => expect(saveFile).toHaveBeenCalledTimes(1))
    const [blob, name] = vi.mocked(saveFile).mock.calls[0]
    expect(name).toBe('tasks-2026-12-06.csv')
    expect(await blob.text()).toBe('Title\r\n')
    const call = api.callsTo('GET', '/tasks/export')[0]
    expect(Object.fromEntries(call.query)).toEqual({ status: 'Pending', sortBy: 'Title', sortDescending: 'false', format: 'csv' })
    expect(call.authorization).toBe('Bearer test-token')
  })

  it('offers JSON too', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/tasks' })

    await userEvent.click(await screen.findByRole('button', { name: 'Export as JSON' }))

    await waitFor(() => expect(vi.mocked(saveFile).mock.calls[0]?.[1]).toBe('tasks-2026-12-06.json'))
  })

  it('explains a failed export', async () => {
    signIn()
    const api = installFakeApi()
    api.on('GET', /^\/tasks\/export$/, () => problem(400, 'More than 10000 tasks match. Narrow the filters and export again.'))
    renderWithProviders(<App />, { route: '/tasks' })

    await userEvent.click(await screen.findByRole('button', { name: 'Export as CSV' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('More than 10000 tasks match.')
    expect(saveFile).not.toHaveBeenCalled()
  })

  it('reads the file name from Content-Disposition', () => {
    expect(fileNameFrom("attachment; filename=a.csv; filename*=UTF-8''t%C3%A2ches.csv")).toBe('tâches.csv')
    expect(fileNameFrom('attachment; filename="report 1.json"')).toBe('report 1.json')
    expect(fileNameFrom(null)).toBeUndefined()
  })
})

describe('import page', () => {
  it('is reachable from the task list', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/tasks' })

    await userEvent.click(await screen.findByRole('link', { name: 'Import' }))

    expect(screen.getByRole('heading', { name: 'File a stack' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Import tasks' })).toBeDisabled()
  })

  it('uploads the chosen file and reports how many tasks were filed', async () => {
    signIn()
    const api = installFakeApi()
    renderWithProviders(<App />, { route: '/tasks/import' })

    await userEvent.upload(screen.getByLabelText(/Drop a .csv or .json file here/), csvFile())
    expect(screen.getByText('tasks.csv')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Import tasks' }))

    expect(await screen.findByText('2 tasks filed.')).toBeInTheDocument()
    const body = api.callsTo('POST', '/tasks/import')[0].body
    expect(body).toBeInstanceOf(FormData)
    expect(((body as FormData).get('file') as File).name).toBe('tasks.csv')
    expect(screen.getByRole('link', { name: /See them in the ledger/ })).toHaveAttribute('href', '/tasks')
  })

  it('rejects other file types before uploading', async () => {
    signIn()
    const api = installFakeApi()
    renderWithProviders(<App />, { route: '/tasks/import' })

    await userEvent.upload(screen.getByLabelText(/Drop a .csv or .json file here/), csvFile('x', 'tasks.xlsx'), { applyAccept: false })

    expect(screen.getByRole('alert')).toHaveTextContent('Choose a .csv or .json file.')
    expect(screen.getByRole('button', { name: 'Import tasks' })).toBeDisabled()
    expect(api.callsTo('POST', '/tasks/import')).toHaveLength(0)
  })

  it('lists every rejected row and says nothing was imported', async () => {
    signIn()
    const api = installFakeApi()
    api.on('POST', /^\/tasks\/import$/, () =>
      problem(400, 'One or more validation errors occurred.', {
        'Row 3': ['Title is required.', "Priority 'Urgent' is not one of: Low, Medium, High, Critical."],
        'Row 7': ["Category 'Hobbies' does not exist."],
      }),
    )
    renderWithProviders(<App />, { route: '/tasks/import' })

    await userEvent.upload(screen.getByLabelText(/Drop a .csv or .json file here/), csvFile())
    await userEvent.click(screen.getByRole('button', { name: 'Import tasks' }))

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Nothing was imported.')
    const items = within(alert).getAllByRole('listitem').map((li) => li.textContent)
    expect(items).toEqual([
      "Row 3 Title is required. Priority 'Urgent' is not one of: Low, Medium, High, Critical.",
      "Row 7 Category 'Hobbies' does not exist.",
    ])
  })

  it('shows a whole-file problem next to the tray', async () => {
    signIn()
    const api = installFakeApi()
    api.on('POST', /^\/tasks\/import$/, () =>
      problem(400, 'One or more validation errors occurred.', { file: ['The first line must be a header with at least a Title column.'] }),
    )
    renderWithProviders(<App />, { route: '/tasks/import' })

    await userEvent.upload(screen.getByLabelText(/Drop a .csv or .json file here/), csvFile())
    await userEvent.click(screen.getByRole('button', { name: 'Import tasks' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('The first line must be a header with at least a Title column.')
  })

  it('offers a template to start from', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/tasks/import' })

    await userEvent.click(screen.getByRole('button', { name: 'Download a CSV template' }))

    const [blob, name] = vi.mocked(saveFile).mock.calls[0]
    expect(name).toBe('tasks-template.csv')
    expect((await blob.text()).split('\r\n')[0]).toBe('Title,Description,Status,Priority,DueDate,Category,AssignedTo')
  })

  it('tells users their imports are theirs, and admins they can assign by email', () => {
    signIn()
    installFakeApi()
    const { unmount } = renderWithProviders(<App />, { route: '/tasks/import' })
    expect(screen.getByText(/tasks you import are yours/)).toBeInTheDocument()
    unmount()

    localStorage.clear()
    signIn(admin)
    renderWithProviders(<App />, { route: '/tasks/import' })
    expect(screen.getByText('Email of any user. Empty means you.')).toBeInTheDocument()
  })
})

describe('import: one upload at a time', () => {
  it('cannot start a second upload, or change the file, while one is running', async () => {
    signIn()
    const api = installFakeApi()
    // Hold the upload open until the test lets it finish; every other call behaves as usual.
    let release: () => void = () => {}
    const held = new Promise<void>((resolve) => (release = resolve))
    const fake = api.fetchMock.getMockImplementation()
    api.fetchMock.mockImplementation(async (input, init) => {
      if (init?.method === 'POST' && String(input).endsWith('/tasks/import')) await held
      return fake!(input, init)
    })
    renderWithProviders(<App />, { route: '/tasks/import' })
    const picker = screen.getByLabelText(/Drop a .csv or .json file here/)

    await userEvent.upload(picker, csvFile())
    await userEvent.click(screen.getByRole('button', { name: 'Import tasks' }))

    expect(screen.getByRole('button', { name: 'Filing…' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Clear' })).toBeDisabled()
    expect(picker).toBeDisabled()

    release()
    expect(await screen.findByText('2 tasks filed.')).toBeInTheDocument()
    expect(api.callsTo('POST', '/tasks/import')).toHaveLength(1)
  })

  it('accepts the same file again after a rejected drop', async () => {
    signIn()
    installFakeApi()
    renderWithProviders(<App />, { route: '/tasks/import' })
    const picker = screen.getByLabelText<HTMLInputElement>(/Drop a .csv or .json file here/)
    const tray = picker.closest('label') as HTMLElement

    await userEvent.upload(picker, csvFile())
    fireEvent.drop(tray, { dataTransfer: { files: [new File(['x'], 'notes.txt', { type: 'text/plain' })] } })

    expect(screen.getByRole('alert')).toHaveTextContent('Choose a .csv or .json file.')
    expect(picker.value).toBe('') // so picking tasks.csv again fires a change event
    await userEvent.upload(picker, csvFile())
    expect(screen.getByText('tasks.csv')).toBeInTheDocument()
  })
})
