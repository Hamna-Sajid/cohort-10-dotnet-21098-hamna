import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { API_BASE_URL } from '../api/client'
import type { TaskStatus } from '../api/types'

export type LiveStatus = 'connecting' | 'live' | 'reconnecting' | 'offline'

/** Pushed by the API (TaskHub) when a task the user can see changes. */
export interface TaskChangedMessage {
  /** Unassigned: the task was reassigned away from you; only taskId is filled in. */
  kind: 'Created' | 'Updated' | 'StatusChanged' | 'Deleted' | 'Imported' | 'Unassigned'
  taskId: string
  title: string
  status: TaskStatus
  actorId: string | null
  actorName: string | null
  /** How many tasks; more than one only for Imported. */
  count: number
}

export interface LiveHandlers {
  onTaskChanged: (message: TaskChangedMessage) => void
  onStatus: (status: LiveStatus) => void
  /** After every successful start or reconnect: messages may have been missed before it. */
  onResync: () => void
}

export interface LiveConnection {
  stop: () => Promise<void>
}

const RETRY_AFTER_MS = 15_000

/**
 * Connects to the task hub and keeps trying: SignalR's automatic reconnect covers short
 * drops, and after it gives up (or if the first start fails) we start again every 15s.
 */
export function connectToTaskHub(getToken: () => string | null, handlers: LiveHandlers): LiveConnection {
  const connection = new HubConnectionBuilder()
    .withUrl(`${API_BASE_URL}/hubs/tasks`, { accessTokenFactory: () => getToken() ?? '' })
    .withAutomaticReconnect()
    .configureLogging(LogLevel.None)
    .build()

  let stopped = false
  let retryTimer: number | undefined

  connection.on('TaskChanged', handlers.onTaskChanged)
  connection.onreconnecting(() => handlers.onStatus('reconnecting'))
  connection.onreconnected(() => {
    handlers.onStatus('live')
    handlers.onResync()
  })
  connection.onclose(() => {
    if (stopped) return
    handlers.onStatus('offline')
    scheduleStart()
  })

  function scheduleStart() {
    window.clearTimeout(retryTimer)
    retryTimer = window.setTimeout(() => void start(), RETRY_AFTER_MS)
  }

  /**
   * Resyncs after every successful start, the first included: a change made between the page's
   * first fetch and the hub joining would otherwise be missed until the next refresh.
   */
  async function start() {
    if (stopped) return
    handlers.onStatus('connecting')
    try {
      await connection.start()
      if (stopped) return
      handlers.onStatus('live')
      handlers.onResync()
    } catch {
      if (stopped) return
      handlers.onStatus('offline')
      scheduleStart()
    }
  }

  void start()

  return {
    stop: async () => {
      stopped = true
      window.clearTimeout(retryTimer)
      await connection.stop()
    },
  }
}
