import { useState, type CSSProperties } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { useDeleteTask, useSetTaskStatus, useTask } from '../api/hooks'
import { TASK_STATUSES } from '../api/types'
import { useAuth } from '../auth/useAuth'
import { PriorityMarks } from '../components/PriorityMarks'
import { ErrorNotice, Loading } from '../components/States'
import { LateStamp, StatusStamp } from '../components/StatusStamp'
import { formatDate, formatDateTime, relativeDay, STATUS_LABEL } from '../lib/format'
import { useDocumentTitle } from '../lib/useDocumentTitle'

export function TaskDetailPage() {
  const { id } = useParams()
  const navigate = useNavigate()
  const { isAdmin } = useAuth()
  const task = useTask(id)
  const setStatus = useSetTaskStatus()
  const remove = useDeleteTask()
  const [confirming, setConfirming] = useState(false)
  useDocumentTitle(task.data?.title ?? 'Task')

  if (task.isPending) {
    return (
      <div className="page">
        <Loading label="Opening card" />
      </div>
    )
  }

  if (task.isError) {
    return (
      <div className="page stack">
        <ErrorNotice error={task.error} />
        <Link to="/tasks" className="link">
          ← Back to all tasks
        </Link>
      </div>
    )
  }

  const t = task.data
  const accent = { '--cat': t.category?.color ?? 'var(--ink-3)' } as CSSProperties

  async function handleDelete() {
    try {
      await remove.mutateAsync(t.id)
      navigate('/tasks', { replace: true })
    } catch {
      // Shown from remove.error below; stay on the card so the user can retry.
    }
  }

  return (
    <div className="page detail" style={accent}>
      <Link to="/tasks" className="link detail__back">
        ← All tasks
      </Link>

      <header className="detail__head">
        <span className="eyebrow detail__category">
          <span className="dot" style={{ '--dot': t.category?.color } as CSSProperties} aria-hidden="true" />
          {t.category?.name ?? 'Uncategorised'}
        </span>
        <h1 className={`display detail__title${t.status === 'Completed' ? ' detail__title--done' : ''}`}>{t.title}</h1>
        <div className="detail__stamps">
          <StatusStamp status={t.status} />
          {t.isOverdue && <LateStamp />}
          <PriorityMarks priority={t.priority} />
        </div>
      </header>

      <div className="detail__grid">
        <section className="detail__notes" aria-label="Notes">
          {t.description ? (
            <p className="detail__description">{t.description}</p>
          ) : (
            <p className="muted detail__description detail__description--empty">No notes on this card.</p>
          )}

          <div className="detail__status">
            <span className="field__label" id="status-label">
              Move to
            </span>
            <div className="segmented" role="radiogroup" aria-labelledby="status-label">
              {TASK_STATUSES.map((status) => (
                <label key={status}>
                  <input
                    type="radio"
                    name="detail-status"
                    checked={t.status === status}
                    disabled={setStatus.isPending}
                    onChange={() => setStatus.mutate({ id: t.id, status })}
                  />
                  <span>{STATUS_LABEL[status]}</span>
                </label>
              ))}
            </div>
            {setStatus.isError && <ErrorNotice error={setStatus.error} />}
          </div>
        </section>

        <aside className="detail__facts" aria-label="Details">
          <dl className="facts">
            <div>
              <dt>Due</dt>
              <dd>
                {t.dueDate ? (
                  <>
                    {formatDate(t.dueDate)} <span className="muted">({relativeDay(t.dueDate)})</span>
                  </>
                ) : (
                  '—'
                )}
              </dd>
            </div>
            <div>
              <dt>Priority</dt>
              <dd>{t.priority}</dd>
            </div>
            <div>
              <dt>Assigned to</dt>
              <dd>{t.assignedTo.fullName}</dd>
            </div>
            <div>
              <dt>Written by</dt>
              <dd>{t.createdBy.fullName}</dd>
            </div>
            <div>
              <dt>Created</dt>
              <dd>{formatDateTime(t.createdAt)}</dd>
            </div>
            <div>
              <dt>Updated</dt>
              <dd>{formatDateTime(t.updatedAt)}</dd>
            </div>
            {t.completedAt && (
              <div>
                <dt>Completed</dt>
                <dd>{formatDateTime(t.completedAt)}</dd>
              </div>
            )}
          </dl>

          <div className="detail__actions">
            <Link to={`/tasks/${t.id}/edit`} className="btn btn--primary">
              Edit
            </Link>
            {confirming ? (
              <span className="detail__confirm" role="group" aria-label="Confirm delete">
                <span className="mono">Delete for good?</span>
                <button type="button" className="btn btn--danger" onClick={handleDelete} disabled={remove.isPending}>
                  {remove.isPending ? 'Deleting…' : 'Yes, delete'}
                </button>
                <button type="button" className="btn btn--ghost" onClick={() => setConfirming(false)}>
                  Keep
                </button>
              </span>
            ) : (
              <button type="button" className="btn btn--danger" onClick={() => setConfirming(true)}>
                Delete
              </button>
            )}
          </div>
          {remove.isError && <ErrorNotice error={remove.error} />}
          {isAdmin && <p className="field__hint">As an admin you can reassign this task from Edit.</p>}
        </aside>
      </div>
    </div>
  )
}
