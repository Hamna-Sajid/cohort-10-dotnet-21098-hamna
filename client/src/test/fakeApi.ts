import { vi } from 'vitest'
import type { Category, DashboardSummary, Task, User } from '../api/types'
import { saveSession } from '../auth/session'

/**
 * A tiny in-memory stand-in for the ASP.NET Core API, installed as `fetch`.
 * Pages run against it through the real API client, hooks and router, and tests can
 * inspect what was sent or make a route fail.
 */

export const categories: Category[] = [
  { id: 'c-work', name: 'Work', color: '#E4572E' },
  { id: 'c-home', name: 'Personal', color: '#29335C' },
]

export function makeUser(overrides: Partial<User> = {}): User {
  return {
    id: 'u-sara',
    fullName: 'Sara Khan',
    email: 'sara@example.com',
    roles: ['User'],
    createdAt: '2026-11-01T09:00:00Z',
    ...overrides,
  }
}

export const admin = makeUser({ id: 'u-admin', fullName: 'Ada Admin', email: 'admin@example.com', roles: ['Admin'] })

let nextId = 1

export function makeTask(overrides: Partial<Task> = {}): Task {
  const owner = { id: 'u-sara', fullName: 'Sara Khan', email: 'sara@example.com' }
  return {
    id: `t-${nextId++}`,
    title: 'Draft the quarterly report',
    description: 'Numbers from finance first.',
    status: 'Pending',
    priority: 'Medium',
    dueDate: null,
    category: categories[0],
    assignedTo: owner,
    createdBy: owner,
    createdAt: '2026-12-01T09:00:00Z',
    updatedAt: '2026-12-01T09:00:00Z',
    completedAt: null,
    isOverdue: false,
    ...overrides,
  }
}

/** Stores a valid session, as if the user had signed in earlier. */
export function signIn(user: User = makeUser()): User {
  saveSession({ accessToken: 'test-token', expiresAt: new Date(Date.now() + 3_600_000).toISOString(), user })
  return user
}

export interface Call {
  method: string
  authorization: string | null
  path: string
  query: URLSearchParams
  body: unknown
}

type Handler = (call: Call) => Response | undefined

export function json(status: number, body?: unknown): Response {
  return new Response(body === undefined ? null : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json' },
  })
}

export function problem(status: number, detail: string, errors?: Record<string, string[]>): Response {
  return json(status, { status, title: 'Error', detail, errors })
}

export function installFakeApi({ tasks = [] as Task[], users = [makeUser(), admin] as User[] } = {}) {
  const store = new Map(tasks.map((t) => [t.id, t]))
  const calls: Call[] = []
  const overrides: { method: string; path: RegExp; handler: Handler }[] = []

  const userSummary = (id: string | null | undefined) => {
    const u = users.find((x) => x.id === id) ?? users[0]
    return { id: u.id, fullName: u.fullName, email: u.email }
  }

  const summary = (): DashboardSummary => {
    const all = [...store.values()]
    return {
      isAllTasks: false,
      total: all.length,
      pending: all.filter((t) => t.status === 'Pending').length,
      inProgress: all.filter((t) => t.status === 'InProgress').length,
      completed: all.filter((t) => t.status === 'Completed').length,
      overdue: all.filter((t) => t.isOverdue).length,
      dueThisWeek: 0,
    }
  }

  const defaults: Handler = ({ method, path, query, body }) => {
    const input = body as Partial<Task> & { categoryId?: string | null; assignedToId?: string | null }
    const taskId = /^\/tasks\/([^/]+)/.exec(path)?.[1]
    const found = taskId ? store.get(taskId) : undefined

    if (method === 'GET' && path === '/categories') return json(200, categories)
    if (method === 'GET' && path === '/users') return json(200, users)
    if (method === 'GET' && path === '/dashboard/summary') return json(200, summary())

    if (method === 'GET' && path === '/tasks') {
      const search = query.get('search')?.toLowerCase()
      const status = query.get('status')
      const items = [...store.values()].filter(
        (t) => (!search || t.title.toLowerCase().includes(search)) && (!status || t.status === status),
      )
      const pageSize = Number(query.get('pageSize') ?? 20)
      const page = Number(query.get('page') ?? 1)
      return json(200, {
        items: items.slice((page - 1) * pageSize, page * pageSize),
        page,
        pageSize,
        totalCount: items.length,
        totalPages: Math.ceil(items.length / pageSize),
      })
    }

    if (method === 'GET' && path === '/tasks/export') {
      const format = query.get('format') ?? 'csv'
      return new Response(format === 'json' ? '[]' : 'Title\r\n', {
        status: 200,
        headers: {
          'Content-Type': format === 'json' ? 'application/json' : 'text/csv',
          'Content-Disposition': `attachment; filename=tasks-2026-12-06.${format}; filename*=UTF-8''tasks-2026-12-06.${format}`,
        },
      })
    }

    if (method === 'POST' && path === '/tasks/import') return json(200, { imported: 2 })

    if (method === 'POST' && path === '/tasks') {
      const task = makeTask({
        ...input,
        category: categories.find((c) => c.id === input.categoryId) ?? null,
        assignedTo: userSummary(input.assignedToId),
      })
      store.set(task.id, task)
      return json(201, task)
    }

    if (taskId && !found) return problem(404, 'Task was not found.')
    if (found && method === 'GET') return json(200, found)
    if (found && method === 'PUT') {
      const updated: Task = {
        ...found,
        ...input,
        category: categories.find((c) => c.id === input.categoryId) ?? null,
        assignedTo: input.assignedToId ? userSummary(input.assignedToId) : found.assignedTo,
      }
      store.set(found.id, updated)
      return json(200, updated)
    }
    if (found && method === 'PATCH') {
      const updated: Task = { ...found, status: input.status ?? found.status }
      store.set(found.id, updated)
      return json(200, updated)
    }
    if (found && method === 'DELETE') {
      store.delete(found.id)
      return json(204)
    }
    return problem(404, `No fake route for ${method} ${path}`)
  }

  const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'http://localhost')
    const call: Call = {
      method: init?.method ?? 'GET',
      authorization: new Headers(init?.headers).get('Authorization'),
      path: url.pathname.replace(/^\/api/, ''),
      query: url.searchParams,
      body: typeof init?.body === 'string' ? JSON.parse(init.body) : (init?.body ?? undefined),
    }
    calls.push(call)
    // Like the real API: everything except sign-in/sign-up needs the bearer token.
    const anonymous = call.path === '/auth/login' || call.path === '/auth/register'
    if (!anonymous && call.authorization !== 'Bearer test-token') return json(401, { status: 401, title: 'Unauthorized' })
    const override = overrides.find((o) => o.method === call.method && o.path.test(call.path))
    return override?.handler(call) ?? defaults(call) ?? problem(500, 'Unhandled')
  })

  return {
    store,
    calls,
    fetchMock,
    /** Replace the response for matching requests. */
    on(method: string, path: RegExp, handler: Handler) {
      overrides.unshift({ method, path, handler })
    },
    callsTo(method: string, path: string | RegExp) {
      return calls.filter((c) => c.method === method && (typeof path === 'string' ? c.path === path : path.test(c.path)))
    },
  }
}

export type FakeApi = ReturnType<typeof installFakeApi>
