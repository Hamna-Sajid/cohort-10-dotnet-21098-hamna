/** Mirrors the server's password policy so people get feedback before submitting. */
export function passwordProblems(password: string): string[] {
  const problems: string[] = []
  if (password.length < 8) problems.push('at least 8 characters')
  if (!/[a-z]/.test(password)) problems.push('a lowercase letter')
  if (!/[A-Z]/.test(password)) problems.push('an uppercase letter')
  if (!/\d/.test(password)) problems.push('a digit')
  return problems
}

/** Something@domain.tld with no spaces: a sanity check, the server has the final say. */
export function isEmail(value: string): boolean {
  const email = value.trim()
  const at = email.indexOf('@')
  if (at < 1 || at !== email.lastIndexOf('@') || /\s/.test(email)) return false
  const domain = email.slice(at + 1)
  const dot = domain.lastIndexOf('.')
  return dot > 0 && dot < domain.length - 1
}
