import type { ReactNode } from 'react'
import { ApiError } from '../api/client'

export function Loading({ label = 'Loading' }: Readonly<{ label?: string }>) {
  return (
    <div className="loading" role="status" aria-live="polite">
      {label}
    </div>
  )
}

export function ErrorNotice({ error, children }: Readonly<{ error: unknown; children?: ReactNode }>) {
  const message = error instanceof ApiError || error instanceof Error ? error.message : 'Something went wrong.'
  return (
    <div className="notice" role="alert">
      {message}
      {children}
    </div>
  )
}

export function EmptyState({ title, children, action }: Readonly<{ title: string; children?: ReactNode; action?: ReactNode }>) {
  return (
    <div className="empty">
      <p className="empty__title">{title}</p>
      {children && <p>{children}</p>}
      {action}
    </div>
  )
}
