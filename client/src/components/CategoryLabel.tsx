import type { CSSProperties } from 'react'
import type { Category } from '../api/types'

export function CategoryLabel({ category }: Readonly<{ category: Category | null }>) {
  return (
    <span className="index-card__category">
      <span className="dot" style={{ '--dot': category?.color } as CSSProperties} aria-hidden="true" />
      {category?.name ?? 'Uncategorised'}
    </span>
  )
}
