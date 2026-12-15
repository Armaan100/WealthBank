import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import applicationsService from '../api/applicationsService'

// APP-09.
const MyApplications = () => {
  const [applications, setApplications] = useState(null)

  useEffect(() => {
    applicationsService.getMyApplications().then(({ data }) => setApplications(data))
  }, [])

  if (!applications) {
    return <p className="mx-auto max-w-2xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-bold text-gray-900">My applications</h1>
        <Link to="/products" className="text-sm font-medium text-brand-600 hover:text-brand-700">
          Browse products
        </Link>
      </div>

      {applications.length === 0 && <p className="mt-6 text-sm text-gray-600">You haven't applied for anything yet.</p>}

      <div className="mt-6 space-y-3">
        {applications.map((application) => (
          <Link
            key={application.id}
            to={`/applications/${application.id}`}
            className="block rounded-xl border border-gray-200 p-4 hover:border-brand-400"
          >
            <div className="flex items-center justify-between">
              <span className="text-sm font-semibold text-gray-900">{application.productName}</span>
              <StatusBadge status={application.status} />
            </div>
            {application.referenceNumber && (
              <p className="mt-1 text-xs text-gray-500">{application.referenceNumber}</p>
            )}
            <p className="mt-2 text-sm text-gray-600">{application.nextAction}</p>
          </Link>
        ))}
      </div>
    </section>
  )
}

const STATUS_STYLES = {
  Draft: 'bg-gray-100 text-gray-600',
  Submitted: 'bg-amber-100 text-amber-700',
  UnderReview: 'bg-amber-100 text-amber-700',
  DocumentsRequired: 'bg-amber-100 text-amber-700',
  Approved: 'bg-green-100 text-green-700',
  Rejected: 'bg-red-100 text-red-700',
  Withdrawn: 'bg-gray-100 text-gray-500',
  Expired: 'bg-gray-100 text-gray-500',
}

const StatusBadge = ({ status }) => (
  <span className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${STATUS_STYLES[status] ?? 'bg-gray-100 text-gray-500'}`}>
    {status}
  </span>
)

export default MyApplications
