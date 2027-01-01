import { useState, type CSSProperties, type SubmitEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ApiError } from '../api/client'
import { useCategories, useCreateTask, useTask, useUpdateTask, useUsers } from '../api/hooks'
import { TASK_PRIORITIES, TASK_STATUSES, type Task, type TaskInput } from '../api/types'
import { useAuth } from '../auth/useAuth'
import { Field } from '../components/Field'
import { PriorityMarks } from '../components/PriorityMarks'
import { ErrorNotice, Loading } from '../components/States'
import { fromLocalInput, STATUS_LABEL, toLocalInput } from '../lib/format'
import { useDocumentTitle } from '../lib/useDocumentTitle'

export const TITLE_MAX = 200
export const DESCRIPTION_MAX = 4000

/** Create (/tasks/new) and edit (/tasks/:id/edit) share one form. */
export function TaskFormPage() {
  const { id } = useParams()
  const existing = useTask(id)

  if (id && existing.isPending) {
    return (
      <div className="page">
        <Loading label="Opening card" />
      </div>
    )
  }
  // Only when nothing loaded: a failed background refetch keeps the old data, and swapping the
  // form for an error then would throw away the user's unsaved edits.
  if (id && existing.isError && !existing.data) {
    return (
      <div className="page">
        <ErrorNotice error={existing.error} />
      </div>
    )
  }

  // Keyed so switching between tasks resets the form state.
  return <TaskForm key={id ?? 'new'} task={existing.data} />
}

function initialInput(task: Task | undefined, currentUserId: string | undefined): TaskInput {
  return {
    title: task?.title ?? '',
    description: task?.description ?? '',
    priority: task?.priority ?? 'Medium',
    status: task?.status ?? 'Pending',
    dueDate: task?.dueDate ?? null,
    categoryId: task?.category?.id ?? null,
    assignedToId: task?.assignedTo.id ?? currentUserId ?? null,
  }
}

function TaskForm({ task }: Readonly<{ task: Task | undefined }>) {
  const editing = Boolean(task)
  useDocumentTitle(editing ? 'Edit entry' : 'New entry')
  const navigate = useNavigate()
  const { user, isAdmin } = useAuth()
  const categories = useCategories()
  const users = useUsers(isAdmin)
  const create = useCreateTask()
  const update = useUpdateTask(task?.id ?? '')

  const [input, setInput] = useState<TaskInput>(() => initialInput(task, user?.id))
  const [titleError, setTitleError] = useState<string>()
  const mutation = editing ? update : create
  const serverError = mutation.error instanceof ApiError ? mutation.error : null

  const set = <K extends keyof TaskInput>(key: K, value: TaskInput[K]) => setInput((prev) => ({ ...prev, [key]: value }))

  const submitLabel = editing ? 'Save changes' : 'Add to ledger'

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    const title = input.title.trim()
    if (!title) {
      setTitleError('Give the task a title.')
      return
    }
    setTitleError(undefined)

    const payload: TaskInput = {
      ...input,
      title,
      description: input.description?.trim() || null,
      // Only admins may choose an assignee; for everyone else the server assigns to them.
      assignedToId: isAdmin ? input.assignedToId : undefined,
    }

    try {
      const saved = await mutation.mutateAsync(payload)
      void navigate(`/tasks/${saved.id}`, { replace: editing })
    } catch {
      // Errors are rendered from mutation.error below.
    }
  }

  return (
    <div className="page">
      <Link to={task ? `/tasks/${task.id}` : '/tasks'} className="link detail__back">
        ← {task ? 'Back to card' : 'All tasks'}
      </Link>

      <form className="entry-form" onSubmit={handleSubmit} noValidate>
        <span className="eyebrow">{editing ? 'Revising an entry' : 'A new entry'}</span>

        <Field label="Title" error={titleError ?? serverError?.field('title')}>
          {(props) => (
            <input
              {...props}
              className="input input--headline"
              placeholder="What needs doing?"
              maxLength={TITLE_MAX}
              value={input.title}
              onChange={(e) => set('title', e.target.value)}
            />
          )}
        </Field>

        <div className="entry-form__grid">
          <div className="stack" style={{ '--stack-gap': '1.75rem' } as CSSProperties}>
            <Field
              label="Notes"
              hint={`${(input.description ?? '').length} / ${DESCRIPTION_MAX}`}
              error={serverError?.field('description')}
            >
              {(props) => (
                <textarea
                  {...props}
                  className="textarea textarea--lined"
                  maxLength={DESCRIPTION_MAX}
                  placeholder="Details, links, the first step…"
                  value={input.description ?? ''}
                  onChange={(e) => set('description', e.target.value)}
                />
              )}
            </Field>

            <fieldset className="field entry-form__fieldset">
              <legend className="field__label">Category</legend>
              <div className="chips">
                <label className="chip">
                  <input
                    type="radio"
                    name="category"
                    checked={input.categoryId === null}
                    onChange={() => set('categoryId', null)}
                  />
                  <span>None</span>
                </label>
                {categories.data?.map((c) => (
                  <label key={c.id} className="chip">
                    <input
                      type="radio"
                      name="category"
                      checked={input.categoryId === c.id}
                      onChange={() => set('categoryId', c.id)}
                    />
                    <span>
                      <i className="dot" style={{ '--dot': c.color } as CSSProperties} aria-hidden="true" />
                      {c.name}
                    </span>
                  </label>
                ))}
              </div>
              {serverError?.field('categoryId') && <span className="field__error">{serverError.field('categoryId')}</span>}
            </fieldset>
          </div>

          <div className="stack entry-form__side" style={{ '--stack-gap': '1.75rem' } as CSSProperties}>
            <fieldset className="field entry-form__fieldset">
              <legend className="field__label">Priority</legend>
              <div className="segmented segmented--stacked">
                {TASK_PRIORITIES.map((p) => (
                  <label key={p}>
                    <input type="radio" name="priority" checked={input.priority === p} onChange={() => set('priority', p)} />
                    <span>
                      <PriorityMarks priority={p} showLabel={false} />
                      {p}
                    </span>
                  </label>
                ))}
              </div>
            </fieldset>

            <fieldset className="field entry-form__fieldset">
              <legend className="field__label">Status</legend>
              <div className="segmented">
                {TASK_STATUSES.map((s) => (
                  <label key={s}>
                    <input type="radio" name="status" checked={input.status === s} onChange={() => set('status', s)} />
                    <span>{STATUS_LABEL[s]}</span>
                  </label>
                ))}
              </div>
            </fieldset>

            <Field label="Due" error={serverError?.field('dueDate')} hint="Optional. Your local time.">
              {(props) => (
                <div className="entry-form__due">
                  <input
                    {...props}
                    className="input"
                    type="datetime-local"
                    value={toLocalInput(input.dueDate)}
                    onChange={(e) => set('dueDate', fromLocalInput(e.target.value))}
                  />
                  {input.dueDate && (
                    <button type="button" className="btn btn--ghost" onClick={() => set('dueDate', null)}>
                      Clear
                    </button>
                  )}
                </div>
              )}
            </Field>

            {isAdmin ? (
              <Field label="Assigned to" error={serverError?.field('assignedToId')}>
                {(props) => (
                  <select
                    {...props}
                    className="select"
                    value={input.assignedToId ?? ''}
                    onChange={(e) => set('assignedToId', e.target.value || null)}
                  >
                    {users.data?.map((u) => (
                      <option key={u.id} value={u.id}>
                        {u.fullName}
                        {u.id === user?.id ? ' (you)' : ''}
                      </option>
                    ))}
                  </select>
                )}
              </Field>
            ) : (
              <p className="field__hint">This task will be assigned to you.</p>
            )}
          </div>
        </div>

        {serverError && Object.keys(serverError.fieldErrors).length === 0 && <ErrorNotice error={serverError} />}

        <div className="entry-form__actions">
          <button type="submit" className="btn btn--primary" disabled={mutation.isPending}>
            {mutation.isPending ? 'Saving…' : submitLabel}
          </button>
          <Link to={task ? `/tasks/${task.id}` : '/tasks'} className="btn btn--ghost">
            Cancel
          </Link>
        </div>
      </form>
    </div>
  )
}
