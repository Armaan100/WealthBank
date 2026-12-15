import { useEffect, useState } from 'react'
import adminService from '../../api/adminService'
import { useAuth } from '../../context/AuthContext'

// The Main Admin alone can mint SubAdmins; a SubAdmin can only create
// front-line staff - mirrors AdminService's MainAdminCreatableRoles /
// SubAdminCreatableRoles server-side.
const MAIN_ADMIN_ROLES = ['SubAdmin', 'Officer', 'Agent']
const SUB_ADMIN_ROLES = ['Officer', 'Agent']

// ADM-01.
const StaffManagement = () => {
  const { user } = useAuth()
  const isMainAdmin = user?.roles?.includes('Admin')
  const availableRoles = isMainAdmin ? MAIN_ADMIN_ROLES : SUB_ADMIN_ROLES

  const [staff, setStaff] = useState(null)
  const [fullName, setFullName] = useState('')
  const [email, setEmail] = useState('')
  const [role, setRole] = useState(availableRoles[0])
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)

  const load = async () => {
    const { data } = await adminService.getStaffUsers()
    setStaff(data)
  }

  useEffect(() => {
    load()
  }, [])

  const handleCreate = async (e) => {
    e.preventDefault()
    setError('')
    setMessage('')
    setBusy(true)
    try {
      await adminService.createStaffUser(fullName, email, role)
      setMessage(`${fullName} created as ${role}. A temporary password has been emailed to them.`)
      setFullName('')
      setEmail('')
      await load()
    } catch (err) {
      setError(err.response?.data?.title ?? 'Could not create this staff account.')
    } finally {
      setBusy(false)
    }
  }

  const toggleActive = async (user) => {
    setBusy(true)
    try {
      if (user.isLockedOut) {
        await adminService.reactivateStaffUser(user.id)
      } else {
        await adminService.deactivateStaffUser(user.id)
      }
      await load()
    } catch {
      setError('Could not change this account\'s status.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="mx-auto max-w-3xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Staff accounts</h1>
      <p className="mt-1 text-sm text-gray-500">
        {isMainAdmin ? 'Every staff account in the system.' : 'Only the staff accounts you created.'}
      </p>

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}
      {message && <p className="mt-4 rounded-lg bg-green-50 px-3 py-2 text-sm text-green-700">{message}</p>}

      <form onSubmit={handleCreate} className="mt-6 flex flex-wrap items-end gap-3 rounded-xl border border-gray-200 p-4">
        <label className="text-sm">
          <span className="block text-gray-700">Full name</span>
          <input
            type="text"
            value={fullName}
            onChange={(e) => setFullName(e.target.value)}
            required
            className="mt-1 rounded-lg border border-gray-300 px-3 py-2"
          />
        </label>
        <label className="text-sm">
          <span className="block text-gray-700">Email</span>
          <input
            type="email"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            required
            className="mt-1 rounded-lg border border-gray-300 px-3 py-2"
          />
        </label>
        <label className="text-sm">
          <span className="block text-gray-700">Role</span>
          <select value={role} onChange={(e) => setRole(e.target.value)} className="mt-1 rounded-lg border border-gray-300 px-3 py-2">
            {availableRoles.map((r) => (
              <option key={r} value={r}>
                {r}
              </option>
            ))}
          </select>
        </label>
        <button
          type="submit"
          disabled={busy}
          className="rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600 disabled:opacity-60"
        >
          Create account
        </button>
      </form>

      {!staff ? (
        <p className="mt-8 text-sm text-gray-500">Loading...</p>
      ) : (
        <div className="mt-6 space-y-2">
          {staff.map((user) => (
            <div key={user.id} className="flex items-center justify-between rounded-xl border border-gray-200 p-3 text-sm">
              <div>
                <p className="font-medium text-gray-900">
                  {user.fullName} <span className="text-gray-500">({user.role})</span>
                </p>
                <p className="text-gray-500">{user.email}</p>
              </div>
              <div className="flex items-center gap-3">
                <span className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${user.isLockedOut ? 'bg-gray-100 text-gray-500' : 'bg-green-100 text-green-700'}`}>
                  {user.isLockedOut ? 'Deactivated' : 'Active'}
                </span>
                <button
                  type="button"
                  disabled={busy}
                  onClick={() => toggleActive(user)}
                  className="text-xs font-medium text-brand-600 hover:text-brand-700 disabled:opacity-60"
                >
                  {user.isLockedOut ? 'Reactivate' : 'Deactivate'}
                </button>
              </div>
            </div>
          ))}
        </div>
      )}
    </section>
  )
}

export default StaffManagement
