import { useEffect, useState } from 'react'
import applicationsService from '../../api/applicationsService'

// The "pull" half of application assignment: an Officer asked for access to
// one specific open-pool application, routed to whoever created that
// Officer (Main Admin or a SubAdmin) - only that creator sees and decides it here.
const ApplicationAccessRequests = () => {
  const [requests, setRequests] = useState(null)
  const [error, setError] = useState('')

  const load = async () => {
    const { data } = await applicationsService.getAccessRequests()
    setRequests(data)
  }

  useEffect(() => {
    load()
  }, [])

  if (!requests) {
    return <p className="mx-auto max-w-3xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  const pending = requests.filter((r) => r.status === 'Pending')
  const decided = requests.filter((r) => r.status !== 'Pending')

  return (
    <section className="mx-auto max-w-3xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Application access requests</h1>
      <p className="mt-1 text-sm text-gray-500">
        Officers you created (or Main Admin, for requests routed straight to you) asking to review one specific
        application.
      </p>

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      <h2 className="mt-8 text-sm font-semibold text-gray-900">Pending ({pending.length})</h2>
      {pending.length === 0 ? (
        <p className="mt-2 text-sm text-gray-500">Nothing waiting on you.</p>
      ) : (
        <div className="mt-3 space-y-3">
          {pending.map((request) => (
            <RequestCard key={request.id} request={request} onError={setError} onDecided={load} />
          ))}
        </div>
      )}

      {decided.length > 0 && (
        <>
          <h2 className="mt-10 text-sm font-semibold text-gray-900">Decided</h2>
          <div className="mt-3 space-y-2">
            {decided.map((request) => (
              <div key={request.id} className="rounded-xl border border-gray-200 p-3 text-sm">
                <span className="font-medium text-gray-900">{request.requestedByOfficerName}</span>
                {' -> '}
                <span className="text-gray-600">{request.applicationReferenceNumber ?? request.customerFullName}</span>
                <span
                  className={`ml-3 rounded-full px-2 py-0.5 text-xs font-semibold ${
                    request.status === 'Approved' ? 'bg-green-100 text-green-700' : 'bg-red-100 text-red-700'
                  }`}
                >
                  {request.status}
                </span>
                {request.decisionNote && <p className="mt-1 text-xs text-gray-500">{request.decisionNote}</p>}
              </div>
            ))}
          </div>
        </>
      )}
    </section>
  )
}

const RequestCard = ({ request, onError, onDecided }) => {
  const [busy, setBusy] = useState(false)
  const [showRejectForm, setShowRejectForm] = useState(false)
  const [note, setNote] = useState('')

  const decide = async (approve) => {
    setBusy(true)
    onError('')
    try {
      await applicationsService.decideAccessRequest(request.id, approve, approve ? null : note || null)
      setShowRejectForm(false)
      await onDecided()
    } catch (err) {
      onError(err.response?.data?.title ?? 'Could not record that decision.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="rounded-xl border border-gray-200 p-4">
      <div className="flex items-center justify-between">
        <div>
          <span className="font-medium text-gray-900">{request.requestedByOfficerName}</span>
          <span className="text-gray-600"> wants access to </span>
          <span className="font-medium text-gray-900">{request.applicationReferenceNumber ?? request.customerFullName}</span>
        </div>
        <span className="text-xs text-gray-500">{new Date(request.requestedAtUtc).toLocaleString()}</span>
      </div>

      <div className="mt-3 flex flex-wrap items-center gap-3">
        <button
          type="button"
          onClick={() => decide(true)}
          disabled={busy}
          className="rounded-lg bg-green-600 px-3 py-1.5 text-sm font-semibold text-white hover:bg-green-700 disabled:opacity-60"
        >
          Approve
        </button>
        <button
          type="button"
          onClick={() => setShowRejectForm((prev) => !prev)}
          disabled={busy}
          className="rounded-lg border border-red-300 px-3 py-1.5 text-sm font-semibold text-red-600 hover:bg-red-50 disabled:opacity-60"
        >
          Decline
        </button>
      </div>

      {showRejectForm && (
        <div className="mt-3 space-y-2 rounded-lg bg-gray-50 p-3">
          <textarea
            value={note}
            onChange={(e) => setNote(e.target.value)}
            placeholder="Optional reason"
            className="w-full rounded-lg border border-gray-300 px-3 py-2 text-sm"
          />
          <button
            type="button"
            onClick={() => decide(false)}
            disabled={busy}
            className="rounded-lg bg-red-600 px-3 py-1.5 text-sm font-semibold text-white hover:bg-red-700 disabled:opacity-60"
          >
            Confirm decline
          </button>
        </div>
      )}
    </div>
  )
}

export default ApplicationAccessRequests
