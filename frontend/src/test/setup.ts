import '@testing-library/jest-dom/vitest'
import { clearCsrfToken } from '../api/client'
import { server } from './server'

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }))
afterEach(() => {
  server.resetHandlers()
  clearCsrfToken()
})
afterAll(() => server.close())
