import { http, HttpResponse } from 'msw'
import { server } from '../test/server'
import { api, onUnauthorized } from './client'
import { ApiError } from './errors'

/** Issues token-1, token-2, ... so that tests can tell a reused token from a new one. */
function serveTokens() {
  const tokens = { issued: 0 }
  server.use(
    http.get('/api/auth/csrf', () => {
      tokens.issued += 1
      return HttpResponse.json({ token: `token-${tokens.issued}` })
    }),
  )
  return tokens
}

/** Answers POST /api/things with the given responses in order and records the tokens it received. */
function serveThings(...responses: (() => Response)[]) {
  const received: (string | null)[] = []
  server.use(
    http.post('/api/things', ({ request }) => {
      received.push(request.headers.get('X-CSRF-TOKEN'))
      const respond = responses[Math.min(received.length, responses.length) - 1]
      return respond?.() ?? new HttpResponse(null, { status: 204 })
    }),
  )
  return received
}

const noContent = () => new HttpResponse(null, { status: 204 })
const status = (code: number) => () => HttpResponse.json({ status: code }, { status: code })

async function catchError(promise: Promise<unknown>): Promise<ApiError> {
  const error = await promise.then(
    () => null,
    (reason: unknown) => reason,
  )
  expect(error).toBeInstanceOf(ApiError)
  return error as ApiError
}

describe('CSRF token', () => {
  it('is not requested or sent for reads', async () => {
    const tokens = serveTokens()
    let header: string | null = 'not called'
    server.use(
      http.get('/api/things', ({ request }) => {
        header = request.headers.get('X-CSRF-TOKEN')
        return HttpResponse.json([])
      }),
    )

    await api.get('/things')

    expect(header).toBeNull()
    expect(tokens.issued).toBe(0)
  })

  it('is requested once and shared by parallel and later writes', async () => {
    const tokens = serveTokens()
    const received = serveThings(noContent)

    await Promise.all([api.post('/things'), api.post('/things')])
    await api.post('/things')

    expect(received).toEqual(['token-1', 'token-1', 'token-1'])
    expect(tokens.issued).toBe(1)
  })

  it('is replaced after a 400 without field errors, and the write is not repeated', async () => {
    serveTokens()
    const received = serveThings(status(400), noContent)

    const error = await catchError(api.post('/things'))
    expect(error.kind).toBe('badRequest')
    expect(received).toEqual(['token-1'])

    await api.post('/things')
    expect(received).toEqual(['token-1', 'token-2'])
  })

  it('is kept after a validation error', async () => {
    serveTokens()
    const received = serveThings(
      () => HttpResponse.json({ errors: { Name: ['Too long.'] } }, { status: 400 }),
      noContent,
    )

    const error = await catchError(api.post('/things'))
    expect(error.kind).toBe('validation')
    expect(error.fieldErrors).toEqual({ name: 'Too long.' })

    await api.post('/things')
    expect(received).toEqual(['token-1', 'token-1'])
  })

  it('is replaced after a 401', async () => {
    serveTokens()
    const received = serveThings(status(401), noContent)

    await catchError(api.post('/things'))
    await api.post('/things')

    expect(received).toEqual(['token-1', 'token-2'])
  })

  it('is requested again when the first token request fails', async () => {
    server.use(http.get('/api/auth/csrf', () => HttpResponse.error()))
    const received = serveThings(noContent)

    const error = await catchError(api.post('/things'))
    expect(error.kind).toBe('network')
    expect(received).toEqual([])

    serveTokens()
    await api.post('/things')
    expect(received).toEqual(['token-1'])
  })
})

describe('unauthorized handler', () => {
  it('runs for a 401 from the API but not for wrong login credentials', async () => {
    serveTokens()
    serveThings(status(401))
    server.use(http.post('/api/auth/login', status(401)))
    const handler = vi.fn()
    const cleanup = onUnauthorized(handler)

    await catchError(api.post('/auth/login'))
    expect(handler).not.toHaveBeenCalled()

    await catchError(api.post('/things'))
    expect(handler).toHaveBeenCalledOnce()
    cleanup()
  })
})

describe('error mapping', () => {
  it.each([
    [404, 'notFound'],
    [409, 'conflict'],
    [413, 'tooLarge'],
    [415, 'unsupportedFormat'],
    [422, 'noSpeech'],
    [429, 'rateLimited'],
    [500, 'server'],
    [502, 'aiFailed'],
    [504, 'aiTimeout'],
  ])('maps %i to %s', async (code, kind) => {
    server.use(http.get('/api/things', status(code)))

    expect((await catchError(api.get('/things'))).kind).toBe(kind)
  })
})
