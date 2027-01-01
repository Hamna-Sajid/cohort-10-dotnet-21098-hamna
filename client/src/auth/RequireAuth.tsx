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

/**
 * Keeps signed-in users away from the login and sign-up pages. It sends them where the login
 * page would: this guard can render before the login page's own navigation runs, and going to
 * "/" here would replace the page the user was trying to reach.
 */
export function RedirectIfSignedIn() {
  const { user } = useAuth()
  const location = useLocation()
  const from = (location.state as { from?: string } | null)?.from ?? '/'
  return user ? <Navigate to={from} replace /> : <Outlet />
}
