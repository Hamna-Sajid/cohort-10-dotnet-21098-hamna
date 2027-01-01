import { useNavigate } from 'react-router'
import { useDashboard, useMe } from '../api/hooks'
import { useAuth } from '../auth/useAuth'
import { ErrorNotice, Loading } from '../components/States'
import { formatDate, initials } from '../lib/format'
import { useDocumentTitle } from '../lib/useDocumentTitle'

export function ProfilePage() {
  useDocumentTitle('Profile')
  const { logout } = useAuth()
  const navigate = useNavigate()
  const me = useMe()
  const summary = useDashboard()

  // "…" while counting; a dash only once the counts have failed (the notice explains why).
  const countPlaceholder = summary.isError ? '—' : '…'

  function handleLogout() {
    logout()
    void navigate('/login', { replace: true })
  }

  return (
    <div className="page">
      <header className="page-head">
        <div>
          <span className="eyebrow">Profile</span>
          <h1 className="display">
            Your <em>card</em>
          </h1>
        </div>
      </header>

      {me.isPending && <Loading />}
      {me.isError && <ErrorNotice error={me.error} />}
      <div className="profile">
        {me.data && (
          <article className="library-card" aria-label="User details">
            <div className="library-card__head">
              <span className="eyebrow">Ledger · member card</span>
              <span className={`stamp library-card__role library-card__role--${me.data.roles[0] ?? 'User'}`}>
                {me.data.roles.join(' · ') || 'User'}
              </span>
            </div>
            <div className="library-card__body">
              <span className="avatar library-card__avatar" aria-hidden="true">
                {initials(me.data.fullName)}
              </span>
              <div>
                <h2 className="library-card__name">{me.data.fullName}</h2>
                <p className="mono">{me.data.email}</p>
              </div>
            </div>
            <dl className="library-card__rows">
              <div>
                <dt>Member since</dt>
                <dd>{formatDate(me.data.createdAt)}</dd>
              </div>
              <div>
                <dt>{summary.data?.isAllTasks ? 'Tasks overseen' : 'Tasks on file'}</dt>
                <dd>{summary.data?.total ?? countPlaceholder}</dd>
              </div>
              <div>
                <dt>Completed</dt>
                <dd>{summary.data?.completed ?? countPlaceholder}</dd>
              </div>
              <div>
                <dt>Card no.</dt>
                <dd>{me.data.id.slice(0, 8).toUpperCase()}</dd>
              </div>
            </dl>
            {summary.isError && <ErrorNotice error={summary.error}> Task counts are not available.</ErrorNotice>}
          </article>
        )}

        {/* Outside the card: signing out must work even when the profile cannot be loaded. */}
        <div className="profile__aside stack">
          <p className="lede">Signing out removes your session from this browser. Your tasks stay safely on file.</p>
          <button type="button" className="btn btn--danger" onClick={handleLogout}>
            Sign out
          </button>
        </div>
      </div>
    </div>
  )
}
