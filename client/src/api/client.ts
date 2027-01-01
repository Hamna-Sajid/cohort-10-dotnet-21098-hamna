/** A failed API call, carrying the ProblemDetails message and any per-field errors. */
export class ApiError extends Error {
  readonly status: number
  readonly fieldErrors: Record<string, string[]>

  constructor(status: number, message: string, fieldErrors: Record<string, string[]> = {}) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.fieldErrors = fieldErrors
  }

  /** First error for a field (keys are camelCase, e.g. "title", "assignedToId"). */
  field(name: string): string | undefined {
    return this.fieldErrors[name]?.[0]
  }
}

let accessToken: string | null = null
let onUnauthorized: () => void = () => {}

/**
 * Sets the bearer token sent with every request. The auth provider calls this synchronously
 * whenever the session changes, so even the first queries after a page reload carry it.
 */
export function setAccessToken(token: string | null): void {
  accessToken = token
}

/** The current bearer token (also used by the real-time connection). */
export function getAccessToken(): string | null {
  return accessToken
}

/** Called when a request made with a token comes back 401 (expired or revoked session). */
export function setUnauthorizedHandler(handler: () => void): void {
  onUnauthorized = handler
}

export const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL as string | undefined) ?? ''

type Method = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'

interface RequestOptions {
  method?: Method
  /** JSON-serialised, or sent as-is when it is FormData (file uploads). */
  body?: unknown
  signal?: AbortSignal
}

/** FormData goes as-is (the browser sets multipart/form-data); anything else as JSON. */
function serialize(body: unknown): BodyInit | undefined {
  if (body === undefined || body instanceof FormData) return body
  return JSON.stringify(body)
}

/** Sends a request with the token and turns failures into ApiError. */
async function send(path: string, { method = 'GET', body, signal }: RequestOptions, accept: string): Promise<Response> {
  const isForm = body instanceof FormData
  const headers: Record<string, string> = { Accept: accept }
  // For FormData the browser sets multipart/form-data with its boundary itself.
  if (body !== undefined && !isForm) headers['Content-Type'] = 'application/json'

  const token = accessToken
  if (token) headers.Authorization = `Bearer ${token}`

  let response: Response
  try {
    response = await fetch(`${API_BASE_URL}/api${path}`, {
      method,
      headers,
      body: serialize(body),
      signal,
    })
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error
    throw new ApiError(0, 'Cannot reach the server. Check your connection and try again.')
  }

  // A request from an earlier session (the user signed out and in meanwhile) must not end the new one.
  if (response.status === 401 && token && token === accessToken) onUnauthorized()
  if (!response.ok) throw await toApiError(response)
  return response
}

/** Reads a response body, reporting a connection that drops mid-body like one that never connected. */
async function readBody<T>(read: () => Promise<T>): Promise<T> {
  try {
    return await read()
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error
    throw new ApiError(0, 'The response was cut off. Check your connection and try again.')
  }
}

export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const response = await send(path, options, 'application/json')
  if (response.status === 204) return undefined as T
  return (await readBody(() => response.json())) as T
}

export interface DownloadedFile {
  blob: Blob
  fileName: string
}

/** Fetches a file download, keeping the name the server suggests in Content-Disposition. */
export async function requestFile(path: string, fallbackName: string): Promise<DownloadedFile> {
  const response = await send(path, {}, '*/*')
  return { blob: await readBody(() => response.blob()), fileName: fileNameFrom(response.headers.get('Content-Disposition')) ?? fallbackName }
}

/** Reads filename*= (RFC 5987) or filename= from a Content-Disposition header. */
export function fileNameFrom(disposition: string | null): string | undefined {
  if (!disposition) return undefined
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(disposition)
  if (encoded) return decodeURIComponent(encoded[1])
  return /filename="?([^";]+)"?/i.exec(disposition)?.[1]
}

/** Builds a query string, skipping empty values. */
export function toQueryString(params: object): string {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value === undefined || value === null || value === '') continue
    search.set(key, String(value))
  }
  const text = search.toString()
  return text ? `?${text}` : ''
}

interface ProblemDetails {
  title?: string
  detail?: string
  errors?: Record<string, string[]>
}

async function toApiError(response: Response): Promise<ApiError> {
  let problem: ProblemDetails | undefined
  try {
    problem = (await response.json()) as ProblemDetails
  } catch {
    problem = undefined
  }

  const fieldErrors = normalizeFieldErrors(problem?.errors)
  const hasFieldErrors = Object.keys(fieldErrors).length > 0
  const message =
    (hasFieldErrors && response.status === 400 ? 'Please fix the highlighted fields.' : undefined) ??
    problem?.detail ??
    defaultMessage(response.status, problem?.title)

  return new ApiError(response.status, message, fieldErrors)
}

/** "Title" -> "title", "$.priority" -> "priority", "AssignedToId" -> "assignedToId". */
export function normalizeFieldErrors(errors: Record<string, string[]> | undefined): Record<string, string[]> {
  const result: Record<string, string[]> = {}
  if (!errors) return result

  for (const [rawKey, messages] of Object.entries(errors)) {
    const key = rawKey.replace(/^\$\./, '')
    const name = key ? key.charAt(0).toLowerCase() + key.slice(1) : 'form'
    // JSON conversion errors are technical; show a friendlier sentence.
    const friendly = rawKey.startsWith('$.') ? ['This value is not valid.'] : messages
    result[name] = [...(result[name] ?? []), ...friendly]
  }
  return result
}

function defaultMessage(status: number, title?: string): string {
  switch (status) {
    case 401:
      return 'Your session has ended. Please sign in again.'
    case 403:
      return 'You do not have permission to do that.'
    case 404:
      return 'We could not find what you were looking for.'
    case 429:
      return 'Too many attempts. Wait a minute and try again.'
    default:
      return status >= 500 ? 'Something went wrong on our side. Please try again.' : (title ?? 'Request failed.')
  }
}
