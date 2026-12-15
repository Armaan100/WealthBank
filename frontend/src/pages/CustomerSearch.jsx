import { useState } from 'react'
import { Link } from 'react-router-dom'
import customersService from '../api/customersService'

const STATUS_STYLES = {
  NotStarted: 'bg-gray-100 text-gray-600',
  Submitted: 'bg-blue-100 text-blue-700',
  Verified: 'bg-green-100 text-green-700',
  Rejected: 'bg-red-100 text-red-700',
  ReverificationRequired: 'bg-amber-100 text-amber-700',
}

// Search is scoped server-side: Main Admin finds every customer, everyone
// else only finds customers they (or, for a SubAdmin, the staff they
// created) currently have a live KYC/application/ticket assignment to.
const CustomerSearch = () => {
  const [query, setQuery] = useState('')
  const [results, setResults] = useState(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  const runSearch = async (e) => {
    e?.preventDefault()
    setBusy(true)
    setError('')
    try {
      const { data } = await customersService.search(query)
      setResults(data)
    } catch {
      setError('Could not run this search.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Search customers</h1>
      <p className="mt-1 text-sm text-gray-500">
        Only shows customers you currently have access to - everyone if you're Main Admin, otherwise only ones
        assigned to you (or, if you're a SubAdmin, to staff you created).
      </p>

      <form onSubmit={runSearch} className="mt-6 flex gap-3">
        <input
          type="text"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="Name, email, or customer ID"
          className="flex-1 rounded-lg border border-gray-300 px-3 py-2 text-sm"
        />
        <button
          type="submit"
          disabled={busy}
          className="rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600 disabled:opacity-60"
        >
          {busy ? 'Searching...' : 'Search'}
        </button>
      </form>

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      {results && (
        results.length === 0 ? (
          <p className="mt-8 text-sm text-gray-500">No matching customers you have access to.</p>
        ) : (
          <div className="mt-6 space-y-3">
            {results.map((customer) => (
              <Link
                key={customer.customerUserId}
                to={`/officer/kyc/${customer.customerUserId}`}
                className="block rounded-xl border border-gray-200 p-4 hover:border-brand-400"
              >
                <div className="flex items-center justify-between">
                  <span className="text-sm font-semibold text-gray-900">{customer.fullName}</span>
                  <span
                    className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${
                      STATUS_STYLES[customer.kycOverallStatus] ?? 'bg-gray-100 text-gray-500'
                    }`}
                  >
                    {customer.kycOverallStatus}
                  </span>
                </div>
                <p className="mt-1 text-xs text-gray-500">{customer.email}</p>
              </Link>
            ))}
          </div>
        )
      )}
    </section>
  )
}

export default CustomerSearch
