import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { onUnauthorized } from '../../api/client'
import { isApiError } from '../../api/errors'
import { AuthContext, type Session } from './AuthContext'
import { getCurrentUser, login, logout, type Credentials } from './authApi'

export function AuthProvider({ children }: { children: ReactNode }) {
  const [session, setSession] = useState<Session>({ status: 'loading' })
  const [attempt, setAttempt] = useState(0)

  // Any 401 except a failed login ends the session, including the first check below.
  useEffect(
    () =>
      onUnauthorized(() =>
        setSession((current) =>
          current.status === 'anonymous'
            ? current
            : { status: 'anonymous', expired: current.status === 'authenticated' },
        ),
      ),
    [],
  )

  useEffect(() => {
    const controller = new AbortController()

    getCurrentUser(controller.signal).then(
      (user) => setSession({ status: 'authenticated', user }),
      (error: unknown) => {
        if (controller.signal.aborted || isApiError(error, 'unauthorized')) return
        setSession({ status: 'error', error })
      },
    )

    return () => controller.abort()
  }, [attempt])

  const signIn = useCallback(async (credentials: Credentials) => {
    await login(credentials)
    setSession({ status: 'authenticated', user: await getCurrentUser() })
  }, [])

  const signOut = useCallback(async () => {
    try {
      await logout()
    } catch (error) {
      // The session is already gone, which is what the user asked for.
      if (!isApiError(error, 'unauthorized')) throw error
    }
    setSession({ status: 'anonymous', expired: false })
  }, [])

  const retry = useCallback(() => {
    setSession({ status: 'loading' })
    setAttempt((current) => current + 1)
  }, [])

  const value = useMemo(
    () => ({ session, signIn, signOut, retry }),
    [session, signIn, signOut, retry],
  )

  return <AuthContext value={value}>{children}</AuthContext>
}
