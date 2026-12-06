import {
  TASK_PRIORITIES,
  TASK_STATUSES,
  type TaskPriority,
  type TaskQuery,
  type TaskSortField,
  type TaskStatus,
} from '../api/types'

export const PAGE_SIZE = 12

export const SORT_OPTIONS: { value: string; label: string; sortBy: TaskSortField; desc: boolean }[] = [
  { value: 'CreatedAt:desc', label: 'Newest first', sortBy: 'CreatedAt', desc: true },
  { value: 'DueDate:asc', label: 'Due soonest', sortBy: 'DueDate', desc: false },
  { value: 'Priority:desc', label: 'Highest priority', sortBy: 'Priority', desc: true },
  { value: 'UpdatedAt:desc', label: 'Recently updated', sortBy: 'UpdatedAt', desc: true },
  { value: 'Title:asc', label: 'Title A–Z', sortBy: 'Title', desc: false },
  { value: 'CreatedAt:asc', label: 'Oldest first', sortBy: 'CreatedAt', desc: false },
]

function oneOf<T extends string>(value: string | null, allowed: readonly T[]): T | undefined {
  return value !== null && (allowed as readonly string[]).includes(value) ? (value as T) : undefined
}

/** Turns URL search params into a safe API query (unknown values are ignored). */
export function queryFromParams(params: URLSearchParams): TaskQuery {
  const sortBy = oneOf(params.get('sortBy'), SORT_OPTIONS.map((o) => o.sortBy)) ?? 'CreatedAt'
  const page = Number.parseInt(params.get('page') ?? '1', 10)

  return {
    search: params.get('search')?.trim() || undefined,
    status: oneOf<TaskStatus>(params.get('status'), TASK_STATUSES),
    priority: oneOf<TaskPriority>(params.get('priority'), TASK_PRIORITIES),
    categoryId: params.get('categoryId') || undefined,
    assignedToId: params.get('assignedToId') || undefined,
    overdue: params.get('overdue') === 'true' ? true : undefined,
    sortBy,
    sortDescending: params.has('sortDescending') ? params.get('sortDescending') === 'true' : sortBy !== 'DueDate' && sortBy !== 'Title',
    page: Number.isFinite(page) && page > 0 ? page : 1,
    pageSize: PAGE_SIZE,
  }
}

export function hasActiveFilters(query: TaskQuery): boolean {
  return Boolean(query.search || query.status || query.priority || query.categoryId || query.assignedToId || query.overdue)
}
