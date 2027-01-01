import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError, setAccessToken, setUnauthorizedHandler, normalizeFieldErrors, request, toQueryString } from './client'

function mockFetch(status: number, body?: unknown) {
  const response = new Response(body === undefined ? null : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
  return vi.spyOn(globalThis, 'fetch').mockResolvedValue(response)
}

afterEach(() => {
  vi.restoreAllMocks()
  setAccessToken(null)
  setUnauthorizedHandler(() => {})
})

describe('toQueryString', () => {
  it('skips empty values and encodes the rest', () => {
    expect(toQueryString({ search: 'a&b', status: undefined, page: 2, overdue: false, categoryId: '' })).toBe(
      '?search=a%26b&page=2&overdue=false',
    )
    expect(toQueryString({})).toBe('')
  })
})

describe('normalizeFieldErrors', () => {
  it('camel-cases field names and softens JSON conversion errors', () => {
    expect(
      normalizeFieldErrors({
        Title: ['The Title field is required.'],
        '$.priority': ['The JSON value could not be converted'],
        AssignedToId: ['The selected user does not exist.'],
      }),
    ).toEqual({
      title: ['The Title field is required.'],
      priority: ['This value is not valid.'],
      assignedToId: ['The selected user does not exist.'],
    })
  })
})

describe('request', () => {
  it('sends the bearer token and JSON body', async () => {
    setAccessToken('token-123')
    const fetchSpy = mockFetch(200, { ok: true })

    await request('/tasks', { method: 'POST', body: { title: 'x' } })

    const [url, init] = fetchSpy.mock.calls[0]
    expect(url).toBe('/api/tasks')
    expect(init?.method).toBe('POST')
    expect(init?.body).toBe('{"title":"x"}')
    const headers = init?.headers as Record<string, string> | undefined
    expect(headers?.Authorization).toBe('Bearer token-123')
  })

  it('returns undefined for 204 responses', async () => {
    mockFetch(204)
    await expect(request('/tasks/1', { method: 'DELETE' })).resolves.toBeUndefined()
  })

  it('turns ProblemDetails into an ApiError with the server message', async () => {
    mockFetch(409, { title: 'Conflict', detail: 'An account with this email already exists.' })

    const error = await request('/auth/register').catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).status).toBe(409)
    expect((error as ApiError).message).toBe('An account with this email already exists.')
  })

  it('exposes validation errors per field', async () => {
    mockFetch(400, { title: 'Validation failed', errors: { Title: ['Title is required.'] } })

    const error = (await request('/tasks').catch((e: unknown) => e)) as ApiError

    expect(error.field('title')).toBe('Title is required.')
    expect(error.message).toBe('Please fix the highlighted fields.')
  })

  it('signals an expired session on 401 when a token was sent', async () => {
    const onUnauthorized = vi.fn()
    setAccessToken('expired')
    setUnauthorizedHandler(onUnauthorized)
    mockFetch(401)

    await expect(request('/auth/me')).rejects.toBeInstanceOf(ApiError)
    expect(onUnauthorized).toHaveBeenCalledOnce()
  })

  it('does not treat a failed login (no token) as an expired session', async () => {
    const onUnauthorized = vi.fn()
    setUnauthorizedHandler(onUnauthorized)
    mockFetch(401, { detail: 'Invalid email or password.' })

    await expect(request('/auth/login', { method: 'POST', body: {} })).rejects.toThrow('Invalid email or password.')
    expect(onUnauthorized).not.toHaveBeenCalled()
  })

  it('reports network failures in plain language', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('Failed to fetch'))

    await expect(request('/tasks')).rejects.toThrow('Cannot reach the server')
  })
})

describe('request: stale sessions and broken bodies', () => {
  it('does not end a newer session when a request from an earlier one comes back 401', async () => {
    const onUnauthorized = vi.fn()
    setUnauthorizedHandler(onUnauthorized)
    setAccessToken('token-A')
    let respond: (response: Response) => void = () => {}
    vi.spyOn(globalThis, 'fetch').mockReturnValue(new Promise((resolve) => (respond = resolve)))

    const pending = request('/tasks/export')
    setAccessToken('token-B') // signed out and back in while the request was running
    respond(new Response(null, { status: 401 }))

    await expect(pending).rejects.toBeInstanceOf(ApiError)
    expect(onUnauthorized).not.toHaveBeenCalled()
  })

  it('still ends the session when the current token is rejected', async () => {
    const onUnauthorized = vi.fn()
    setUnauthorizedHandler(onUnauthorized)
    setAccessToken('token-A')
    mockFetch(401)

    await expect(request('/tasks')).rejects.toBeInstanceOf(ApiError)
    expect(onUnauthorized).toHaveBeenCalledTimes(1)
  })

  it('reports a body cut off mid-read as an ApiError', async () => {
    const broken = new Response(
      new ReadableStream({
        start(controller) {
          controller.enqueue(new TextEncoder().encode('{"items": ['))
          controller.error(new TypeError('network error'))
        },
      }),
      { status: 200, headers: { 'Content-Type': 'application/json' } },
    )
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(broken)

    const error = await request('/tasks').catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).status).toBe(0)
  })
})
