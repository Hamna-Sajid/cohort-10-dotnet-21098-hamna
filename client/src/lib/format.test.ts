import { describe, expect, it } from 'vitest'
import { firstName, fromLocalInput, greeting, initials, pluralize, relativeDay, toLocalInput } from './format'

describe('relativeDay', () => {
  const now = new Date(2026, 11, 6, 15, 0)

  it.each([
    [new Date(2026, 11, 6, 9, 0), 'today'],
    [new Date(2026, 11, 7, 23, 0), 'tomorrow'],
    [new Date(2026, 11, 5, 1, 0), 'yesterday'],
    [new Date(2026, 11, 10, 8, 0), 'in 4 days'],
    [new Date(2026, 11, 1, 8, 0), '5 days ago'],
  ])('describes %s as "%s"', (date, expected) => {
    expect(relativeDay(date.toISOString(), now)).toBe(expected)
  })
})

describe('greeting', () => {
  it.each([
    [3, 'Working late'],
    [9, 'Good morning'],
    [14, 'Good afternoon'],
    [20, 'Good evening'],
  ])('at %i:00 says "%s"', (hour, expected) => {
    expect(greeting(new Date(2026, 0, 1, hour))).toBe(expected)
  })
})

describe('names', () => {
  it('takes initials from first and last name', () => {
    expect(initials('Sara Noor Khan')).toBe('SK')
    expect(initials('Administrator')).toBe('AD')
    expect(initials('  ')).toBe('?')
  })

  it('takes the first name', () => {
    expect(firstName('  Sara Khan ')).toBe('Sara')
  })
})

describe('datetime-local conversion', () => {
  it('round-trips a UTC timestamp through local input format', () => {
    const iso = '2026-12-09T09:30:00.000Z'
    expect(fromLocalInput(toLocalInput(iso))).toBe(iso)
  })

  it('treats empty or invalid values as no date', () => {
    expect(toLocalInput(null)).toBe('')
    expect(fromLocalInput('')).toBeNull()
    expect(fromLocalInput('not a date')).toBeNull()
  })
})

it('pluralizes counts', () => {
  expect(pluralize(1, 'entry', 'entries')).toBe('1 entry')
  expect(pluralize(3, 'entry', 'entries')).toBe('3 entries')
  expect(pluralize(0, 'task')).toBe('0 tasks')
})
