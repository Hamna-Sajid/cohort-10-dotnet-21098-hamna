import { Link, NavLink, Outlet, useLocation } from 'react-router'
import { useAuth } from '../auth/useAuth'
import { initials } from '../lib/format'

const today = () =>
  new Date().toLocaleDateString('en-GB', { weekday: 'short', day: '2-digit', month: 'short', year: 'numeric' })

export function Layout() {
  const { user, isAdmin } = useAuth()
  const { pathname } = useLocation()
  const onTaskPage = pathname.startsWith('/tasks') && pathname !== '/tasks/new'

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
    </>
  )
}
