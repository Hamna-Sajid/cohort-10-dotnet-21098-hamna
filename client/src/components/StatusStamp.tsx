import type { TaskStatus } from '../api/types'
import { NEXT_STATUS, STATUS_LABEL } from '../lib/format'

interface Props {
  status: TaskStatus
  /** When given, the stamp becomes a button that moves the task to the next status. */
  onAdvance?: (next: TaskStatus) => void
  disabled?: boolean
}

export function StatusStamp({ status, onAdvance, disabled }: Readonly<Props>) {
  const className = `stamp stamp--${status}`

  if (!onAdvance) {
    return <span className={className}>{STATUS_LABEL[status]}</span>
  }

  const next = NEXT_STATUS[status]
  return (
    <button
      type="button"
      className={className}
      onClick={() => onAdvance(next)}
      disabled={disabled}
      title={`Mark as ${STATUS_LABEL[next].toLowerCase()}`}
      aria-label={`Status: ${STATUS_LABEL[status]}. Mark as ${STATUS_LABEL[next].toLowerCase()}`}
    >
      {STATUS_LABEL[status]}
    </button>
  )
}

export function LateStamp() {
  return <span className="stamp stamp--late">Late</span>
}
