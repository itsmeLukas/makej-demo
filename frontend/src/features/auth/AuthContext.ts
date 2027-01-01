import { createContext, useContext } from 'react'
import type { Credentials, CurrentUser } from './authApi'

export type Session =
  | { status: 'loading' }
  | { status: 'error'; error: unknown }
  | { status: 'anonymous'; expired: boolean }
  | { status: 'authenticated'; user: CurrentUser }

export interface AuthContextValue {
  session: Session
  signIn: (credentials: Credentials) => Promise<void>
  signOut: () => Promise<void>
  retry: () => void
}

export const AuthContext = createContext<AuthContextValue | null>(null)

export function useAuth(): AuthContextValue {
  const value = useContext(AuthContext)
  if (!value) throw new Error('useAuth must be used inside AuthProvider.')
  return value
}
