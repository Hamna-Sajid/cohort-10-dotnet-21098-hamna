import type { CSSProperties } from 'react'
import { Link } from 'react-router'
import type { Task, TaskStatus } from '../api/types'
import { formatDate, initials, relativeDay } from '../lib/format'
import { CategoryLabel } from './CategoryLabel'
import { PriorityMarks } from './PriorityMarks'
import { LateStamp, StatusStamp } from './StatusStamp'

interface Props {
  task: Task
  index?: number
  showAssignee?: boolean
  onStatusChange?: (task: Task, status: TaskStatus) => void
  busy?: boolean
}

export function TaskCard({ task, index = 0, showAssignee = false, onStatusChange, busy }: Readonly<Props>) {
  const done = task.status === 'Completed'
  const style = { '--cat': task.category?.color, '--i': index } as CSSProperties

  return (
    <article className={`index-card${done ? ' index-card--done' : ''}`} style={style}>
      <div className="index-card__top">
        <CategoryLabel category={task.category} />
        <PriorityMarks priority={task.priority} showLabel={false} />
      </div>

      <Link to={`/tasks/${task.id}`} className="index-card__title">
        {task.title}
      </Link>
      {task.description && <p className="index-card__excerpt">{task.description}</p>}

      <div className="index-card__foot">
        <span className="index-card__due">
          {task.dueDate ? (
            <time dateTime={task.dueDate} title={relativeDay(task.dueDate)}>
              Due {formatDate(task.dueDate)}
            </time>
          ) : (
            <span className="muted">No due date</span>
          )}
        </span>
        <span style={{ display: 'inline-flex', gap: '0.5rem', alignItems: 'center' }}>
          {task.isOverdue && <LateStamp />}
          <StatusStamp
            status={task.status}
            onAdvance={onStatusChange ? (next) => onStatusChange(task, next) : undefined}
            disabled={busy}
          />
        </span>
        {showAssignee && (
          <span className="assignee" title={`Assigned to ${task.assignedTo.fullName}`}>
            <span className="avatar" aria-hidden="true">
              {initials(task.assignedTo.fullName)}
            </span>
            {task.assignedTo.fullName}
          </span>
        )}
      </div>
    </article>
  )
}
