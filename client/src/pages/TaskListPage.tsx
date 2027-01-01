import { useEffect, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { tasksApi } from '../api/endpoints'
import { useCategories, useSetTaskStatus, useTasks, useUsers } from '../api/hooks'
import { TASK_PRIORITIES, type ExportFormat, type Task, type TaskQuery, type TaskStatus } from '../api/types'
import { useAuth } from '../auth/useAuth'
import { Pagination } from '../components/Pagination'
import { EmptyState, ErrorNotice, Loading } from '../components/States'
import { TaskCard } from '../components/TaskCard'
import { saveFile } from '../lib/download'
import { pluralize, STATUS_LABEL } from '../lib/format'
import { useDocumentTitle } from '../lib/useDocumentTitle'
import { hasActiveFilters, queryFromParams, SORT_OPTIONS } from './taskListParams'

const STATUS_FILTERS: { value: '' | TaskStatus; label: string }[] = [
  { value: '', label: 'All' },
  { value: 'Pending', label: STATUS_LABEL.Pending },
  { value: 'InProgress', label: STATUS_LABEL.InProgress },
  { value: 'Completed', label: STATUS_LABEL.Completed },
]

export function TaskListPage() {
  useDocumentTitle('Tasks')
  const { isAdmin } = useAuth()
  const [params, setParams] = useSearchParams()
  const query = queryFromParams(params)

  const tasks = useTasks(query)
  const categories = useCategories()
  const users = useUsers(isAdmin)
  const setStatus = useSetTaskStatus()

  /**
   * Changes filters in the URL; any filter change sends you back to page 1. Uses the
   * functional form so delayed (debounced) updates never overwrite newer filters.
   */
  function update(changes: Record<string, string | undefined>, resetPage = true) {
    setParams(
      (previous) => {
        const next = new URLSearchParams(previous)
        for (const [key, value] of Object.entries(changes)) {
          if (value) next.set(key, value)
          else next.delete(key)
        }
        if (resetPage) next.delete('page')
        return next
      },
      { replace: true },
    )
  }

  // The delayed search runs the latest update, not the one from the render where the user typed:
  // that older closure holds older search params and would undo filters picked meanwhile.
  const latestUpdate = useRef(update)
  useEffect(() => {
    latestUpdate.current = update
  })

  // Search is typed locally and pushed to the URL once the user pauses typing.
  const urlSearch = query.search ?? ''
  const [search, setSearch] = useState(urlSearch)
  const searchTimer = useRef<number | undefined>(undefined)
  useEffect(() => () => window.clearTimeout(searchTimer.current), [])

  // The URL can change the search from outside (the Tasks link, back/forward): the box follows it.
  // When the change came from our own debounce the box already matches, so typing is not disturbed.
  const [syncedSearch, setSyncedSearch] = useState(urlSearch)
  if (syncedSearch !== urlSearch) {
    setSyncedSearch(urlSearch)
    if (search.trim() !== urlSearch) setSearch(urlSearch)
  }
  // ...and keystrokes still waiting from before that change are dropped, so they cannot bring
  // the old search back.
  useEffect(() => window.clearTimeout(searchTimer.current), [urlSearch])

  function handleSearchChange(value: string) {
    setSearch(value)
    window.clearTimeout(searchTimer.current)
    searchTimer.current = window.setTimeout(() => latestUpdate.current({ search: value.trim() }), 350)
  }

  // A page can empty out under the user (the last card on it changed status or was deleted) while
  // earlier pages still hold matches: move to the last page that has any, keeping the filters.
  const lastPage = tasks.data?.totalPages ?? 0
  const pastTheEnd =
    tasks.data !== undefined &&
    !tasks.isPlaceholderData &&
    tasks.data.items.length === 0 &&
    tasks.data.totalCount > 0 &&
    (query.page ?? 1) > lastPage
  useEffect(() => {
    if (pastTheEnd) latestUpdate.current({ page: lastPage > 1 ? String(lastPage) : undefined }, false)
  }, [pastTheEnd, lastPage])

  function clearFilters() {
    window.clearTimeout(searchTimer.current)
    setSearch('')
    setParams(new URLSearchParams(), { replace: true })
  }

  const handleStatusChange = (task: Task, status: TaskStatus) => setStatus.mutate({ id: task.id, status })
  const sortValue = `${query.sortBy}:${query.sortDescending ? 'desc' : 'asc'}`
  const filtered = hasActiveFilters(query)

  function renderResults() {
    if (tasks.isPending) return <Loading label="Fetching cards" />
    if (tasks.isError) return <ErrorNotice error={tasks.error} />
    if (pastTheEnd) return <Loading label="Fetching cards" />
    if (tasks.data.items.length === 0 && filtered) {
      return (
        <EmptyState
          title="No cards match."
          action={
            <button type="button" className="btn" onClick={clearFilters}>
              Clear filters
            </button>
          }
        >
          Try a different word or loosen a filter.
        </EmptyState>
      )
    }
    if (tasks.data.items.length === 0) {
      return (
        <EmptyState
          title="Nothing written down yet."
          action={
            <Link to="/tasks/new" className="btn btn--primary">
              Write the first entry
            </Link>
          }
        >
          Your tasks will appear here as index cards.
        </EmptyState>
      )
    }
    return (
      <>
        {/* role="list" restores list semantics that Safari drops when list-style is none. */}
        <ul className="card-grid" role="list" /* NOSONAR */>
          {tasks.data.items.map((task, index) => (
            <li key={task.id} style={{ listStyle: 'none' }}>
              <TaskCard
                task={task}
                index={index}
                showAssignee={isAdmin}
                onStatusChange={handleStatusChange}
                busy={setStatus.isPending && setStatus.variables?.id === task.id}
              />
            </li>
          ))}
        </ul>
        <Pagination
          page={tasks.data.page}
          totalPages={tasks.data.totalPages}
          onPageChange={(page) => update({ page: page > 1 ? String(page) : undefined }, false)}
        />
      </>
    )
  }

  return (
    <div className="page">
      <header className="page-head">
        <div>
          <span className="eyebrow">{isAdmin ? 'Every task, every person' : 'Your tasks'}</span>
          <h1 className="display">
            The <em>ledger</em>
          </h1>
        </div>
        <div className="page-head__actions">
          <ExportControls query={query} />
          <Link to="/tasks/import" className="btn btn--ghost">
            Import
          </Link>
          <Link to="/tasks/new" className="btn btn--primary">
            + New entry
          </Link>
        </div>
      </header>

      <section className="filters" aria-label="Search and filters">
        <div className="filters__search">
          <label className="sr-only" htmlFor="task-search">
            Search tasks
          </label>
          <input
            id="task-search"
            className="input filters__search-input"
            type="search"
            placeholder="Search titles and notes…"
            value={search}
            onChange={(e) => handleSearchChange(e.target.value)}
          />
        </div>

        <fieldset className="segmented" aria-label="Status">
          {STATUS_FILTERS.map((option) => (
            <label key={option.label}>
              <input
                type="radio"
                name="status"
                checked={(query.status ?? '') === option.value}
                onChange={() => update({ status: option.value })}
              />
              <span>{option.label}</span>
            </label>
          ))}
        </fieldset>

        <div className="filters__row">
          <label className="filters__select">
            <span className="field__label">Priority</span>
            <select
              className="select"
              value={query.priority ?? ''}
              onChange={(e) => update({ priority: e.target.value })}
            >
              <option value="">Any</option>
              {TASK_PRIORITIES.map((p) => (
                <option key={p} value={p}>
                  {p}
                </option>
              ))}
            </select>
          </label>

          <label className="filters__select">
            <span className="field__label">Category</span>
            <select
              className="select"
              value={query.categoryId ?? ''}
              onChange={(e) => update({ categoryId: e.target.value })}
            >
              <option value="">Any</option>
              {categories.data?.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </select>
          </label>

          {isAdmin && (
            <label className="filters__select">
              <span className="field__label">Assigned to</span>
              <select
                className="select"
                value={query.assignedToId ?? ''}
                onChange={(e) => update({ assignedToId: e.target.value })}
              >
                <option value="">Anyone</option>
                {users.data?.map((u) => (
                  <option key={u.id} value={u.id}>
                    {u.fullName}
                  </option>
                ))}
              </select>
            </label>
          )}

          <label className="filters__select">
            <span className="field__label">Order</span>
            <select
              className="select"
              value={sortValue}
              onChange={(e) => {
                const option = SORT_OPTIONS.find((o) => o.value === e.target.value)
                if (option) update({ sortBy: option.sortBy, sortDescending: String(option.desc) })
              }}
            >
              {SORT_OPTIONS.map((o) => (
                <option key={o.value} value={o.value}>
                  {o.label}
                </option>
              ))}
            </select>
          </label>

          <label className="toggle filters__toggle">
            <input
              type="checkbox"
              checked={query.overdue === true}
              onChange={(e) => update({ overdue: e.target.checked ? 'true' : undefined })}
            />
            <span>Overdue only</span>
          </label>
        </div>
      </section>

      <div className="results-bar" aria-live="polite">
        <span className="pager__info">
          {tasks.data ? pluralize(tasks.data.totalCount, 'entry', 'entries') : '…'}
          {tasks.isFetching && !tasks.isPending && ' · updating'}
        </span>
        {filtered && (
          <button type="button" className="btn btn--ghost" onClick={clearFilters}>
            Clear filters ×
          </button>
        )}
      </div>

      {setStatus.isError && <ErrorNotice error={setStatus.error} />}

      {renderResults()}
    </div>
  )
}

/** Downloads the tasks matching the current filters, in the current order. */
function ExportControls({ query }: Readonly<{ query: TaskQuery }>) {
  const [busy, setBusy] = useState<ExportFormat>()
  const [error, setError] = useState<unknown>()

  async function download(format: ExportFormat) {
    setBusy(format)
    setError(undefined)
    try {
      const file = await tasksApi.exportFile(query, format)
      saveFile(file.blob, file.fileName)
    } catch (e) {
      setError(e)
    } finally {
      setBusy(undefined)
    }
  }

  return (
    <fieldset className="export" aria-label="Export these tasks">
      <span className="export__label">Export</span>
      {(['csv', 'json'] as const).map((format) => (
        <button
          key={format}
          type="button"
          className="export__btn"
          disabled={busy !== undefined}
          onClick={() => void download(format)}
          aria-label={`Export as ${format.toUpperCase()}`}
        >
          {busy === format ? '…' : format.toUpperCase()}
        </button>
      ))}
      {error !== undefined && (
        <span className="field__error export__error" role="alert">
          {error instanceof Error ? error.message : 'Export failed.'}
        </span>
      )}
    </fieldset>
  )
}
