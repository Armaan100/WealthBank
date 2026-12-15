import { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import applicationsService from '../api/applicationsService'
import ticketsService from '../api/ticketsService'

const CATEGORIES = ['Application', 'KycDocuments', 'Account', 'Technical', 'Complaint', 'Other']

// TKT-01. Can arrive pre-filled from the KYC page's "Ask the officer a question" link
// (?category=KycDocuments&subject=...), which also routes the ticket straight to that
// officer server-side via the customer's KYC case assignment.
const RaiseTicket = () => {
  const navigate = useNavigate()
  const [searchParams] = useSearchParams()
  const [applications, setApplications] = useState([])
  const [category, setCategory] = useState(() => {
    const preset = searchParams.get('category')
    return CATEGORIES.includes(preset) ? preset : CATEGORIES[0]
  })
  const [subject, setSubject] = useState(() => searchParams.get('subject') ?? '')
  const [description, setDescription] = useState('')
  const [linkedApplicationId, setLinkedApplicationId] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    applicationsService.getMyApplications().then(({ data }) => setApplications(data))
  }, [])

  const handleSubmit = async (e) => {
    e.preventDefault()
    setError('')
    setBusy(true)
    try {
      const { data } = await ticketsService.raise(category, subject, description, linkedApplicationId || null)
      navigate(`/tickets/${data.id}`)
    } catch (err) {
      setError(err.response?.data?.title ?? 'Could not raise this ticket.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Raise a support ticket</h1>

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      <form onSubmit={handleSubmit} className="mt-6 space-y-4">
        <label className="block text-sm">
          <span className="text-gray-700">Category</span>
          <select value={category} onChange={(e) => setCategory(e.target.value)} className="mt-1 w-full rounded-lg border border-gray-300 px-3 py-2">
            {CATEGORIES.map((c) => (
              <option key={c} value={c}>
                {c}
              </option>
            ))}
          </select>
        </label>

        {applications.length > 0 && (
          <label className="block text-sm">
            <span className="text-gray-700">Related application (optional)</span>
            <select
              value={linkedApplicationId}
              onChange={(e) => setLinkedApplicationId(e.target.value)}
              className="mt-1 w-full rounded-lg border border-gray-300 px-3 py-2"
            >
              <option value="">None</option>
              {applications.map((application) => (
                <option key={application.id} value={application.id}>
                  {application.productName} {application.referenceNumber ? `(${application.referenceNumber})` : '(draft)'}
                </option>
              ))}
            </select>
          </label>
        )}

        <label className="block text-sm">
          <span className="text-gray-700">Subject</span>
          <input
            type="text"
            value={subject}
            onChange={(e) => setSubject(e.target.value)}
            required
            className="mt-1 w-full rounded-lg border border-gray-300 px-3 py-2"
          />
        </label>

        <label className="block text-sm">
          <span className="text-gray-700">Description</span>
          <textarea
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            required
            rows={5}
            className="mt-1 w-full rounded-lg border border-gray-300 px-3 py-2"
          />
        </label>

        <button
          type="submit"
          disabled={busy}
          className="rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600 disabled:opacity-60"
        >
          Submit ticket
        </button>
      </form>
    </section>
  )
}

export default RaiseTicket
