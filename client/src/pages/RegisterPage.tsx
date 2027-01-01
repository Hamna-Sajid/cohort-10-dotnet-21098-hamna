import { useState, type SubmitEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiError } from '../api/client'
import { useAuth } from '../auth/useAuth'
import { Field } from '../components/Field'
import { useDocumentTitle } from '../lib/useDocumentTitle'
import { isEmail, passwordProblems } from '../lib/validation'

export function RegisterPage() {
  useDocumentTitle('Create account')
  const { register } = useAuth()
  const navigate = useNavigate()

  const [fullName, setFullName] = useState('')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const [touched, setTouched] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)
  const [submitting, setSubmitting] = useState(false)

  const problems = passwordProblems(password)
  // Flag as soon as something is typed, and an empty confirmation once the form was submitted.
  const mismatch = (confirm.length > 0 || touched) && confirm !== password
  const localErrors = {
    fullName: touched && fullName.trim().length < 2 ? 'Please enter your name.' : undefined,
    email: touched && !isEmail(email) ? 'Please enter a valid email address.' : undefined,
    password: touched && problems.length > 0 ? `Needs ${problems.join(', ')}.` : undefined,
    confirm: mismatch ? 'Passwords do not match.' : undefined,
  }

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    setTouched(true)
    setError(null)
    if (fullName.trim().length < 2 || !isEmail(email) || problems.length > 0 || confirm !== password) {
      return
    }

    setSubmitting(true)
    try {
      await register({ fullName: fullName.trim(), email: email.trim(), password })
      void navigate('/', { replace: true })
    } catch (err) {
      setError(err instanceof ApiError ? err : new ApiError(0, 'Sign up failed.'))
      setSubmitting(false)
    }
  }

  const serverFieldError = error && (error.field('fullName') || error.field('email') || error.field('password'))

  return (
    <form className="auth__form stack" onSubmit={handleSubmit} noValidate>
      <div>
        <span className="eyebrow">A fresh page</span>
        <h1 className="auth__title">Create account</h1>
      </div>

      {error && !serverFieldError && (
        <div className="notice" role="alert">
          {error.message}
        </div>
      )}

      <Field label="Full name" error={localErrors.fullName ?? error?.field('fullName')}>
        {(props) => (
          <input
            {...props}
            className="input"
            autoComplete="name"
            value={fullName}
            onChange={(e) => setFullName(e.target.value)}
          />
        )}
      </Field>

      <Field label="Email" error={localErrors.email ?? error?.field('email')}>
        {(props) => (
          <input
            {...props}
            className="input"
            type="email"
            autoComplete="email"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
          />
        )}
      </Field>

      <Field
        label="Password"
        hint="8+ characters with upper and lower case letters and a digit."
        error={localErrors.password ?? error?.field('password')}
      >
        {(props) => (
          <input
            {...props}
            className="input"
            type="password"
            autoComplete="new-password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
          />
        )}
      </Field>

      <Field label="Confirm password" error={localErrors.confirm}>
        {(props) => (
          <input
            {...props}
            className="input"
            type="password"
            autoComplete="new-password"
            value={confirm}
            onChange={(e) => setConfirm(e.target.value)}
          />
        )}
      </Field>

      <button type="submit" className="btn btn--primary btn--block" disabled={submitting}>
        {submitting ? 'Creating account…' : 'Create account'}
      </button>

      <p className="auth__switch">
        Already have an account? <Link to="/login">Sign in</Link>
      </p>
    </form>
  )
}
