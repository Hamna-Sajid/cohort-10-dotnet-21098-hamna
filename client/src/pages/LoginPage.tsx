import { useState, type SubmitEvent } from 'react'
import { Link, useLocation, useNavigate } from 'react-router'
import { ApiError } from '../api/client'
import { useAuth } from '../auth/useAuth'
import { Field } from '../components/Field'
import { useDocumentTitle } from '../lib/useDocumentTitle'

export function LoginPage() {
  useDocumentTitle('Sign in')
  const { login } = useAuth()
  const navigate = useNavigate()
  const location = useLocation()
  const from = (location.state as { from?: string } | null)?.from ?? '/'

  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<ApiError | null>(null)
  const [submitting, setSubmitting] = useState(false)

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    setSubmitting(true)
    setError(null)
    try {
      await login({ email: email.trim(), password })
      void navigate(from, { replace: true })
    } catch (err) {
      setError(err instanceof ApiError ? err : new ApiError(0, 'Sign in failed.'))
      setSubmitting(false)
    }
  }

  return (
    <form className="auth__form stack" onSubmit={handleSubmit} noValidate>
      <div>
        <span className="eyebrow">Welcome back</span>
        <h1 className="auth__title">Sign in</h1>
      </div>

      {error && !error.field('email') && !error.field('password') && (
        <div className="notice" role="alert">
          {error.message}
        </div>
      )}

      <Field label="Email" error={error?.field('email')}>
        {(props) => (
          <input
            {...props}
            className="input"
            type="email"
            autoComplete="email"
            required
            value={email}
            onChange={(e) => setEmail(e.target.value)}
          />
        )}
      </Field>

      <Field label="Password" error={error?.field('password')}>
        {(props) => (
          <input
            {...props}
            className="input"
            type="password"
            autoComplete="current-password"
            required
            value={password}
            onChange={(e) => setPassword(e.target.value)}
          />
        )}
      </Field>

      <button type="submit" className="btn btn--primary btn--block" disabled={submitting}>
        {submitting ? 'Signing in…' : 'Sign in'}
      </button>

      <p className="auth__switch">
        New here? <Link to="/register">Create an account</Link>
      </p>
    </form>
  )
}
