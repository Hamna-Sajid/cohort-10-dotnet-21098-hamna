import type { CSSProperties } from 'react'
import { Link } from 'react-router'
import type { Task } from '../api/types'
import { relativeDay } from '../lib/format'
import { PriorityMarks } from './PriorityMarks'
import { LateStamp, StatusStamp } from './StatusStamp'

/** A compact, ruled row, like a line in an accounts book. */
export function LedgerRow({ task, showAssignee = false }: Readonly<{ task: Task; showAssignee?: boolean }>) {
  const due = task.dueDate ? new Date(task.dueDate) : null

  return (
    <li className="ledger-row">
      <span className="ledger-row__date" aria-label={due ? `Due ${relativeDay(task.dueDate ?? '')}` : 'No due date'}>
        {due ? (
          <>
            <b>{due.toLocaleDateString('en-GB', { day: '2-digit' })}</b>
            {due.toLocaleDateString('en-GB', { month: 'short' })}
          </>
        ) : (
          <b>—</b>
        )}
      </span>
      <span className="ledger-row__body">
        <Link to={`/tasks/${task.id}`} className="ledger-row__title">
          {task.title}
        </Link>
        <span className="ledger-row__meta">
          <span className="dot" style={{ '--dot': task.category?.color } as CSSProperties} aria-hidden="true" />
          {task.category?.name ?? 'Uncategorised'}
          {showAssignee && <> · {task.assignedTo.fullName}</>}
          {due && <> · {relativeDay(task.dueDate ?? '')}</>}
        </span>
      </span>
      <span className="ledger-row__end">
        <PriorityMarks priority={task.priority} showLabel={false} />
        {task.isOverdue ? <LateStamp /> : <StatusStamp status={task.status} />}
      </span>
    </li>
  )
}
