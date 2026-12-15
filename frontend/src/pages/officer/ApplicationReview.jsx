import { useEffect, useState } from 'react'
import { useParams } from 'react-router-dom'
import applicationsService, { productsService } from '../../api/applicationsService'
import kycService from '../../api/kycService'

// FILE-05's fixed list, shared with KycReview.
const DOCUMENT_REASON_CODES = [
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

// BO-06's fixed list.
const APPLICATION_REASON_CODES = [
  ['EligibilityNotMet', 'Eligibility criteria not met'],
  ['IncompleteDocumentation', 'Incomplete documentation'],
  ['FraudSuspected', 'Fraud suspected'],
  ['DuplicateApplication', 'Duplicate application'],
  ['Other', 'Other'],
]

// BO-02..09: the officer's single review screen for one application,
// including a KYC section (BO-09) so both can be verified in one go.
const ApplicationReview = () => {
  const { id } = useParams()
  const [application, setApplication] = useState(null)
  const [product, setProduct] = useState(null)
  const [kyc, setKyc] = useState(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  const load = async () => {
    const { data } = await applicationsService.getDetail(id)
    setApplication(data)
    const { data: productData } = await productsService.getDetail(data.productCode)
    setProduct(productData)
    const { data: kycData } = await kycService.getCustomerStatus(data.customerUserId)
    setKyc(kycData)
  }

  useEffect(() => {
    load()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id])

  if (!application || !product || !kyc) {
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

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">{product.name}</h1>
      <p className="mt-1 text-sm text-gray-500">{application.referenceNumber}</p>
      <p className="mt-1 text-sm font-medium text-gray-900">
        {application.customerFullName} ({application.customerEmail})
      </p>
      <p className="mt-1 text-sm text-gray-600">Status: {application.status}</p>
      <p className="mt-1 text-sm text-gray-600">
        {application.isAssignedToMe ? 'Assigned to you' : `Assigned to: ${application.assignedOfficerName ?? 'nobody'}`}
      </p>

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      {!application.isAssignedToMe && (
        <p className="mt-4 rounded-lg bg-amber-50 px-3 py-2 text-sm text-amber-800">
          This application isn&apos;t assigned to you, so you can view it but can&apos;t act on it here.
        </p>
      )}

      <h2 className="mt-8 text-sm font-semibold text-gray-900">Profile snapshot</h2>
      <dl className="mt-3 grid grid-cols-2 gap-2 rounded-xl border border-gray-200 p-4 text-sm">
        {application.profileSnapshot &&
          Object.entries(application.profileSnapshot)
            .filter(([, value]) => typeof value !== 'object')
            .map(([key, value]) => (
              <div key={key} className="contents">
                <dt className="text-gray-500">{key}</dt>
                <dd className="text-gray-900">{String(value ?? '-')}</dd>
              </div>
            ))}
      </dl>

      <h2 className="mt-8 text-sm font-semibold text-gray-900">KYC (customer-level, applies to every application)</h2>
      <p className="mt-1 text-sm text-gray-600">Overall: {kyc.overallStatus}</p>
      <div className="mt-3 space-y-3">
        {kyc.documents.map((doc) => (
          <ReviewDocumentCard
            key={doc.documentType}
            document={doc}
            canAct={kyc.isAssignedToMe}
            onVerify={() => run(() => kycService.verifyDocument(doc.documentId), 'Could not verify this document.')}
            onReject={(reasonCode, comment) =>
              run(() => kycService.rejectDocument(doc.documentId, reasonCode, comment), 'Could not reject this document.')
            }
            disabled={busy}
          />
        ))}
      </div>

      {application.documents.length > 0 && (
        <>
          <h2 className="mt-8 text-sm font-semibold text-gray-900">Product documents</h2>
          <div className="mt-3 space-y-3">
            {application.documents.map((doc) => (
              <ReviewDocumentCard
                key={doc.documentType}
                document={doc}
                canAct={application.isAssignedToMe}
                onVerify={() => run(() => applicationsService.verifyDocument(id, doc.documentId), 'Could not verify this document.')}
                onReject={(reasonCode, comment) =>
                  run(
                    () => applicationsService.rejectDocument(id, doc.documentId, reasonCode, comment),
                    'Could not reject this document.',
                  )
                }
                disabled={busy}
              />
            ))}
          </div>
        </>
      )}

      {application.status === 'UnderReview' && application.isAssignedToMe && (
        <>
          <RequestDocumentsForm
            disabled={busy}
            onSubmit={(comment) =>
              run(() => applicationsService.requestDocuments(id, comment), 'Could not request documents.')
            }
          />

          <DecisionPanel
            disabled={busy}
            onApprove={() => run(() => applicationsService.approve(id), 'Could not approve this application.')}
            onReject={(reasonCode, note) =>
              run(() => applicationsService.reject(id, reasonCode, note), 'Could not reject this application.')
            }
          />
        </>
      )}
    </section>
  )
}

const ReviewDocumentCard = ({ document, canAct, onVerify, onReject, disabled }) => {
  const [reasonCode, setReasonCode] = useState(DOCUMENT_REASON_CODES[0][0])
  const [comment, setComment] = useState('')
  const [showRejectForm, setShowRejectForm] = useState(false)

  const canDecide = canAct && document.status === 'Uploaded'

  return (
    <div className="rounded-xl border border-gray-200 p-4">
      <div className="flex items-center justify-between">
        <span className="text-sm font-medium text-gray-900">{document.documentType}</span>
        <span className="text-xs font-semibold text-gray-600">{document.status ?? 'Not uploaded'}</span>
      </div>

      {document.status === 'Rejected' && (
        <p className="mt-2 text-sm text-red-600">
          {document.rejectionReasonCode}: {document.rejectionReason}
        </p>
      )}

      {canDecide && (
        <div className="mt-3 flex flex-wrap items-center gap-3">
          <button
            type="button"
            onClick={onVerify}
            disabled={disabled}
            className="rounded-lg bg-green-600 px-3 py-1.5 text-sm font-semibold text-white hover:bg-green-700 disabled:opacity-60"
          >
            Verify
          </button>
          <button
            type="button"
            onClick={() => setShowRejectForm((prev) => !prev)}
            disabled={disabled}
            className="rounded-lg border border-red-300 px-3 py-1.5 text-sm font-semibold text-red-600 hover:bg-red-50 disabled:opacity-60"
          >
            Reject
          </button>
        </div>
      )}

      {showRejectForm && (
        <div className="mt-3 space-y-2 rounded-lg bg-gray-50 p-3">
          <select value={reasonCode} onChange={(e) => setReasonCode(e.target.value)} className="w-full rounded-lg border border-gray-300 px-3 py-2 text-sm">
            {DOCUMENT_REASON_CODES.map(([code, label]) => (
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
            onClick={() => {
              onReject(reasonCode, comment || null)
              setShowRejectForm(false)
            }}
            disabled={disabled}
            className="rounded-lg bg-red-600 px-3 py-1.5 text-sm font-semibold text-white hover:bg-red-700 disabled:opacity-60"
          >
            Confirm rejection
          </button>
        </div>
      )}
    </div>
  )
}

const RequestDocumentsForm = ({ onSubmit, disabled }) => {
  const [comment, setComment] = useState('')

  return (
    <div className="mt-8 rounded-xl border border-gray-200 p-4">
      <h2 className="text-sm font-semibold text-gray-900">Request more documents (BO-05)</h2>
      <textarea
        value={comment}
        onChange={(e) => setComment(e.target.value)}
        placeholder="Tell the customer what's needed and why"
        className="mt-2 w-full rounded-lg border border-gray-300 px-3 py-2 text-sm"
      />
      <button
        type="button"
        onClick={() => comment.trim() && onSubmit(comment)}
        disabled={disabled || !comment.trim()}
        className="mt-2 rounded-lg border border-amber-300 px-3 py-1.5 text-sm font-semibold text-amber-700 hover:bg-amber-50 disabled:opacity-60"
      >
        Request documents
      </button>
    </div>
  )
}

const DecisionPanel = ({ onApprove, onReject, disabled }) => {
  const [reasonCode, setReasonCode] = useState(APPLICATION_REASON_CODES[0][0])
  const [note, setNote] = useState('')
  const [showRejectForm, setShowRejectForm] = useState(false)

  return (
    <div className="mt-6 rounded-xl border border-gray-200 p-4">
      <h2 className="text-sm font-semibold text-gray-900">Decision (BO-06)</h2>
      <p className="mt-1 text-xs text-gray-500">Approval requires customer KYC Verified and all product documents Verified.</p>
      <div className="mt-3 flex flex-wrap items-center gap-3">
        <button
          type="button"
          onClick={onApprove}
          disabled={disabled}
          className="rounded-lg bg-green-600 px-4 py-2 text-sm font-semibold text-white hover:bg-green-700 disabled:opacity-60"
        >
          Approve
        </button>
        <button
          type="button"
          onClick={() => setShowRejectForm((prev) => !prev)}
          disabled={disabled}
          className="rounded-lg border border-red-300 px-4 py-2 text-sm font-semibold text-red-600 hover:bg-red-50 disabled:opacity-60"
        >
          Reject application
        </button>
      </div>

      {showRejectForm && (
        <div className="mt-3 space-y-2 rounded-lg bg-gray-50 p-3">
          <select value={reasonCode} onChange={(e) => setReasonCode(e.target.value)} className="w-full rounded-lg border border-gray-300 px-3 py-2 text-sm">
            {APPLICATION_REASON_CODES.map(([code, label]) => (
              <option key={code} value={code}>
                {label}
              </option>
            ))}
          </select>
          <textarea
            value={note}
            onChange={(e) => setNote(e.target.value)}
            placeholder="Internal note (never shown to the customer)"
            className="w-full rounded-lg border border-gray-300 px-3 py-2 text-sm"
          />
          <button
            type="button"
            onClick={() => {
              onReject(reasonCode, note || null)
              setShowRejectForm(false)
            }}
            disabled={disabled}
            className="rounded-lg bg-red-600 px-3 py-1.5 text-sm font-semibold text-white hover:bg-red-700 disabled:opacity-60"
          >
            Confirm rejection
          </button>
        </div>
      )}
    </div>
  )
}

export default ApplicationReview
