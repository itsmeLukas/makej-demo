import { Navigate, Outlet, useLocation } from 'react-router'
import { useAuth } from './AuthContext'

/** UX only: the API checks the session on every request. */
export function RequireAuth() {
  const { session } = useAuth()
  const location = useLocation()

  if (session.status !== 'authenticated') {
    return <Navigate to="/login" replace state={{ from: location.pathname }} />
  }

  return <Outlet />
}
