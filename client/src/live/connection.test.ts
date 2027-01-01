import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type * as ConnectionModule from './connection'

// A controllable stand-in for @microsoft/signalr's HubConnection.
const hub = vi.hoisted(() => ({
  start: vi.fn<() => Promise<void>>(),
  stop: vi.fn(async () => {}),
  on: vi.fn(),
  closeHandlers: [] as (() => void)[],
  reconnectingHandlers: [] as (() => void)[],
  reconnectedHandlers: [] as (() => void)[],
  url: '',
  token: '' as string | undefined,
}))

vi.mock('@microsoft/signalr', () => {
  class HubConnectionBuilder {
    private factory?: () => string
    withUrl(url: string, options: { accessTokenFactory: () => string }) {
      hub.url = url
      this.factory = options.accessTokenFactory
      return this
    }
    withAutomaticReconnect() {
      return this
    }
    configureLogging() {
      return this
    }
    build() {
      hub.token = this.factory?.()
      return {
        start: hub.start,
        stop: hub.stop,
        on: hub.on,
        onclose: (h: () => void) => hub.closeHandlers.push(h),
        onreconnecting: (h: () => void) => hub.reconnectingHandlers.push(h),
        onreconnected: (h: () => void) => hub.reconnectedHandlers.push(h),
      }
    }
  }
  return { HubConnectionBuilder, LogLevel: { None: 6 } }
})

// setup.ts swaps this module for a fake everywhere else; here we test the real one.
const { connectToTaskHub } = await vi.importActual<typeof ConnectionModule>('./connection')

function handlers() {
  return { onTaskChanged: vi.fn(), onStatus: vi.fn(), onResync: vi.fn() }
}

beforeEach(() => {
  vi.useFakeTimers()
  hub.start.mockReset()
  hub.stop.mockClear()
  hub.on.mockClear()
  hub.closeHandlers = []
  hub.reconnectingHandlers = []
  hub.reconnectedHandlers = []
})

afterEach(() => vi.useRealTimers())

describe('connectToTaskHub', () => {
  it('connects to the task hub with the current token and listens for changes', async () => {
    hub.start.mockResolvedValue()
    const h = handlers()

    connectToTaskHub(() => 'jwt-123', h)
    await vi.runAllTicks()

    expect(hub.url).toBe('/hubs/tasks')
    expect(hub.token).toBe('jwt-123')
    expect(hub.on).toHaveBeenCalledWith('TaskChanged', h.onTaskChanged)
    expect(h.onStatus.mock.calls).toEqual([['connecting'], ['live']])
    // Catches up on anything that changed between the first fetch and the hub joining.
    expect(h.onResync).toHaveBeenCalledTimes(1)
  })

  it('retries after a failed start and resyncs once connected', async () => {
    hub.start.mockRejectedValueOnce(new Error('API down')).mockResolvedValue()
    const h = handlers()

    connectToTaskHub(() => 'jwt', h)
    await vi.runAllTicks()
    expect(h.onStatus).toHaveBeenLastCalledWith('offline')

    await vi.advanceTimersByTimeAsync(15_000)

    expect(hub.start).toHaveBeenCalledTimes(2)
    expect(h.onStatus).toHaveBeenLastCalledWith('live')
    expect(h.onResync).toHaveBeenCalledTimes(1)
  })

  it('reports reconnecting, and resyncs after an automatic reconnect', async () => {
    hub.start.mockResolvedValue()
    const h = handlers()
    connectToTaskHub(() => 'jwt', h)
    await vi.runAllTicks()

    hub.reconnectingHandlers.forEach((fn) => fn())
    expect(h.onStatus).toHaveBeenLastCalledWith('reconnecting')
    hub.reconnectedHandlers.forEach((fn) => fn())

    expect(h.onStatus).toHaveBeenLastCalledWith('live')
    expect(h.onResync).toHaveBeenCalledTimes(2) // first start, then the reconnect
  })

  it('starts again after the connection closes for good', async () => {
    hub.start.mockResolvedValue()
    const h = handlers()
    connectToTaskHub(() => 'jwt', h)
    await vi.runAllTicks()

    hub.closeHandlers.forEach((fn) => fn())
    expect(h.onStatus).toHaveBeenLastCalledWith('offline')
    await vi.advanceTimersByTimeAsync(15_000)

    expect(hub.start).toHaveBeenCalledTimes(2)
    expect(h.onResync).toHaveBeenCalledTimes(2) // first start, then the restart
  })

  it('stops for good: no retries and no status updates afterwards', async () => {
    hub.start.mockRejectedValue(new Error('API down'))
    const h = handlers()
    const connection = connectToTaskHub(() => 'jwt', h)
    await vi.runAllTicks()

    await connection.stop()
    hub.closeHandlers.forEach((fn) => fn())
    await vi.advanceTimersByTimeAsync(60_000)

    expect(hub.stop).toHaveBeenCalledTimes(1)
    expect(hub.start).toHaveBeenCalledTimes(1)
    expect(h.onStatus).toHaveBeenLastCalledWith('offline')
    expect(h.onStatus).toHaveBeenCalledTimes(2)
  })
})
