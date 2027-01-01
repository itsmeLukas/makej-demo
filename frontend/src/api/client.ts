import axios, { type AxiosError } from 'axios'
import { ApiError } from './errors'

const CSRF_HEADER = 'X-CSRF-TOKEN'
const SAFE_METHODS = ['get', 'head', 'options']
const LOGIN_PATH = '/auth/login'

export const api = axios.create({ baseURL: '/api', timeout: 15_000 })

// The CSRF cookie is HttpOnly, so the request token comes from the API and lives only in memory.
let csrfToken: Promise<string> | null = null

function getCsrfToken(): Promise<string> {
  if (csrfToken) return csrfToken

  const request = api.get<{ token: string }>('/auth/csrf').then((response) => response.data.token)
  csrfToken = request
  request.catch(() => {
    if (csrfToken === request) csrfToken = null
  })
  return request
}

/** The token is bound to the signed-in identity. Call this whenever the identity changes. */
export function clearCsrfToken() {
  csrfToken = null
}

let handleUnauthorized: (() => void) | null = null

/** Registers the reaction to a missing or expired session. Returns a cleanup function. */
export function onUnauthorized(handler: () => void) {
  handleUnauthorized = handler
  return () => {
    if (handleUnauthorized === handler) handleUnauthorized = null
  }
}

api.interceptors.request.use(async (config) => {
  if (!SAFE_METHODS.includes(config.method ?? 'get')) {
    config.headers.set(CSRF_HEADER, await getCsrfToken())
  }
  return config
})

api.interceptors.response.use(undefined, (error: unknown) => {
  // Cancelled requests and a failed token request (already converted) pass through unchanged.
  if (axios.isCancel(error) || !axios.isAxiosError(error)) throw error

  const apiError = toApiError(error)

  // The login endpoint also answers 401 to wrong credentials; that is not an expired session.
  if (apiError.kind === 'unauthorized' && error.config?.url !== LOGIN_PATH) {
    clearCsrfToken()
    handleUnauthorized?.()
  }

  // A rejected CSRF token is a 400 without field errors. Drop the token so that the user's next
  // attempt gets a new one. Writes are never repeated automatically.
  if (apiError.kind === 'badRequest') clearCsrfToken()

  throw apiError
})

function toApiError(error: AxiosError): ApiError {
  if (!error.response) return new ApiError('network')

  switch (error.response.status) {
    case 400: {
      const fieldErrors = readFieldErrors(error.response.data)
      return fieldErrors ? new ApiError('validation', fieldErrors) : new ApiError('badRequest')
    }
    case 401:
      return new ApiError('unauthorized')
    case 404:
      return new ApiError('notFound')
    case 409:
      return new ApiError('conflict')
    case 413:
      return new ApiError('tooLarge')
    case 415:
      return new ApiError('unsupportedFormat')
    case 422:
      return new ApiError('noSpeech')
    case 429:
      return new ApiError('rateLimited')
    case 502:
      return new ApiError('aiFailed')
    case 504:
      return new ApiError('aiTimeout')
    default:
      return new ApiError('server')
  }
}

/** Reads `errors` from ASP.NET Core validation problem details, e.g. { "Name": ["..."] }. */
function readFieldErrors(body: unknown): Record<string, string> | null {
  if (typeof body !== 'object' || body === null || !('errors' in body)) return null
  if (typeof body.errors !== 'object' || body.errors === null) return null

  const fieldErrors: Record<string, string> = {}
  for (const [field, fieldMessages] of Object.entries(body.errors)) {
    const message: unknown = Array.isArray(fieldMessages) ? fieldMessages[0] : undefined
    if (typeof message === 'string') {
      fieldErrors[field.charAt(0).toLowerCase() + field.slice(1)] = message
    }
  }
  return fieldErrors
}
