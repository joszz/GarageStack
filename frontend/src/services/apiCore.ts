import { savedAtOf } from '@/utils/savedApi'

const BASE_URL = import.meta.env.VITE_API_URL ?? ''

let unauthorizedHandler: (() => void) | null = null
let handlingUnauthorized = false

export function setUnauthorizedHandler(handler: (() => void) | null) {
  unauthorizedHandler = handler
}

export function clearUnauthorizedState() {
  handlingUnauthorized = false
}

/** Told how each request went, so the app knows whether the server can be reached. */
export interface ConnectionListener {
  /** The server answered. */
  answered(): void
  /** The service worker answered with the copy it saved (see utils/savedApi), from `savedAt`. */
  answeredFromSave(savedAt: string): void
  /** No answer: no connection, a timeout, or a proxy saying the server is down. */
  unreachable(): void
}

let connectionListener: ConnectionListener | null = null

export function setConnectionListener(listener: ConnectionListener | null) {
  connectionListener = listener
}

/** What a proxy answers when the server behind it is down. */
const SERVER_DOWN = new Set([502, 503, 504])

// fetch() for every request, telling the listener how it went. A request the page itself called
// off (a newer one replaced it) says nothing about the connection; one that timed out does.
async function fetchApi(path: string, init: RequestInit): Promise<Response> {
  let res: Response
  try {
    res = await fetch(`${BASE_URL}${path}`, init)
  } catch (error) {
    if (!(error instanceof DOMException && error.name === 'AbortError')) {
      connectionListener?.unreachable()
    }
    throw error
  }
  const savedAt = savedAtOf(res)
  if (savedAt !== null) connectionListener?.answeredFromSave(savedAt)
  else if (SERVER_DOWN.has(res.status)) connectionListener?.unreachable()
  else connectionListener?.answered()
  return res
}

/**
 * How long a request a page waits on before it can show anything (the session check, the account's
 * settings) may take before the page carries on as if offline. Long enough for a slow server, short
 * enough that a phone with a signal that comes and goes still opens on the car as last loaded.
 */
export const STARTUP_REQUEST_TIMEOUT_MS = 8000

/** How long signing out waits on the server for each of its requests before it goes on without. */
export const SIGN_OUT_REQUEST_TIMEOUT_MS = 4000

// Absolute URL for an API path. Needed for links and WebSocket connections, which the browser
// resolves itself instead of going through request()/send().
export function apiUrl(path: string): string {
  return `${BASE_URL}${path}`
}

interface ProblemBody {
  code?: string | null
  detail?: string | null
}

export class ApiError extends Error {
  status: number
  path: string
  /** Why the API refused, as a stable code a translated message is looked up by, when it said. */
  code: string | null
  /** The API's own explanation, in English: for the console, not for the page. */
  detail: string | null

  constructor(status: number, path: string, problem: ProblemBody = {}) {
    super(`API error ${status}: ${path}`)
    this.status = status
    this.path = path
    this.code = problem.code ?? null
    this.detail = problem.detail ?? null
  }
}

// The API answers an error with a ProblemDetails body. A proxy in front of it may answer with
// anything else, so a body of another shape only means there is no code to go on.
async function readProblem(res: Response): Promise<ProblemBody> {
  try {
    const body: unknown = await res.json()
    if (typeof body !== 'object' || body === null) return {}
    const { code, detail } = body as Record<string, unknown>
    return {
      code: typeof code === 'string' ? code : null,
      detail: typeof detail === 'string' ? detail : null,
    }
  } catch {
    return {}
  }
}

async function handleResponse(res: Response, path: string) {
  if (res.status === 401 && !handlingUnauthorized) {
    handlingUnauthorized = true
    unauthorizedHandler?.()
  }
  if (!res.ok) throw new ApiError(res.status, path, await readProblem(res))
}

// The one place that knows how a JSON body travels: every POST/PUT/PATCH goes through here.
function jsonInit(method: string, body?: unknown): RequestInit {
  return {
    method,
    headers: { 'Content-Type': 'application/json' },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  }
}

/** Fetches `path` and parses the JSON response (undefined on 204). */
export async function request<T>(path: string, options?: RequestInit): Promise<T> {
  const res = await fetchApi(path, {
    ...options,
    credentials: 'include',
  })

  await handleResponse(res, path)
  if (res.status === 204) return undefined as T
  return res.json() as Promise<T>
}

/** Sends a JSON body and parses the JSON response. */
export function requestJson<T>(path: string, method: string, body?: unknown): Promise<T> {
  return request<T>(path, jsonInit(method, body))
}

/**
 * Sends a JSON body (or none) and ignores the response body, for endpoints that answer with an
 * empty 200 or 204. `init` adds fetch options, such as `keepalive` for a request that has to
 * arrive even when the page is closing.
 */
export async function send(
  path: string,
  method: string,
  body?: unknown,
  init?: RequestInit,
): Promise<void> {
  const res = await fetchApi(path, {
    ...jsonInit(method, body),
    ...init,
    credentials: 'include',
  })

  await handleResponse(res, path)
}

// Builds a query string from scalar params, skipping undefined values. Returns an empty
// string when there's nothing to add, otherwise a string starting with '?'.
export function buildQuery(params: Record<string, string | number | boolean | undefined>): string {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value === undefined) continue
    search.set(key, String(value))
  }
  const qs = search.toString()
  return qs ? `?${qs}` : ''
}
