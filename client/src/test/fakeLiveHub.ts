import { act } from '@testing-library/react'
import type { LiveConnection, LiveHandlers, LiveStatus, TaskChangedMessage } from '../live/connection'

/**
 * Stand-in for the SignalR connection (installed for every test in setup.ts). Tests push
 * hub messages and connection states through `liveHub`.
 */
let handlers: LiveHandlers | null = null
let starts = 0

export const liveHub = {
  get isConnected() {
    return handlers !== null
  },
  get starts() {
    return starts
  },
  emit(message: Partial<TaskChangedMessage> & Pick<TaskChangedMessage, 'taskId'>) {
    const full: TaskChangedMessage = {
      kind: 'Updated',
      title: 'A task',
      status: 'Pending',
      actorId: 'u-other',
      actorName: 'Ada Admin',
      count: 1,
      ...message,
    }
    act(() => handlers?.onTaskChanged(full))
  },
  setStatus(status: LiveStatus) {
    act(() => handlers?.onStatus(status))
  },
  resync() {
    act(() => handlers?.onResync())
  },
  reset() {
    handlers = null
    starts = 0
  },
}

export function connectToTaskHub(_getToken: () => string | null, next: LiveHandlers): LiveConnection {
  handlers = next
  starts++
  next.onStatus('live')
  return {
    stop: async () => {
      if (handlers === next) handlers = null
    },
  }
}
