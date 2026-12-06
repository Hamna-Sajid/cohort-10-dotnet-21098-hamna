import { Outlet } from 'react-router'

/** Split page for sign in / sign up: an editorial cover on the left, the form on the right. */
export function AuthLayout() {
  return (
    <div className="auth">
      <aside className="auth__cover" aria-hidden="true">
        <div className="wordmark auth__wordmark">
          Ledger<span>.</span>
        </div>
        <div>
          <p className="auth__quote">
            Everything you mean to do, <em>written&nbsp;down.</em>
          </p>
          <p className="auth__note">
            Keep tasks on cards, file them by category, and see at a glance what is pending, moving, or done.
          </p>
        </div>
        <ol className="auth__ledger">
          <li>
            <span>01</span> Write it down
          </li>
          <li>
            <span>02</span> Give it a date
          </li>
          <li>
            <span>03</span> Strike it through
          </li>
        </ol>
      </aside>
      <main className="auth__panel" id="main">
        <Outlet />
      </main>
    </div>
  )
}
