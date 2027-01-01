import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { getAccessToken } from './client'
import { authApi, categoriesApi, dashboardApi, tasksApi, usersApi } from './endpoints'
import type { Task, TaskInput, TaskQuery, TaskStatus } from './types'

export const queryKeys = {
  me: ['me'] as const,
  tasks: ['tasks'] as const,
  taskList: (query: TaskQuery) => ['tasks', 'list', query] as const,
  task: (id: string) => ['tasks', 'detail', id] as const,
  dashboard: ['dashboard'] as const,
  categories: ['categories'] as const,
  users: ['users'] as const,
}

export const useMe = () => useQuery({ queryKey: queryKeys.me, queryFn: ({ signal }) => authApi.me(signal) })

export const useTasks = (query: TaskQuery) =>
  useQuery({
    queryKey: queryKeys.taskList(query),
    queryFn: ({ signal }) => tasksApi.list(query, signal),
    // Keep showing the previous page while the next one loads, so filters don't flash.
    placeholderData: keepPreviousData,
  })

export const useTask = (id: string | undefined) =>
  useQuery({
    queryKey: queryKeys.task(id ?? ''),
    queryFn: ({ signal }) => tasksApi.get(id ?? '', signal),
    enabled: Boolean(id),
  })

export const useDashboard = () =>
  useQuery({ queryKey: queryKeys.dashboard, queryFn: ({ signal }) => dashboardApi.summary(signal) })

export const useCategories = () =>
  useQuery({
    queryKey: queryKeys.categories,
    queryFn: ({ signal }) => categoriesApi.list(signal),
    staleTime: 5 * 60_000,
  })

export const useUsers = (enabled: boolean) =>
  useQuery({
    queryKey: queryKeys.users,
    queryFn: ({ signal }) => usersApi.list(signal),
    enabled,
    staleTime: 60_000,
  })

/**
 * Mutation options that remember which session started the call. Signing out clears the cache
 * but cannot stop a request already in flight, so a result that lands after the session changed
 * is dropped instead of being cached where the next user could see it.
 */
const sameSession = {
  onMutate: () => ({ token: getAccessToken() }),
}

const stillSameSession = (context: { token: string | null } | undefined) =>
  context !== undefined && context.token === getAccessToken()

/** Any change to a task can move dashboard counts and list membership. */
function useInvalidateTasks() {
  const client = useQueryClient()
  return async (task?: Task) => {
    if (task) client.setQueryData(queryKeys.task(task.id), task)
    await Promise.all([
      client.invalidateQueries({ queryKey: queryKeys.tasks }),
      client.invalidateQueries({ queryKey: queryKeys.dashboard }),
    ])
  }
}

export function useCreateTask() {
  const invalidate = useInvalidateTasks()
  return useMutation({
    ...sameSession,
    mutationFn: (input: TaskInput) => tasksApi.create(input),
    onSuccess: (task, _input, context) => (stillSameSession(context) ? invalidate(task) : undefined),
  })
}

export function useUpdateTask(id: string) {
  const invalidate = useInvalidateTasks()
  return useMutation({
    ...sameSession,
    mutationFn: (input: TaskInput) => tasksApi.update(id, input),
    onSuccess: (task, _input, context) => (stillSameSession(context) ? invalidate(task) : undefined),
  })
}

export function useSetTaskStatus() {
  const invalidate = useInvalidateTasks()
  return useMutation({
    ...sameSession,
    mutationFn: ({ id, status }: { id: string; status: TaskStatus }) => tasksApi.setStatus(id, status),
    onSuccess: (task, _input, context) => (stillSameSession(context) ? invalidate(task) : undefined),
  })
}

export function useDeleteTask() {
  const client = useQueryClient()
  const invalidate = useInvalidateTasks()
  return useMutation({
    ...sameSession,
    mutationFn: (id: string) => tasksApi.remove(id),
    onSuccess: async (_data, id, context) => {
      if (!stillSameSession(context)) return
      client.removeQueries({ queryKey: queryKeys.task(id) })
      await invalidate()
    },
  })
}

export function useImportTasks() {
  const invalidate = useInvalidateTasks()
  return useMutation({
    ...sameSession,
    mutationFn: (file: File) => tasksApi.importFile(file),
    onSuccess: (_result, _file, context) => (stillSameSession(context) ? invalidate() : undefined),
  })
}
