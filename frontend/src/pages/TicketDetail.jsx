import { useEffect, useRef, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import ticketsService from '../api/ticketsService'
import AiAssistantPanel from '../components/tickets/AiAssistantPanel'
import { useAuth } from '../context/AuthContext'
import { useNotifications } from '../context/NotificationsContext'

const PRIORITIES = ['Low', 'Medium', 'High', 'Urgent']

const STATUS_STYLES = {
  Open: 'bg-gray-100 text-gray-600',
  InProgress: 'bg-amber-100 text-amber-700',
  AwaitingCustomer: 'bg-blue-100 text-blue-700',
  Resolved: 'bg-green-100 text-green-700',
  Closed: 'bg-gray-100 text-gray-500',
}

const StatusBadge = ({ status }) => (
  <span className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${STATUS_STYLES[status] ?? 'bg-gray-100 text-gray-500'}`}>
    {status}
  </span>
)

// TKT-01..07: one thread view for both the customer and the agent side -
// the API already returns a role-appropriate shape (internal notes only
// ever come back for staff), so this component only decides which ACTIONS
// to show, never which data.
const TicketDetail = () => {
  const { id } = useParams()
  const { user } = useAuth()
  const { notifications } = useNotifications()
  const isStaff = user?.roles?.some((role) => role === 'Agent' || role === 'Admin' || role === 'SubAdmin' || role === 'Officer')
  const canSeeAiPanel = isStaff
  const [ticket, setTicket] = useState(null)
  const [body, setBody] = useState('')
  const [isInternalNote, setIsInternalNote] = useState(false)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const lastHandledNotificationId = useRef(null)

  const load = async () => {
    const { data } = await ticketsService.getDetail(id)
    setTicket(data)
  }

  useEffect(() => {
    load()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id])

  // TRK-03: a push about THIS ticket (new reply, status change) refreshes
  // the thread itself, not just the bell icon.
  useEffect(() => {
    const latest = notifications[0]
    if (!latest || latest.id === lastHandledNotificationId.current) {
      return
    }
    lastHandledNotificationId.current = latest.id
    if (latest.link === `/tickets/${id}`) {
      load()
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [notifications, id])

  if (!ticket) {
    return <p className="mx-auto max-w-2xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  const run = async (action, errorMessage) => {
    setError('')
    setBusy(true)
    try {
      await action()
      await load()
    } catch (err) {
      setError(err.response?.data?.title ?? errorMessage)
    } finally {
      setBusy(false)
    }
  }

  const handleReply = async (e) => {
    e.preventDefault()
    if (!body.trim()) {
      return
    }

    await run(async () => {
      if (isStaff) {
        await ticketsService.addAgentMessage(id, body, isInternalNote)
      } else {
        await ticketsService.addCustomerMessage(id, body)
      }
      setBody('')
      setIsInternalNote(false)
    }, 'Could not send your message.')
  }

  const canReply = isStaff ? ticket.status !== 'Closed' : ticket.canCustomerReply

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <div className="flex items-center justify-between">
        <h1 className="text-xl font-bold text-gray-900">{ticket.subject}</h1>
        <StatusBadge status={ticket.status} />
      </div>
      <p className="mt-1 text-sm text-gray-500">
        {ticket.category} - Priority: {ticket.priority}
      </p>

      {isStaff && (
        <p className="mt-2 text-sm text-gray-600">
          Customer: {ticket.customer.fullName} ({ticket.customer.email})
        </p>
      )}

      {ticket.linkedApplication && (
        <p className="mt-2 text-sm text-gray-600">
          Linked application: {ticket.linkedApplication.productName}{' '}
          {ticket.linkedApplication.referenceNumber && `(${ticket.linkedApplication.referenceNumber})`} - {ticket.linkedApplication.status}
        </p>
      )}

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      {canSeeAiPanel && (
        <div className="mt-4">
          <AiAssistantPanel
            ticketId={id}
            applicationStatusLine={
              ticket.linkedApplication
                ? `Your application for ${ticket.linkedApplication.productName} is currently: ${ticket.linkedApplication.status}.`
                : null
            }
            onUseDraft={(text) => setBody(text)}
            onEscalate={() => run(() => ticketsService.setPriority(id, 'Urgent'), 'Could not escalate this ticket.')}
            onResolve={() => run(() => ticketsService.resolve(id), 'Could not resolve this ticket.')}
          />
        </div>
      )}

      {isStaff && (
        <div className="mt-4 flex flex-wrap items-center gap-3">
          {ticket.status === 'Open' && (
            <button
              type="button"
              disabled={busy}
              onClick={() => run(() => ticketsService.pickUp(id), 'Could not pick up this ticket.')}
              className="rounded-lg bg-brand-500 px-3 py-1.5 text-sm font-semibold text-white hover:bg-brand-600 disabled:opacity-60"
            >
              Pick up
            </button>
          )}
          {(ticket.status === 'InProgress' || ticket.status === 'AwaitingCustomer') && (
            <button
              type="button"
              disabled={busy}
              onClick={() => run(() => ticketsService.resolve(id), 'Could not resolve this ticket.')}
              className="rounded-lg bg-green-600 px-3 py-1.5 text-sm font-semibold text-white hover:bg-green-700 disabled:opacity-60"
            >
              Resolve
            </button>
          )}
          {ticket.status === 'Resolved' && (
            <button
              type="button"
              disabled={busy}
              onClick={() => run(() => ticketsService.close(id), 'Could not close this ticket.')}
              className="rounded-lg border border-gray-300 px-3 py-1.5 text-sm font-semibold text-gray-700 hover:border-brand-400 disabled:opacity-60"
            >
              Close
            </button>
          )}
          <select
            value={ticket.priority}
            disabled={busy || ticket.status === 'Closed'}
            onChange={(e) => run(() => ticketsService.setPriority(id, e.target.value), 'Could not change priority.')}
            className="rounded-lg border border-gray-300 px-3 py-1.5 text-sm"
          >
            {PRIORITIES.map((p) => (
              <option key={p} value={p}>
                {p}
              </option>
            ))}
          </select>
        </div>
      )}

      <div className="mt-6 space-y-3">
        {ticket.messages.map((message) => (
          <div
            key={message.id}
            className={`rounded-xl border p-3 text-sm ${
              message.isInternalNote
                ? 'border-amber-200 bg-amber-50'
                : message.isFromCustomer
                  ? 'border-gray-200 bg-white'
                  : 'border-brand-200 bg-brand-50'
            }`}
          >
            <div className="flex items-center justify-between text-xs text-gray-500">
              <span className="font-medium text-gray-700">
                {message.senderName} {message.isInternalNote && '(internal note)'}
              </span>
              <span>{new Date(message.createdAtUtc).toLocaleString()}</span>
            </div>
            <p className="mt-1 text-gray-800">{message.body}</p>
          </div>
        ))}
      </div>

      {canReply ? (
        <form onSubmit={handleReply} className="mt-6 space-y-2">
          <textarea
            value={body}
            onChange={(e) => setBody(e.target.value)}
            rows={3}
            placeholder="Write a reply..."
            className="w-full rounded-lg border border-gray-300 px-3 py-2 text-sm"
          />
          {isStaff && (
            <label className="flex items-center gap-2 text-sm text-gray-600">
              <input type="checkbox" checked={isInternalNote} onChange={(e) => setIsInternalNote(e.target.checked)} />
              Internal note (customer never sees this)
            </label>
          )}
          <button
            type="submit"
            disabled={busy}
            className="rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600 disabled:opacity-60"
          >
            Send
          </button>
        </form>
      ) : (
        <p className="mt-6 text-sm text-gray-500">This ticket is closed. {!isStaff && <Link to="/tickets/new" className="text-brand-600 hover:text-brand-700">Raise a new ticket</Link>} if you still need help.</p>
      )}
    </section>
  )
}

export default TicketDetail
