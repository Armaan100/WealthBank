import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import ticketsService from '../api/ticketsService'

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

// TKT-01/TKT-04 (customer side): "My tickets".
const Tickets = () => {
  const [tickets, setTickets] = useState(null)

  useEffect(() => {
    ticketsService.getMyTickets().then(({ data }) => setTickets(data))
  }, [])

  if (!tickets) {
    return <p className="mx-auto max-w-2xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-bold text-gray-900">Support tickets</h1>
        <Link to="/tickets/new" className="rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600">
          Raise a ticket
        </Link>
      </div>

      {tickets.length === 0 && <p className="mt-6 text-sm text-gray-600">You haven't raised any tickets yet.</p>}

      <div className="mt-6 space-y-3">
        {tickets.map((ticket) => (
          <Link key={ticket.id} to={`/tickets/${ticket.id}`} className="block rounded-xl border border-gray-200 p-4 hover:border-brand-400">
            <div className="flex items-center justify-between">
              <span className="text-sm font-semibold text-gray-900">{ticket.subject}</span>
              <StatusBadge status={ticket.status} />
            </div>
            <p className="mt-1 text-xs text-gray-500">{ticket.category}</p>
          </Link>
        ))}
      </div>
    </section>
  )
}

export default Tickets
