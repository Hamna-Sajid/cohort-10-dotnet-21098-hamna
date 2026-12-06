import type { TaskPriority } from '../api/types'
import { PRIORITY_LEVEL } from '../lib/format'

export function PriorityMarks({ priority, showLabel = true }: Readonly<{ priority: TaskPriority; showLabel?: boolean }>) {
  const level = PRIORITY_LEVEL[priority]
  return (
    <span className={`marks marks--${priority}`} role="img" aria-label={`${priority} priority`}>
      {[1, 2, 3, 4].map((n) => (
        <i key={n} className={n <= level ? 'on' : undefined} />
      ))}
      {showLabel && (
        <span className="marks__label" aria-hidden="true">
          {priority}
        </span>
      )}
    </span>
  )
}
