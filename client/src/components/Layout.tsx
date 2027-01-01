import { Link, NavLink, Outlet, useLocation } from 'react-router'
import { useAuth } from '../auth/useAuth'
import { initials } from '../lib/format'
import { LiveIndicator, LiveNotices } from '../live/LiveViews'
import { useLiveUpdates } from '../live/useLiveUpdates'

const today = () =>
  new Date().toLocaleDateString('en-GB', { weekday: 'short', day: '2-digit', month: 'short', year: 'numeric' })

export function Layout() {
  const { user, isAdmin } = useAuth()
  const { pathname } = useLocation()
  const onTaskPage = pathname.startsWith('/tasks') && pathname !== '/tasks/new'
  const live = useLiveUpdates()

  return (
    <>
      <a className="sr-only" href="#main">
        Skip to content
      </a>
      <header className="masthead">
        <div className="masthead__inner">
          <Link to="/" className="wordmark" aria-label="Ledger, home">
            Ledger<span>.</span>
          </Link>
          <nav className="nav" aria-label="Main">
            <NavLink to="/" end>
              Overview
            </NavLink>
            <NavLink to="/tasks" className={() => (onTaskPage ? 'active' : undefined)}>
              Tasks
            </NavLink>
            <NavLink to="/tasks/new">New entry</NavLink>
          </nav>
          <div className="masthead__meta">
            <LiveIndicator status={live.status} />
            <span className="masthead__date">
              {today()}
              {isAdmin && ' · Admin'}
            </span>
            {user && (
              <Link to="/profile" className="avatar" title={`${user.fullName}: profile`}>
                {initials(user.fullName)}
              </Link>
            )}
          </div>
        </div>
      </header>
      <main id="main">
        <Outlet />
      </main>
      <LiveNotices notices={live.notices} onDismiss={live.dismiss} />
    </>
  )
}
