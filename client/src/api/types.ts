// Shapes returned by the ASP.NET Core API (enums travel as strings, dates as ISO-8601 UTC).

export type TaskStatus = 'Pending' | 'InProgress' | 'Completed'
export type TaskPriority = 'Low' | 'Medium' | 'High' | 'Critical'
export type Role = 'Admin' | 'User'
export type TaskSortField = 'CreatedAt' | 'UpdatedAt' | 'DueDate' | 'Priority' | 'Status' | 'Title'

export const TASK_STATUSES: readonly TaskStatus[] = ['Pending', 'InProgress', 'Completed']
export const TASK_PRIORITIES: readonly TaskPriority[] = ['Low', 'Medium', 'High', 'Critical']

export interface User {
  id: string
  fullName: string
  email: string
  roles: Role[]
  createdAt: string
}

export interface AuthResponse {
  accessToken: string
  expiresAt: string
  user: User
}

export interface Category {
  id: string
  name: string
  color: string
}

export interface UserSummary {
  id: string
  fullName: string
  email: string
}

export interface Task {
  id: string
  title: string
  description: string | null
  status: TaskStatus
  priority: TaskPriority
  dueDate: string | null
  category: Category | null
  assignedTo: UserSummary
  createdBy: UserSummary
  createdAt: string
  updatedAt: string
  completedAt: string | null
  isOverdue: boolean
}

export interface PagedResult<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export interface DashboardSummary {
  isAllTasks: boolean
  total: number
  pending: number
  inProgress: number
  completed: number
  overdue: number
  dueThisWeek: number
}

export interface TaskQuery {
  search?: string
  status?: TaskStatus
  priority?: TaskPriority
  categoryId?: string
  assignedToId?: string
  overdue?: boolean
  sortBy?: TaskSortField
  sortDescending?: boolean
  page?: number
  pageSize?: number
}

export interface TaskInput {
  title: string
  description: string | null
  priority: TaskPriority
  status: TaskStatus
  dueDate: string | null
  categoryId: string | null
  /** Only honoured for admins. */
  assignedToId?: string | null
}

export interface LoginInput {
  email: string
  password: string
}

export interface RegisterInput extends LoginInput {
  fullName: string
}

export type ExportFormat = 'csv' | 'json'

export interface ImportResult {
  imported: number
}
