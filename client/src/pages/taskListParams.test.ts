import { describe, expect, it } from 'vitest'
import { hasActiveFilters, PAGE_SIZE, queryFromParams } from './taskListParams'

describe('queryFromParams', () => {
  it('defaults to newest first, page 1', () => {
    expect(queryFromParams(new URLSearchParams())).toEqual({
      search: undefined,
      status: undefined,
      priority: undefined,
      categoryId: undefined,
      assignedToId: undefined,
      overdue: undefined,
      sortBy: 'CreatedAt',
      sortDescending: true,
      page: 1,
      pageSize: PAGE_SIZE,
    })
  })

  it('reads valid filters from the URL', () => {
    const query = queryFromParams(
      new URLSearchParams('search=%20report%20&status=InProgress&priority=High&overdue=true&sortBy=DueDate&page=3'),
    )
    expect(query).toMatchObject({
      search: 'report',
      status: 'InProgress',
      priority: 'High',
      overdue: true,
      sortBy: 'DueDate',
      sortDescending: false,
      page: 3,
    })
  })

  it('ignores values the API would reject', () => {
    const query = queryFromParams(new URLSearchParams('status=Done&priority=Urgent&sortBy=Nope&page=-4'))
    expect(query.status).toBeUndefined()
    expect(query.priority).toBeUndefined()
    expect(query.sortBy).toBe('CreatedAt')
    expect(query.page).toBe(1)
  })
})

it('knows when any filter is active', () => {
  expect(hasActiveFilters(queryFromParams(new URLSearchParams('sortBy=Title')))).toBe(false)
  expect(hasActiveFilters(queryFromParams(new URLSearchParams('overdue=true')))).toBe(true)
})
