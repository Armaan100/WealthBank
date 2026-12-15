import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import applicationsService from '../../api/applicationsService'
import { useAuth } from '../../context/AuthContext'

// BO-01: the officer work queue, with status/product filters and an SLA
// (BO-07) highlight. Assignment mirrors KYC's: an Officer can only request
// access to an unassigned application (never self-assign), and only once the
// customer's KYC is Verified - an Admin/SubAdmin can push it directly to
// anyone they're allowed to (including themself), same KYC gate applying.
const ApplicationsQueue = () => {
  const { user } = useAuth()
  const roles = user?.roles ?? []
  const isAdminOrSubAdmin = roles.includes('Admin') || roles.includes('SubAdmin')

  const [queue, setQueue] = useState(null)
  const [assignableStaff, setAssignableStaff] = useState(null)
  const [status, setStatus] = useState('')
  const [productCode, setProductCode] = useState('')
  const [assignedToMe, setAssignedToMe] = useState(false)

  const load = async () => {
    const { data } = await applicationsService.getQueue({
      status: status || undefined,
      productCode: productCode || undefined,
      assignedToMe: assignedToMe || undefined,
    })
    setQueue(data)
  }

  useEffect(() => {
    load()
    if (isAdminOrSubAdmin) {
      applicationsService.getAssignableStaff().then(({ data }) => setAssignableStaff(data))
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [status, productCode, assignedToMe])

  return (
    <section className="mx-auto max-w-4xl px-4 py-16 sm:px-6">
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-bold text-gray-900">Applications queue</h1>
        {isAdminOrSubAdmin && (
          <Link to="/admin/application-access-requests" className="text-sm font-medium text-brand-600 hover:text-brand-700">
            Access requests
          </Link>
        )}
      </div>

      <div className="mt-6 flex flex-wrap items-center gap-3 text-sm">
        <select value={status} onChange={(e) => setStatus(e.target.value)} className="rounded-lg border border-gray-300 px-3 py-2">
          <option value="">All active statuses</option>
          <option value="Submitted">Submitted</option>
          <option value="UnderReview">Under review</option>
          <option value="DocumentsRequired">Documents required</option>
        </select>
        <input
          type="text"
          placeholder="Product code (e.g. CC)"
          value={productCode}
          onChange={(e) => setProductCode(e.target.value)}
          className="rounded-lg border border-gray-300 px-3 py-2"
        />
        <label className="flex items-center gap-2">
          <input type="checkbox" checked={assignedToMe} onChange={(e) => setAssignedToMe(e.target.checked)} />
          Assigned to me
        </label>
      </div>

      {!queue ? (
        <p className="mt-8 text-sm text-gray-500">Loading...</p>
      ) : queue.length === 0 ? (
        <p className="mt-8 text-sm text-gray-500">Nothing in the queue.</p>
      ) : (
        <div className="mt-6 space-y-3">
          {queue.map((entry) => (
            <QueueRow
              key={entry.id}
              entry={entry}
              isAdminOrSubAdmin={isAdminOrSubAdmin}
              assignableStaff={assignableStaff}
              currentUserId={user?.id}
              onChanged={load}
            />
          ))}
        </div>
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
      await applicationsService.assignCase(entry.id, assigneeUserId)
      await onChanged()
    } catch (err) {
      setError(err.response?.data?.title ?? 'Could not assign this application.')
    } finally {
      setBusy(false)
    }
  }

  const handleRequestAccess = async () => {
    setBusy(true)
    setError('')
    try {
      await applicationsService.requestAccess(entry.id)
      await onChanged()
    } catch (err) {
      setError(err.response?.data?.title ?? 'Could not send the request.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className={`rounded-xl border p-4 ${entry.isOverSla ? 'border-red-300 bg-red-50' : 'border-gray-200'}`}>
      <div className="flex items-center justify-between">
        <span className="text-sm font-semibold text-gray-900">
          {entry.productName} - {entry.customerFullName}
        </span>
        <span className="text-xs font-semibold text-gray-600">{entry.status}</span>
      </div>
      <p className="mt-1 text-xs text-gray-500">{entry.referenceNumber}</p>
      <p className={`mt-2 text-sm ${entry.isOverSla ? 'font-semibold text-red-700' : 'text-gray-600'}`}>
        Waiting {entry.waitingHours}h{entry.isOverSla ? ' - over 48h SLA' : ''}
      </p>

      <div className="mt-3 flex items-center justify-between">
        {!entry.kycVerified ? (
          <span className="text-xs font-semibold text-amber-700">KYC verification not completed</span>
        ) : isAdminOrSubAdmin ? (
          <div className="flex flex-col gap-1">
            <select
              defaultValue=""
              onChange={handleAssign}
              disabled={busy}
              className="rounded-lg border border-gray-300 px-2 py-1 text-xs"
            >
              <option value="" disabled>
                {entry.assignedOfficerName ? `Assigned: ${entry.assignedOfficerName}` : 'Unassigned - pick someone'}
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
        ) : entry.assignedOfficerUserId ? (
          <span className="text-xs text-gray-500">Assigned to {entry.assignedOfficerName}</span>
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

        {entry.isAssignedToMe && (
          <Link to={`/officer/applications/${entry.id}`} className="text-sm font-medium text-brand-600 hover:text-brand-700">
            Review
          </Link>
        )}
      </div>
    </div>
  )
}

export default ApplicationsQueue
