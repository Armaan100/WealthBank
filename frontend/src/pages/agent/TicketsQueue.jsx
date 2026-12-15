import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import ticketsService from '../../api/ticketsService'

const PRIORITY_STYLES = {
  Low: 'bg-gray-100 text-gray-600',
  Medium: 'bg-blue-100 text-blue-700',
  High: 'bg-amber-100 text-amber-700',
  Urgent: 'bg-red-100 text-red-700',
}

// TKT-04: the agent queue.
const TicketsQueue = () => {
  const [queue, setQueue] = useState(null)
  const [status, setStatus] = useState('')
  const [priority, setPriority] = useState('')
  const [category, setCategory] = useState('')
  const [assignedToMe, setAssignedToMe] = useState(false)

  const load = async () => {
    const { data } = await ticketsService.getQueue({
      status: status || undefined,
      priority: priority || undefined,
      category: category || undefined,
      assignedToMe: assignedToMe || undefined,
    })
    setQueue(data)
  }

  useEffect(() => {
    load()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [status, priority, category, assignedToMe])

  return (
    <section className="mx-auto max-w-4xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Support tickets queue</h1>

      <div className="mt-6 flex flex-wrap items-center gap-3 text-sm">
        <select value={status} onChange={(e) => setStatus(e.target.value)} className="rounded-lg border border-gray-300 px-3 py-2">
          <option value="">All active statuses</option>
          <option value="Open">Open</option>
          <option value="InProgress">In progress</option>
          <option value="AwaitingCustomer">Awaiting customer</option>
          <option value="Resolved">Resolved</option>
        </select>
        <select value={priority} onChange={(e) => setPriority(e.target.value)} className="rounded-lg border border-gray-300 px-3 py-2">
          <option value="">All priorities</option>
          <option value="Low">Low</option>
          <option value="Medium">Medium</option>
          <option value="High">High</option>
          <option value="Urgent">Urgent</option>
        </select>
        <select value={category} onChange={(e) => setCategory(e.target.value)} className="rounded-lg border border-gray-300 px-3 py-2">
          <option value="">All categories</option>
          <option value="Application">Application</option>
          <option value="KycDocuments">KYC/Documents</option>
          <option value="Account">Account</option>
          <option value="Technical">Technical</option>
          <option value="Complaint">Complaint</option>
          <option value="Other">Other</option>
        </select>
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
          {queue.map((ticket) => (
            <Link key={ticket.id} to={`/tickets/${ticket.id}`} className="block rounded-xl border border-gray-200 p-4 hover:border-brand-400">
              <div className="flex items-center justify-between">
                <span className="text-sm font-semibold text-gray-900">
                  {ticket.subject} - {ticket.customerFullName}
                </span>
                <span className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${PRIORITY_STYLES[ticket.priority]}`}>
                  {ticket.priority}
                </span>
              </div>
              <p className="mt-1 text-xs text-gray-500">
                {ticket.category} - {ticket.status}
              </p>
            </Link>
          ))}
        </div>
      )}
    </section>
  )
}

export default TicketsQueue
