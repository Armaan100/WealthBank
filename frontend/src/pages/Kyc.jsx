import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import kycService from '../api/kycService'

const DOCUMENT_LABELS = {
  IdProof: 'ID proof (Passport / Driving licence / National ID)',
  AddressProof: 'Address proof (Utility bill / Bank statement / Rental agreement)',
  Photo: 'Photo (selfie / passport photo)',
  PanCard: 'PAN / Tax ID card',
}

const DOCUMENT_ORDER = ['IdProof', 'AddressProof', 'Photo', 'PanCard']

const MAX_SIZE_BYTES = 5 * 1024 * 1024

const OVERALL_STATUS_COPY = {
  NotStarted: 'Upload all four documents below to submit your KYC.',
  Submitted: 'Your documents are with an officer for review.',
  Verified: 'Your KYC is verified.',
  Rejected: 'One or more documents were rejected - see below and re-upload.',
  ReverificationRequired: 'Your address changed since KYC was verified - please re-upload your address proof.',
}

const Kyc = () => {
  const [status, setStatus] = useState(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  const load = async () => {
    const { data } = await kycService.getStatus()
    setStatus(data)
    setLoading(false)
  }

  useEffect(() => {
    load()
  }, [])

  if (loading) {
    return <p className="mx-auto max-w-2xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  const documentByType = Object.fromEntries(status.documents.map((d) => [d.documentType, d]))

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Complete your KYC</h1>
      <p className="mt-2 text-sm text-gray-600">{OVERALL_STATUS_COPY[status.overallStatus]}</p>

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      <div className="mt-8 space-y-4">
        {DOCUMENT_ORDER.map((type) => (
          <DocumentSlot
            key={type}
            documentType={type}
            label={DOCUMENT_LABELS[type]}
            document={documentByType[type]}
            onError={setError}
            onUploaded={load}
          />
        ))}
      </div>

      <div className="mt-8 flex items-center gap-4">
        <Link to="/dashboard" className="text-sm font-medium text-gray-600 hover:text-brand-700">
          Back to dashboard
        </Link>
        {status.overallStatus === 'Verified' && (
          <Link
            to="/products"
            className="rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600"
          >
            Apply for a product
          </Link>
        )}
      </div>
    </section>
  )
}

const DocumentSlot = ({ documentType, label, document, onError, onUploaded }) => {
  const [uploading, setUploading] = useState(false)

  const handleFileChange = async (e) => {
    const file = e.target.files?.[0]
    e.target.value = '' // lets the same file be picked again after a rejection
    if (!file) {
      return
    }

    onError('')

    if (file.size > MAX_SIZE_BYTES) {
      onError('File is too large. Maximum size is 5 MB.')
      return
    }

    setUploading(true)
    try {
      await kycService.uploadDocument(documentType, file)
      await onUploaded()
    } catch (err) {
      onError(err.response?.data?.errors?.['']?.[0] ?? 'Upload failed. Please try again.')
    } finally {
      setUploading(false)
    }
  }

  const handleView = async () => {
    const { data } = await kycService.getDownloadUrl(document.documentId)
    window.open(data.url, '_blank', 'noopener,noreferrer')
  }

  const status = document?.status ?? null

  return (
    <div className="rounded-xl border border-gray-200 p-4">
      <div className="flex items-center justify-between">
        <span className="text-sm font-medium text-gray-900">{label}</span>
        <StatusBadge status={status} />
      </div>

      {status === 'Rejected' && document.rejectionReason && (
        <>
          <p className="mt-2 text-sm text-red-600">{document.rejectionReason}</p>
          <Link
            to={`/tickets/new?category=KycDocuments&subject=${encodeURIComponent(`Question about rejected ${label}`)}`}
            className="mt-1 inline-block text-sm font-medium text-brand-600 hover:text-brand-700"
          >
            Ask the officer a question
          </Link>
        </>
      )}

      <div className="mt-3 flex items-center gap-3">
        {status && (
          <button type="button" onClick={handleView} className="text-sm font-medium text-brand-600 hover:text-brand-700">
            View uploaded file
          </button>
        )}

        {status !== 'Verified' && (
          <label
            className={`cursor-pointer rounded-lg px-4 py-2 text-sm font-semibold text-white transition ${
              uploading ? 'cursor-not-allowed bg-brand-300' : 'bg-brand-500 hover:bg-brand-600'
            }`}
          >
            {uploading ? 'Uploading...' : status ? 'Re-upload' : 'Upload'}
            <input
              type="file"
              accept=".pdf,.jpg,.jpeg,.png"
              onChange={handleFileChange}
              disabled={uploading}
              className="hidden"
            />
          </label>
        )}
      </div>
    </div>
  )
}

const STATUS_STYLES = {
  Verified: 'bg-green-100 text-green-700',
  Uploaded: 'bg-amber-100 text-amber-700',
  Rejected: 'bg-red-100 text-red-700',
}

const StatusBadge = ({ status }) => (
  <span
    className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${
      status ? STATUS_STYLES[status] : 'bg-gray-100 text-gray-500'
    }`}
  >
    {status ?? 'Not uploaded'}
  </span>
)

export default Kyc
