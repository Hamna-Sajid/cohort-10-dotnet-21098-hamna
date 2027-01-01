import { useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useRef, useState } from 'react'
import { getAccessToken } from '../api/client'
import { queryKeys } from '../api/hooks'
import { useAuth } from '../auth/useAuth'
import { pluralize, STATUS_LABEL } from '../lib/format'
import { connectToTaskHub, type LiveStatus, type TaskChangedMessage } from './connection'

export interface LiveNotice {
  id: number
  text: string
  /** Where the notice leads; absent for deleted tasks and tasks reassigned away from you. */
  href?: string
}

const NOTICE_MS = 6_000
const MAX_NOTICES = 3

export function describeChange(message: TaskChangedMessage): string {
  const who = message.actorName ?? 'Someone'
  const what = `“${message.title}”`
  switch (message.kind) {
    case 'Created':
      return `${who} added ${what}`
    case 'StatusChanged':
      return `${who} moved ${what} to ${STATUS_LABEL[message.status].toLowerCase()}`
    case 'Deleted':
      return `${who} deleted ${what}`
    case 'Imported':
      return `${who} imported ${pluralize(message.count, 'task')}`
    case 'Unassigned':
      return `${who} reassigned one of your tasks to someone else`
    default:
      return `${who} edited ${what}`
  }
}

function linkFor(message: TaskChangedMessage): string | undefined {
  if (message.kind === 'Deleted' || message.kind === 'Unassigned') return undefined
  if (message.kind === 'Imported') return '/tasks'
  return `/tasks/${message.taskId}`
}

/**
 * Keeps the signed-in user's view current: every task change pushed by the API refreshes
 * the cached lists, cards and counts, and changes made by someone else also show a notice.
 */
export function useLiveUpdates() {
  const queryClient = useQueryClient()
  const { user } = useAuth()
  const userId = user?.id
  const [status, setStatus] = useState<LiveStatus>('connecting')
  const [notices, setNotices] = useState<LiveNotice[]>([])
  const nextId = useRef(1)
  const timers = useRef(new Map<number, number>())

  const dismiss = useCallback((id: number) => {
    window.clearTimeout(timers.current.get(id))
    timers.current.delete(id)
    setNotices((current) => current.filter((n) => n.id !== id))
  }, [])

  useEffect(() => {
    if (!userId) return undefined

    const refresh = () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.tasks })
      void queryClient.invalidateQueries({ queryKey: queryKeys.dashboard })
    }

    const connection = connectToTaskHub(getAccessToken, {
      onStatus: setStatus,
      onResync: refresh,
      onTaskChanged: (message) => {
        refresh()
        if (message.actorId === userId) return // your own edit (perhaps from another tab)

        const id = nextId.current++
        const notice: LiveNotice = {
          id,
          text: describeChange(message),
          href: linkFor(message),
        }
        setNotices((current) => [...current, notice].slice(-MAX_NOTICES))
        timers.current.set(id, window.setTimeout(() => dismiss(id), NOTICE_MS))
      },
    })

    const pending = timers.current
    return () => {
      void connection.stop()
      pending.forEach((timer) => window.clearTimeout(timer))
      pending.clear()
    }
  }, [userId, queryClient, dismiss])

  return { status, notices, dismiss }
}
