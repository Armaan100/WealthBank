import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import profileService from '../../api/profileService'
import authService from '../../api/authService'
import { useAuth } from '../../context/AuthContext'

// PROF-06: "Verify email -> Complete profile -> Submit KYC -> Apply", with
// the current step highlighted and a next-action CTA.
const STEP_LINKS = {
  'complete-profile': '/profile',
  'submit-kyc': '/kyc',
  apply: '/products',
}

const OnboardingTracker = () => {
  const { user } = useAuth()
  const [status, setStatus] = useState(null)
  const [resendState, setResendState] = useState('idle')

  useEffect(() => {
    profileService.getOnboardingStatus().then(({ data }) => setStatus(data))
  }, [])

  const handleResend = async () => {
    setResendState('sending')
    try {
      await authService.resendVerification(user.email)
    } finally {
      setResendState('sent')
    }
  }

  if (!status) {
    return null
  }

  return (
    <div className="mt-8 rounded-xl border border-gray-200 p-5">
      <h2 className="text-sm font-semibold text-gray-900">Onboarding</h2>

      <ol className="mt-4 flex flex-wrap gap-4">
        {status.steps.map((step, index) => (
          <li key={step.key} className="flex items-center gap-2">
            <span
              className={`flex h-6 w-6 items-center justify-center rounded-full text-xs font-semibold ${
                step.completed
                  ? 'bg-green-500 text-white'
                  : step.isCurrent
                    ? 'bg-brand-500 text-white'
                    : 'bg-gray-200 text-gray-500'
              }`}
            >
              {step.completed ? '✓' : index + 1}
            </span>
            <span className={step.isCurrent ? 'font-semibold text-gray-900' : 'text-gray-600'}>
              {step.label}
            </span>
          </li>
        ))}
      </ol>

      <p className="mt-4 text-sm text-gray-600">{status.nextAction}</p>

      {status.steps.find((s) => s.isCurrent)?.key === 'verify-email' &&
        (resendState === 'sent' ? (
          <p className="mt-3 text-sm text-gray-600">
            If that address isn&apos;t verified yet, a new link is on its way - check your inbox.
          </p>
        ) : (
          <button
            type="button"
            onClick={handleResend}
            disabled={resendState === 'sending'}
            className="mt-3 inline-block rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600 disabled:cursor-not-allowed disabled:opacity-60"
          >
            {resendState === 'sending' ? 'Sending...' : 'Resend verification email'}
          </button>
        ))}

      {STEP_LINKS[status.steps.find((s) => s.isCurrent)?.key] && (
        <Link
          to={STEP_LINKS[status.steps.find((s) => s.isCurrent).key]}
          className="mt-3 inline-block rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600"
        >
          Continue
        </Link>
      )}
    </div>
  )
}

export default OnboardingTracker
