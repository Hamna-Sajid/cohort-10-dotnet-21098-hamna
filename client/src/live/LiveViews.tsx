import { Link } from 'react-router'
import type { LiveStatus } from './connection'
import type { LiveNotice } from './useLiveUpdates'

const STATUS_TEXT: Record<LiveStatus, { label: string; title: string }> = {
  connecting: { label: 'Connecting', title: 'Connecting to live updates…' },
  live: { label: 'Live', title: 'Changes by others appear as they happen.' },
  reconnecting: { label: 'Reconnecting', title: 'Connection lost. Trying again…' },
  offline: { label: 'Offline', title: 'Live updates are paused. Refresh to see the latest.' },
}

export function LiveIndicator({ status }: Readonly<{ status: LiveStatus }>) {
  const { label, title } = STATUS_TEXT[status]
  return (
    <output className={`live live--${status}`} title={title}>
      <i aria-hidden="true" />
      {label}
    </output>
  )
}

/** Small "dispatch" slips in the corner announcing changes made by other people. */
export function LiveNotices({ notices, onDismiss }: Readonly<{ notices: LiveNotice[]; onDismiss: (id: number) => void }>) {
  return (
    <section className="dispatches" aria-live="polite" aria-label="Live updates">
      {notices.map((notice) => (
        <div key={notice.id} className="dispatch">
          <span className="dispatch__eyebrow">Dispatch</span>
          <p className="dispatch__text">
            {notice.href ? (
              <Link to={notice.href} onClick={() => onDismiss(notice.id)}>
                {notice.text}
              </Link>
            ) : (
              notice.text
            )}
          </p>
          <button type="button" className="dispatch__close" aria-label="Dismiss" onClick={() => onDismiss(notice.id)}>
            ×
          </button>
        </div>
      ))}
    </section>
  )
}
