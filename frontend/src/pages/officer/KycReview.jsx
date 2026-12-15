import { useEffect, useState } from 'react'
import { useParams } from 'react-router-dom'
import kycService from '../../api/kycService'

const DOCUMENT_LABELS = {
  IdProof: 'ID proof',
  AddressProof: 'Address proof',
  Photo: 'Photo',
  PanCard: 'PAN / Tax ID',
}

// FILE-05's fixed list.
const REASON_CODES = [
  ['Unreadable', 'Unreadable'],
  ['Incomplete', 'Incomplete (corners not visible)'],
  ['Expired', 'Expired'],
  ['Outdated', 'Outdated (not recent enough)'],
  ['NameMismatch', "Name doesn't match profile"],
  ['DobMismatch', "Date of birth doesn't match profile"],
  ['AddressMismatch', "Address doesn't match profile"],
  ['PhotoMismatch', "Photo doesn't match"],
  ['WrongDocumentType', 'Wrong document type'],
  ['SuspectedTampering', 'Suspected tampering'],
  ['IncomeMismatch', "Income doesn't match declared income"],
  ['Other', 'Other'],
]

// KYC-07: an officer reviewing one specific customer's documents.
const KycReview = () => {
  const { customerUserId } = useParams()
  const [status, setStatus] = useState(null)
  const [error, setError] = useState('')

  const load = async () => {
    const { data } = await kycService.getCustomerStatus(customerUserId)
    setStatus(data)
  }

  useEffect(() => {
    // `load` is redefined every render (it closes over the current
    // customerUserId) but is not itself reactive state, so it's
    // deliberately left out of the dependency array - only customerUserId
    // changing should re-trigger the fetch.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    load()
  }, [customerUserId])

  if (!status) {
    return <p className="mx-auto max-w-2xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">{status.fullName}</h1>
      <p className="mt-1 text-sm text-gray-600">{status.email}</p>
      <p className="mt-1 text-sm font-medium text-gray-900">Overall: {status.overallStatus}</p>
      <p className="mt-1 text-sm text-gray-600">
        {status.isAssignedToMe ? 'Assigned to you' : `Assigned to: ${status.assignedToName ?? 'nobody'}`}
      </p>

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      {!status.isAssignedToMe && (
        <p className="mt-4 rounded-lg bg-amber-50 px-3 py-2 text-sm text-amber-800">
          This case isn&apos;t assigned to you, so you can view it but can&apos;t verify or reject anything here.
        </p>
      )}

      <div className="mt-8 space-y-4">
        {status.documents.map((document) => (
          <DocumentReviewCard
            key={document.documentType}
            document={document}
            canAct={status.isAssignedToMe}
            onDecided={load}
            onError={setError}
          />
        ))}
      </div>
    </section>
  )
}

const DocumentReviewCard = ({ document, canAct, onDecided, onError }) => {
  const [reasonCode, setReasonCode] = useState(REASON_CODES[0][0])
  const [comment, setComment] = useState('')
  const [showRejectForm, setShowRejectForm] = useState(false)
  const [busy, setBusy] = useState(false)

  const canDecide = canAct && document.status === 'Uploaded'

  const handleView = async () => {
    const { data } = await kycService.getDownloadUrl(document.documentId)
    window.open(data.url, '_blank', 'noopener,noreferrer')
  }

  const handleVerify = async () => {
    setBusy(true)
    try {
      await kycService.verifyDocument(document.documentId)
      await onDecided()
    } catch {
      onError('Could not verify this document.')
    } finally {
      setBusy(false)
    }
  }

  const handleReject = async () => {
    setBusy(true)
    try {
      await kycService.rejectDocument(document.documentId, reasonCode, comment || null)
      setShowRejectForm(false)
      await onDecided()
    } catch {
      onError('Could not reject this document.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="rounded-xl border border-gray-200 p-4">
      <div className="flex items-center justify-between">
        <span className="text-sm font-medium text-gray-900">{DOCUMENT_LABELS[document.documentType]}</span>
        <span className="text-xs font-semibold text-gray-600">{document.status ?? 'Not uploaded'}</span>
      </div>

      {document.status === 'Rejected' && (
        <p className="mt-2 text-sm text-red-600">
          {document.rejectionReasonCode}: {document.rejectionReason}
        </p>
      )}

      {document.documentId && (
        <button type="button" onClick={handleView} className="mt-3 text-sm font-medium text-brand-600 hover:text-brand-700">
          View file
        </button>
      )}

      {canDecide && (
        <div className="mt-4 flex flex-wrap items-center gap-3">
          <button
            type="button"
            onClick={handleVerify}
            disabled={busy}
            className="rounded-lg bg-green-600 px-3 py-1.5 text-sm font-semibold text-white hover:bg-green-700 disabled:opacity-60"
          >
            Verify
          </button>
          <button
            type="button"
            onClick={() => setShowRejectForm((prev) => !prev)}
            disabled={busy}
            className="rounded-lg border border-red-300 px-3 py-1.5 text-sm font-semibold text-red-600 hover:bg-red-50 disabled:opacity-60"
          >
            Reject
          </button>
        </div>
      )}

      {showRejectForm && (
        <div className="mt-3 space-y-2 rounded-lg bg-gray-50 p-3">
          <select
            value={reasonCode}
            onChange={(e) => setReasonCode(e.target.value)}
            className="w-full rounded-lg border border-gray-300 px-3 py-2 text-sm"
          >
            {REASON_CODES.map(([code, label]) => (
              <option key={code} value={code}>
                {label}
              </option>
            ))}
          </select>
          <textarea
            value={comment}
            onChange={(e) => setComment(e.target.value)}
            placeholder="Optional comment"
            className="w-full rounded-lg border border-gray-300 px-3 py-2 text-sm"
          />
          <button
            type="button"
            onClick={handleReject}
            disabled={busy}
            className="rounded-lg bg-red-600 px-3 py-1.5 text-sm font-semibold text-white hover:bg-red-700 disabled:opacity-60"
          >
            Confirm rejection
          </button>
        </div>
      )}
    </div>
  )
}

export default KycReview
