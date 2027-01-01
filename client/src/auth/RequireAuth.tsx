import { Navigate, Outlet, useLocation } from 'react-router'
import { useAuth } from './useAuth'

/** Sends signed-out visitors to the login page, remembering where they were headed. */
export function RequireAuth() {
  const { user } = useAuth()
  const location = useLocation()

  if (!user) {
    return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />
  }
  return <Outlet />
}

/** Keeps signed-in users away from the login and sign-up pages. */
export function RedirectIfSignedIn() {
  const { user } = useAuth()
  return user ? <Navigate to="/" replace /> : <Outlet />
}
