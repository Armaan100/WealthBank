import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import kycService from '../../api/kycService'
import { useAuth } from '../../context/AuthContext'

// KYC-07: the open-pool queue. An Officer can only request access to an
// unassigned case (never self-assign); an Admin/SubAdmin can push a case
// directly to anyone they're allowed to (including themself).
const KycQueue = () => {
  const { user } = useAuth()
  const roles = user?.roles ?? []
  const isAdminOrSubAdmin = roles.includes('Admin') || roles.includes('SubAdmin')

  const [entries, setEntries] = useState(null)
  const [assignableStaff, setAssignableStaff] = useState(null)

  const load = async () => {
    const { data } = await kycService.getQueue()
    setEntries(data)
  }

  useEffect(() => {
    load()
    if (isAdminOrSubAdmin) {
      kycService.getAssignableStaff().then(({ data }) => setAssignableStaff(data))
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  if (!entries) {
    return <p className="mx-auto max-w-4xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  return (
    <section className="mx-auto max-w-4xl px-4 py-16 sm:px-6">
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-bold text-gray-900">KYC queue</h1>
        {isAdminOrSubAdmin && (
          <Link to="/admin/kyc-access-requests" className="text-sm font-medium text-brand-600 hover:text-brand-700">
            Access requests
          </Link>
        )}
      </div>

      {entries.length === 0 ? (
        <p className="mt-6 text-sm text-gray-500">Nothing waiting for review.</p>
      ) : (
        <table className="mt-6 w-full text-left text-sm">
          <thead className="text-xs uppercase text-gray-500">
            <tr>
              <th className="py-2">Customer</th>
              <th className="py-2">Email</th>
              <th className="py-2">Status</th>
              <th className="py-2">Waiting since</th>
              <th className="py-2">Assignment</th>
              <th />
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {entries.map((entry) => (
              <QueueRow
                key={entry.customerUserId}
                entry={entry}
                isAdminOrSubAdmin={isAdminOrSubAdmin}
                assignableStaff={assignableStaff}
                currentUserId={user?.id}
                onChanged={load}
              />
            ))}
          </tbody>
        </table>
      )}
    </section>
  )
}

const QueueRow = ({ entry, isAdminOrSubAdmin, assignableStaff, currentUserId, onChanged }) => {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  const handleAssign = async (e) => {
    const assigneeUserId = e.target.value
    if (!assigneeUserId) {
      return
    }

    setBusy(true)
    setError('')
    try {
      await kycService.assignCase(entry.customerUserId, assigneeUserId)
      await onChanged()
    } catch (err) {
      setError(err.response?.data?.title ?? 'Could not assign this case.')
    } finally {
      setBusy(false)
    }
  }

  const handleRequestAccess = async () => {
    setBusy(true)
    setError('')
    try {
      await kycService.requestAccess(entry.customerUserId)
      await onChanged()
    } catch (err) {
      setError(err.response?.data?.title ?? 'Could not send the request.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <tr>
      <td className="py-3 font-medium text-gray-900">{entry.fullName}</td>
      <td className="py-3 text-gray-600">{entry.email}</td>
      <td className="py-3 text-gray-600">{entry.overallStatus}</td>
      <td className="py-3 text-gray-600">{new Date(entry.oldestPendingAtUtc).toLocaleString()}</td>
      <td className="py-3 text-gray-600">
        {isAdminOrSubAdmin ? (
          <div className="flex flex-col gap-1">
            <select
              defaultValue=""
              onChange={handleAssign}
              disabled={busy}
              className="rounded-lg border border-gray-300 px-2 py-1 text-xs"
            >
              <option value="" disabled>
                {entry.assignedToName ? `Assigned: ${entry.assignedToName}` : 'Unassigned - pick someone'}
              </option>
              <option value={currentUserId}>Assign to me</option>
              {assignableStaff?.map((s) => (
                <option key={s.userId} value={s.userId}>
                  {s.fullName} ({s.role})
                </option>
              ))}
            </select>
            {error && <span className="text-xs text-red-600">{error}</span>}
          </div>
        ) : entry.isAssignedToMe ? (
          <span className="text-xs font-semibold text-green-700">Assigned to you</span>
        ) : entry.assignedToUserId ? (
          <span className="text-xs text-gray-500">Assigned to {entry.assignedToName}</span>
        ) : entry.hasMyPendingRequest ? (
          <span className="text-xs text-amber-600">Request pending</span>
        ) : (
          <div className="flex flex-col gap-1">
            <button
              type="button"
              onClick={handleRequestAccess}
              disabled={busy}
              className="rounded-lg border border-gray-300 px-2 py-1 text-xs font-semibold text-gray-700 hover:border-brand-400 disabled:opacity-60"
            >
              {busy ? 'Requesting...' : 'Request access'}
            </button>
            {error && <span className="text-xs text-red-600">{error}</span>}
          </div>
        )}
      </td>
      <td className="py-3 text-right">
        {entry.isAssignedToMe && (
          <Link to={`/officer/kyc/${entry.customerUserId}`} className="font-medium text-brand-600 hover:text-brand-700">
            Review
          </Link>
        )}
      </td>
    </tr>
  )
}

export default KycQueue
