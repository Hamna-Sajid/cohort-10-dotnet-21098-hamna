import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError, configureApi, normalizeFieldErrors, request, toQueryString } from './client'

function mockFetch(status: number, body?: unknown) {
  const response = new Response(body === undefined ? null : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
  return vi.spyOn(globalThis, 'fetch').mockResolvedValue(response)
}

afterEach(() => {
  vi.restoreAllMocks()
  configureApi({ getToken: () => null, onUnauthorized: () => {} })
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
    configureApi({ getToken: () => 'token-123', onUnauthorized: () => {} })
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
    configureApi({ getToken: () => 'expired', onUnauthorized })
    mockFetch(401)

    await expect(request('/auth/me')).rejects.toBeInstanceOf(ApiError)
    expect(onUnauthorized).toHaveBeenCalledOnce()
  })

  it('does not treat a failed login (no token) as an expired session', async () => {
    const onUnauthorized = vi.fn()
    configureApi({ getToken: () => null, onUnauthorized })
    mockFetch(401, { detail: 'Invalid email or password.' })

    await expect(request('/auth/login', { method: 'POST', body: {} })).rejects.toThrow('Invalid email or password.')
    expect(onUnauthorized).not.toHaveBeenCalled()
  })

  it('reports network failures in plain language', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('Failed to fetch'))

    await expect(request('/tasks')).rejects.toThrow('Cannot reach the server')
  })
})
