import { Link } from 'react-router'
import { useDocumentTitle } from '../lib/useDocumentTitle'

export function NotFoundPage() {
  useDocumentTitle('Not found')
  return (
    <div className="page">
      <span className="eyebrow">Error 404</span>
      <h1 className="display" style={{ margin: '0.75rem 0 1.5rem' }}>
        This page was <em>torn out.</em>
      </h1>
      <Link to="/" className="btn btn--primary">
        Back to the overview
      </Link>
    </div>
  )
}
