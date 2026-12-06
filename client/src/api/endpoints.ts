import { request, requestFile, toQueryString } from './client'
import type {
  AuthResponse,
  Category,
  ExportFormat,
  ImportResult,
  DashboardSummary,
  LoginInput,
  PagedResult,
  RegisterInput,
  Task,
  TaskInput,
  TaskQuery,
  TaskStatus,
  User,
} from './types'

export const authApi = {
  login: (input: LoginInput) => request<AuthResponse>('/auth/login', { method: 'POST', body: input }),
  register: (input: RegisterInput) => request<AuthResponse>('/auth/register', { method: 'POST', body: input }),
  me: (signal?: AbortSignal) => request<User>('/auth/me', { signal }),
}

export const tasksApi = {
  list: (query: TaskQuery, signal?: AbortSignal) =>
    request<PagedResult<Task>>(`/tasks${toQueryString(query)}`, { signal }),
  get: (id: string, signal?: AbortSignal) => request<Task>(`/tasks/${encodeURIComponent(id)}`, { signal }),
  create: (input: TaskInput) => request<Task>('/tasks', { method: 'POST', body: input }),
  update: (id: string, input: TaskInput) =>
    request<Task>(`/tasks/${encodeURIComponent(id)}`, { method: 'PUT', body: input }),
  setStatus: (id: string, status: TaskStatus) =>
    request<Task>(`/tasks/${encodeURIComponent(id)}/status`, { method: 'PATCH', body: { status } }),
  remove: (id: string) => request<void>(`/tasks/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  /** Same filters as `list`; paging is ignored by the server. */
  exportFile: (query: TaskQuery, format: ExportFormat) =>
    requestFile(`/tasks/export${toQueryString({ ...query, page: undefined, pageSize: undefined, format })}`, `tasks.${format}`),
  importFile: (file: File) => {
    const form = new FormData()
    form.append('file', file)
    return request<ImportResult>('/tasks/import', { method: 'POST', body: form })
  },
}

export const dashboardApi = {
  summary: (signal?: AbortSignal) => request<DashboardSummary>('/dashboard/summary', { signal }),
}

export const categoriesApi = {
  list: (signal?: AbortSignal) => request<Category[]>('/categories', { signal }),
}

export const usersApi = {
  list: (signal?: AbortSignal) => request<User[]>('/users', { signal }),
}
