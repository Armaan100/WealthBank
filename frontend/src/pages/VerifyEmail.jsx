import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import authService from '../api/authService'

// Reached by clicking the link in the verification email - see
// SendVerificationEmailAsync (backend) for how that link is built:
// `{FrontendBaseUrl}/verify-email?userId=...&token=...`. This page's only
// job is to read those two query params and hand them to the API; the
// actual verification logic (and the AUTH-10 security-stamp rotation that
// invalidates OLD links) all lives server-side.
const VerifyEmail = () => {
  const [searchParams] = useSearchParams()
  const userId = searchParams.get('userId')
  const token = searchParams.get('token')

  // Missing params is known synchronously from the URL itself - no need to
  // route it through an effect + setState round-trip just to render the
  // same error state an effect would eventually produce.
  const hasParams = Boolean(userId && token)

  const [status, setStatus] = useState(hasParams ? 'pending' : 'error')

  useEffect(() => {
    if (!hasParams) {
      return
    }

    authService
      .confirmEmail(userId, token)
      .then(() => setStatus('success'))
      .catch(() => setStatus('error'))
  }, [hasParams, userId, token])

  return (
    <section className="mx-auto flex max-w-md flex-col items-center px-4 py-24 text-center sm:px-6">
      {status === 'pending' && <p className="text-gray-600">Verifying your email...</p>}

      {status === 'success' && (
        <>
          <h1 className="text-2xl font-bold text-gray-900">Email verified</h1>
          <p className="mt-3 text-gray-600">
            Your email address has been confirmed. You can now log in.
          </p>
          <Link
            to="/login"
            className="mt-8 rounded-lg bg-brand-500 px-5 py-2.5 text-sm font-semibold text-white hover:bg-brand-600"
          >
            Log in
          </Link>
        </>
      )}

      {status === 'error' && <ResendForm />}
    </section>
  )
}

// Shown when the link is missing its params, already used, or expired
// (AUTH-03's 30-minute window, or AUTH-10's "requesting a new link
// invalidates the previous one"). The customer just types their email
// again - we deliberately don't try to guess it from the broken link.
const ResendForm = () => {
  const [email, setEmail] = useState('')
  const [sent, setSent] = useState(false)
  const [loading, setLoading] = useState(false)

  const handleSubmit = async (e) => {
    e.preventDefault()
    setLoading(true)
    try {
      await authService.resendVerification(email)
    } finally {
      // Always show the same confirmation, regardless of outcome - the
      // backend already guarantees an identical response either way
      // (AUTH-10's anti-enumeration design), so the UI shouldn't branch
      // on something it was never told.
      setSent(true)
      setLoading(false)
    }
  }

  if (sent) {
    return (
      <>
        <h1 className="text-2xl font-bold text-gray-900">Check your email</h1>
        <p className="mt-3 text-gray-600">
          If an account with that email exists and isn&apos;t verified yet, we&apos;ve sent a new link.
        </p>
      </>
    )
  }

  return (
    <>
      <h1 className="text-2xl font-bold text-gray-900">Link invalid or expired</h1>
      <p className="mt-3 text-gray-600">
        Verification links expire after 30 minutes. Enter your email to get a new one.
      </p>
      <form onSubmit={handleSubmit} className="mt-6 w-full space-y-3">
        <input
          type="email"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          required
          placeholder="you@example.com"
          className="w-full rounded-lg border border-gray-300 px-3 py-2 text-sm shadow-sm focus:outline-none focus:ring-2 focus:ring-brand-300"
        />
        <button
          type="submit"
          disabled={loading}
          className="w-full rounded-lg bg-brand-500 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-brand-600 disabled:cursor-not-allowed disabled:opacity-60"
        >
          {loading ? 'Sending...' : 'Resend verification email'}
        </button>
      </form>
    </>
  )
}

export default VerifyEmail
