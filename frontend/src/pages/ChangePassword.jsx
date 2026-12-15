import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import authService from '../api/authService'
import PasswordInput from '../components/form/PasswordInput'
import { useAuth } from '../context/AuthContext'

// AUTH-09 (forced, for a brand-new staff account) and general self-service
// password changes (anyone can land here voluntarily too).
const ChangePassword = () => {
  const { user, applySession } = useAuth()
  const navigate = useNavigate()
  const [currentPassword, setCurrentPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  const handleSubmit = async (e) => {
    e.preventDefault()
    setError('')
    setBusy(true)
    try {
      const { data } = await authService.changePassword(currentPassword, newPassword)
      applySession(data)
      navigate('/dashboard', { replace: true })
    } catch (err) {
      const backendErrors = err.response?.data?.errors
      const message = backendErrors
        ? Object.values(backendErrors)[0]?.[0]
        : 'Could not change your password. Check your current password and try again.'
      setError(message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="mx-auto max-w-md px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Change your password</h1>
      {user?.mustChangePassword && (
        <p className="mt-2 text-sm text-gray-600">
          Your account was just created with a temporary password. Choose a new one to continue.
        </p>
      )}

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      <form onSubmit={handleSubmit} className="mt-6 space-y-4">
        <label className="block text-sm">
          <span className="text-gray-700">Current password</span>
          <div className="mt-1">
            <PasswordInput
              value={currentPassword}
              onChange={(e) => setCurrentPassword(e.target.value)}
              required
              autoComplete="current-password"
            />
          </div>
        </label>

        <label className="block text-sm">
          <span className="text-gray-700">New password</span>
          <div className="mt-1">
            <PasswordInput
              value={newPassword}
              onChange={(e) => setNewPassword(e.target.value)}
              required
              autoComplete="new-password"
            />
          </div>
          <span className="mt-1 block text-xs text-gray-500">At least 8 characters, with an uppercase letter, lowercase letter, digit, and symbol.</span>
        </label>

        <button
          type="submit"
          disabled={busy}
          className="rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600 disabled:opacity-60"
        >
          Change password
        </button>
      </form>
    </section>
  )
}

export default ChangePassword
