import { useState } from 'react'
import { Link } from 'react-router-dom'
import authService from '../api/authService'
import PasswordInput from '../components/form/PasswordInput'
import { registerSchema } from '../lib/validation/authSchemas'

// Maps the backend's RFC 7807 ValidationProblemDetails field names
// (PascalCase, matching the C# property names) to this form's field names.
// AcceptedTerms/account-level errors (backend key "") render under the
// password field since there's no dedicated "general error" field in the UI.
const BACKEND_FIELD_MAP = {
  FullName: 'fullName',
  Email: 'email',
  MobileNumber: 'mobileNumber',
  Password: 'password',
  AcceptedTerms: 'acceptedTerms',
  '': 'form',
}

const INITIAL_FORM = {
  fullName: '',
  email: '',
  mobileNumber: '',
  password: '',
  confirmPassword: '',
  acceptedTerms: false,
}

const Register = () => {
  const [form, setForm] = useState(INITIAL_FORM)
  const [fieldErrors, setFieldErrors] = useState({})
  const [loading, setLoading] = useState(false)
  const [success, setSuccess] = useState(false)

  const handleChange = (e) => {
    const { name, type, value, checked } = e.target
    setForm((prev) => ({ ...prev, [name]: type === 'checkbox' ? checked : value }))
  }

  const handleSubmit = async (e) => {
    e.preventDefault()
    setFieldErrors({})

    const result = registerSchema.safeParse(form)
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
      await authService.register({
        fullName: form.fullName,
        email: form.email,
        mobileNumber: form.mobileNumber,
        password: form.password,
        acceptedTerms: form.acceptedTerms,
      })
      setSuccess(true)
    } catch (err) {
      const backendErrors = err.response?.data?.errors
      if (backendErrors) {
        const errors = {}
        for (const [field, messages] of Object.entries(backendErrors)) {
          const key = BACKEND_FIELD_MAP[field] ?? 'form'
          errors[key] = messages[0]
        }
        setFieldErrors(errors)
      } else {
        setFieldErrors({ form: 'Something went wrong. Please try again.' })
      }
    } finally {
      setLoading(false)
    }
  }

  if (success) {
    return (
      <section className="mx-auto flex max-w-md flex-col items-center px-4 py-24 text-center sm:px-6">
        <h1 className="text-2xl font-bold text-gray-900">Check your email</h1>
        <p className="mt-3 text-gray-600">
          We&apos;ve sent a verification link to <strong>{form.email}</strong>.
          It expires in 30 minutes.
        </p>
        <Link
          to="/login"
          className="mt-8 rounded-lg bg-brand-500 px-5 py-2.5 text-sm font-semibold text-white hover:bg-brand-600"
        >
          Go to login
        </Link>
      </section>
    )
  }

  return (
    <section className="mx-auto max-w-md px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Create your account</h1>
      <p className="mt-2 text-sm text-gray-600">
        Already registered?{' '}
        <Link to="/login" className="font-medium text-brand-600 hover:text-brand-700">
          Log in
        </Link>
      </p>

      <form onSubmit={handleSubmit} className="mt-8 space-y-5">
        {fieldErrors.form && (
          <p className="rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">
            {fieldErrors.form}
          </p>
        )}

        <Field
          label="Full name"
          name="fullName"
          value={form.fullName}
          onChange={handleChange}
          error={fieldErrors.fullName}
        />
        <Field
          label="Email"
          name="email"
          type="email"
          value={form.email}
          onChange={handleChange}
          error={fieldErrors.email}
        />
        <Field
          label="Mobile number"
          name="mobileNumber"
          value={form.mobileNumber}
          onChange={handleChange}
          error={fieldErrors.mobileNumber}
        />
        <Field
          label="Password"
          name="password"
          type="password"
          value={form.password}
          onChange={handleChange}
          error={fieldErrors.password}
        />
        <Field
          label="Confirm password"
          name="confirmPassword"
          type="password"
          value={form.confirmPassword}
          onChange={handleChange}
          error={fieldErrors.confirmPassword}
        />

        <label className="flex items-start gap-2 text-sm text-gray-700">
          <input
            type="checkbox"
            name="acceptedTerms"
            checked={form.acceptedTerms}
            onChange={handleChange}
            className="mt-0.5 h-4 w-4 rounded border-gray-300 text-brand-600 focus:ring-brand-500"
          />
          <span>I accept the Terms &amp; Privacy policy.</span>
        </label>
        {fieldErrors.acceptedTerms && (
          <p className="text-sm text-red-600">{fieldErrors.acceptedTerms}</p>
        )}

        <button
          type="submit"
          disabled={loading}
          className="w-full rounded-lg bg-brand-500 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-brand-600 disabled:cursor-not-allowed disabled:opacity-60"
        >
          {loading ? 'Creating account...' : 'Create account'}
        </button>
      </form>
    </section>
  )
}

const Field = ({ label, name, type = 'text', value, onChange, error }) => {
  const errorClasses = error ? 'border-red-400 focus:ring-red-300' : 'border-gray-300 focus:ring-brand-300'

  return (
    <div>
      <label htmlFor={name} className="block text-sm font-medium text-gray-700">
        {label}
      </label>
      <div className="mt-1">
        {type === 'password' ? (
          <PasswordInput id={name} name={name} value={value} onChange={onChange} className={errorClasses} />
        ) : (
          <input
            id={name}
            name={name}
            type={type}
            value={value}
            onChange={onChange}
            className={`w-full rounded-lg border px-3 py-2 text-sm shadow-sm focus:outline-none focus:ring-2 ${errorClasses}`}
          />
        )}
      </div>
      {error && <p className="mt-1 text-sm text-red-600">{error}</p>}
    </div>
  )
}

export default Register
