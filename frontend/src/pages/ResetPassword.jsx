import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import authService from '../api/authService'
import PasswordInput from '../components/form/PasswordInput'
import { resetPasswordSchema } from '../lib/validation/authSchemas'

// Reached by clicking the link in the "forgot password" email - see
// ForgotPasswordAsync (backend) for how that link is built:
// `{FrontendBaseUrl}/reset-password?userId=...&token=...`.
const ResetPassword = () => {
  const [searchParams] = useSearchParams()
  const userId = searchParams.get('userId')
  const token = searchParams.get('token')
  const hasParams = Boolean(userId && token)

  const [form, setForm] = useState({ newPassword: '', confirmPassword: '' })
  const [fieldErrors, setFieldErrors] = useState({})
  const [loading, setLoading] = useState(false)
  const [success, setSuccess] = useState(false)

  const handleChange = (e) => {
    setForm((prev) => ({ ...prev, [e.target.name]: e.target.value }))
  }

  const handleSubmit = async (e) => {
    e.preventDefault()
    setFieldErrors({})

    const result = resetPasswordSchema.safeParse(form)
    if (!result.success) {
      const errors = {}
      for (const issue of result.error.issues) {
        errors[issue.path[0]] = issue.message
      }
      setFieldErrors(errors)
      return
    }

    setLoading(true)
    try {
      await authService.resetPassword(userId, token, form.newPassword)
      setSuccess(true)
    } catch (err) {
      const backendErrors = err.response?.data?.errors
      const message = backendErrors
        ? Object.values(backendErrors)[0]?.[0]
        : 'This reset link is invalid or has expired.'
      setFieldErrors({ form: message })
    } finally {
      setLoading(false)
    }
  }

  if (!hasParams) {
    return (
      <section className="mx-auto flex max-w-md flex-col items-center px-4 py-24 text-center sm:px-6">
        <h1 className="text-2xl font-bold text-gray-900">Link invalid</h1>
        <p className="mt-3 text-gray-600">This reset link is missing or malformed.</p>
        <Link
          to="/forgot-password"
          className="mt-8 rounded-lg bg-brand-500 px-5 py-2.5 text-sm font-semibold text-white hover:bg-brand-600"
        >
          Request a new link
        </Link>
      </section>
    )
  }

  if (success) {
    return (
      <section className="mx-auto flex max-w-md flex-col items-center px-4 py-24 text-center sm:px-6">
        <h1 className="text-2xl font-bold text-gray-900">Password changed</h1>
        <p className="mt-3 text-gray-600">
          You&apos;ve been logged out of every device as a security measure. Log in with your new password.
        </p>
        <Link
          to="/login"
          className="mt-8 rounded-lg bg-brand-500 px-5 py-2.5 text-sm font-semibold text-white hover:bg-brand-600"
        >
          Log in
        </Link>
      </section>
    )
  }

  return (
    <section className="mx-auto max-w-md px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Choose a new password</h1>

      <form onSubmit={handleSubmit} className="mt-8 space-y-5">
        {fieldErrors.form && (
          <p className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{fieldErrors.form}</p>
        )}

        <div>
          <label htmlFor="newPassword" className="block text-sm font-medium text-gray-700">
            New password
          </label>
          <div className="mt-1">
            <PasswordInput
              id="newPassword"
              name="newPassword"
              value={form.newPassword}
              onChange={handleChange}
              autoComplete="new-password"
              className={fieldErrors.newPassword ? 'border-red-400 focus:ring-red-300' : ''}
            />
          </div>
          {fieldErrors.newPassword && (
            <p className="mt-1 text-sm text-red-600">{fieldErrors.newPassword}</p>
          )}
        </div>

        <div>
          <label htmlFor="confirmPassword" className="block text-sm font-medium text-gray-700">
            Confirm new password
          </label>
          <div className="mt-1">
            <PasswordInput
              id="confirmPassword"
              name="confirmPassword"
              value={form.confirmPassword}
              onChange={handleChange}
              autoComplete="new-password"
              className={fieldErrors.confirmPassword ? 'border-red-400 focus:ring-red-300' : ''}
            />
          </div>
          {fieldErrors.confirmPassword && (
            <p className="mt-1 text-sm text-red-600">{fieldErrors.confirmPassword}</p>
          )}
        </div>

        <button
          type="submit"
          disabled={loading}
          className="w-full rounded-lg bg-brand-500 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-brand-600 disabled:cursor-not-allowed disabled:opacity-60"
        >
          {loading ? 'Changing password...' : 'Change password'}
        </button>
      </form>
    </section>
  )
}

export default ResetPassword
