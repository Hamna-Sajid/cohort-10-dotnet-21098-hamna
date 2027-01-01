import { describe, expect, it } from 'vitest'
import { isEmail, passwordProblems } from './validation'

describe('passwordProblems', () => {
  it('accepts a password that meets the server policy', () => {
    expect(passwordProblems('Passw0rdOk')).toEqual([])
  })

  it('lists every missing requirement', () => {
    expect(passwordProblems('abc')).toEqual(['at least 8 characters', 'an uppercase letter', 'a digit'])
  })
})

describe('isEmail', () => {
  it.each(['sara@example.com', ' sara@example.co.uk '])('accepts %s', (value) => expect(isEmail(value)).toBe(true))
  it.each(['sara', 'sara@', '@example.com', 'sa ra@example.com'])('rejects %s', (value) =>
    expect(isEmail(value)).toBe(false),
  )
})
