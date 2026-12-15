import { useEffect, useRef, useState } from 'react'
import { useParams } from 'react-router-dom'
import applicationsService, { productsService } from '../api/applicationsService'
import { useNotifications } from '../context/NotificationsContext'

const MAX_SIZE_BYTES = 5 * 1024 * 1024

const WITHDRAWABLE_STATUSES = ['Submitted', 'UnderReview', 'DocumentsRequired']

// APP-03's wizard (while Draft) and TRK-01's read-only timeline (once submitted) - one page, because they're really
// two views of the same "where does my application for this product stand" question.
const ApplicationDetail = () => {
  const { id } = useParams()
  const { notifications } = useNotifications()
  const [application, setApplication] = useState(null)
  const [product, setProduct] = useState(null)
  const [fields, setFields] = useState({})
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const lastHandledNotificationId = useRef(null)

  const load = async () => {
    const { data } = await applicationsService.getDetail(id)
    setApplication(data)
    setFields(data.fields ?? {})
    const { data: productData } = await productsService.getDetail(data.productCode)
    setProduct(productData)
  }

  useEffect(() => {
    load()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id])

  // TRK-03: a push about THIS application (status change, document decision,
  // officer action) refreshes the page itself, not just the bell icon.
  useEffect(() => {
    const latest = notifications[0]
    if (!latest || latest.id === lastHandledNotificationId.current) {
      return
    }
    lastHandledNotificationId.current = latest.id
    if (latest.link === `/applications/${id}`) {
      load()
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [notifications, id])

  if (!application || !product) {
    return <p className="mx-auto max-w-2xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  const isDraft = application.status === 'Draft'
  const isDocumentsRequired = application.status === 'DocumentsRequired'
  const canUploadDocuments = isDraft || isDocumentsRequired

  const handleFieldChange = (key, value) => setFields((prev) => ({ ...prev, [key]: value }))

  const handleSaveDraft = async () => {
    setError('')
    setBusy(true)
    try {
      await applicationsService.saveDraft(id, fields)
      await load()
    } catch (err) {
      setError(firstError(err) ?? 'Could not save your draft.')
    } finally {
      setBusy(false)
    }
  }

  const handleSubmit = async () => {
    setError('')
    setBusy(true)
    try {
      await applicationsService.saveDraft(id, fields)
      await applicationsService.submit(id)
      await load()
    } catch (err) {
      setError(firstError(err) ?? 'Could not submit your application.')
    } finally {
      setBusy(false)
    }
  }

  const handleWithdraw = async () => {
    setBusy(true)
    try {
      await applicationsService.withdraw(id)
      await load()
    } catch {
      setError('Could not withdraw this application.')
    } finally {
      setBusy(false)
    }
  }

  const handleResubmit = async () => {
    setError('')
    setBusy(true)
    try {
      await applicationsService.resubmit(id)
      await load()
    } catch (err) {
      setError(firstError(err) ?? 'Could not resubmit this application.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-bold text-gray-900">{product.name}</h1>
        <StatusBadge status={application.status} />
      </div>
      {application.referenceNumber && <p className="mt-1 text-sm text-gray-500">{application.referenceNumber}</p>}

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      {isDraft && (
        <>
          <h2 className="mt-8 text-sm font-semibold text-gray-900">Product details</h2>
          <div className="mt-3 space-y-3">
            {product.fields.map((field) => (
              <label key={field.key} className="block text-sm">
                <span className="text-gray-700">{field.label}</span>
                <input
                  type={field.type === 'decimal' || field.type === 'int' ? 'number' : 'text'}
                  value={fields[field.key] ?? ''}
                  onChange={(e) => handleFieldChange(field.key, e.target.value)}
                  onBlur={handleSaveDraft}
                  className="mt-1 w-full rounded-lg border border-gray-300 px-3 py-2"
                />
              </label>
            ))}
          </div>

          <h2 className="mt-8 text-sm font-semibold text-gray-900">Profile &amp; KYC</h2>
          <p className="mt-2 text-sm text-gray-600">
            Your submitted application uses a snapshot of your current profile. Make sure your{' '}
            <a href="/profile" className="font-medium text-brand-600 hover:text-brand-700">profile</a> and{' '}
            <a href="/kyc" className="font-medium text-brand-600 hover:text-brand-700">KYC</a> are up to date before
            submitting.
          </p>

          <div className="mt-8 flex gap-3">
            <button
              type="button"
              onClick={handleSubmit}
              disabled={busy}
              className="rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600 disabled:opacity-60"
            >
              Submit application
            </button>
            <button
              type="button"
              onClick={handleSaveDraft}
              disabled={busy}
              className="rounded-lg border border-gray-300 px-4 py-2 text-sm font-semibold text-gray-700 hover:border-brand-400 disabled:opacity-60"
            >
              Save draft
            </button>
          </div>
        </>
      )}

      {application.documents.length > 0 && (
        <>
          <h2 className="mt-8 text-sm font-semibold text-gray-900">Documents</h2>
          <div className="mt-3 space-y-3">
            {application.documents.map((doc) =>
              canUploadDocuments ? (
                <DocumentSlot
                  key={doc.documentType}
                  applicationId={id}
                  document={doc}
                  allowDelete={isDraft}
                  onChanged={load}
                  onError={setError}
                />
              ) : (
                <div key={doc.documentType} className="flex items-center justify-between rounded-lg border border-gray-200 p-3 text-sm">
                  <span>{doc.documentType}</span>
                  <StatusBadge status={doc.status ?? 'NotUploaded'} />
                </div>
              ),
            )}
          </div>
        </>
      )}

      {isDocumentsRequired && (
        <button
          type="button"
          onClick={handleResubmit}
          disabled={busy}
          className="mt-4 rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600 disabled:opacity-60"
        >
          Resubmit application
        </button>
      )}

      {!isDraft && (
        <>
          <h2 className="mt-8 text-sm font-semibold text-gray-900">Timeline</h2>
          <ol className="mt-3 space-y-2 border-l border-gray-200 pl-4">
            {application.history.map((entry, index) => (
              <li key={index} className="text-sm">
                <p className="font-medium text-gray-900">{entry.toStatus}</p>
                <p className="text-gray-500">{new Date(entry.timestampUtc).toLocaleString()}</p>
                {entry.comment && <p className="text-gray-600">{entry.comment}</p>}
              </li>
            ))}
          </ol>

          {WITHDRAWABLE_STATUSES.includes(application.status) && (
            <button
              type="button"
              onClick={handleWithdraw}
              disabled={busy}
              className="mt-8 rounded-lg border border-red-300 px-4 py-2 text-sm font-semibold text-red-600 hover:bg-red-50 disabled:opacity-60"
            >
              Withdraw application
            </button>
          )}
        </>
      )}
    </section>
  )
}

const DocumentSlot = ({ applicationId, document, allowDelete, onChanged, onError }) => {
  const [uploading, setUploading] = useState(false)

  const handleFileChange = async (e) => {
    const file = e.target.files?.[0]
    e.target.value = ''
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
      await applicationsService.uploadDocument(applicationId, document.documentType, file)
      await onChanged()
    } catch (err) {
      onError(firstError(err) ?? 'Upload failed. Please try again.')
    } finally {
      setUploading(false)
    }
  }

  const handleView = async () => {
    const { data } = await applicationsService.getDownloadUrl(applicationId, document.documentId)
    window.open(data.url, '_blank', 'noopener,noreferrer')
  }

  const handleDelete = async () => {
    setUploading(true)
    try {
      await applicationsService.deleteDocument(applicationId, document.documentId)
      await onChanged()
    } catch {
      onError('Could not remove this document.')
    } finally {
      setUploading(false)
    }
  }

  return (
    <div className="rounded-xl border border-gray-200 p-4">
      <div className="flex items-center justify-between">
        <span className="text-sm font-medium text-gray-900">{document.documentType}</span>
        <StatusBadge status={document.status ?? 'NotUploaded'} />
      </div>

      {document.status === 'Rejected' && document.rejectionReason && (
        <p className="mt-2 text-sm text-red-600">{document.rejectionReason}</p>
      )}

      <div className="mt-3 flex items-center gap-3">
        {document.documentId && (
          <>
            <button type="button" onClick={handleView} className="text-sm font-medium text-brand-600 hover:text-brand-700">
              View
            </button>
            {allowDelete && (
              <button type="button" onClick={handleDelete} disabled={uploading} className="text-sm font-medium text-red-600 hover:text-red-700">
                Remove
              </button>
            )}
          </>
        )}
        <label className="cursor-pointer text-sm font-medium text-gray-700 hover:text-brand-700">
          {uploading ? 'Uploading...' : document.documentId ? 'Re-upload' : 'Upload'}
          <input type="file" accept=".pdf,.jpg,.jpeg,.png" onChange={handleFileChange} disabled={uploading} className="hidden" />
        </label>
      </div>
    </div>
  )
}

const STATUS_STYLES = {
  Draft: 'bg-gray-100 text-gray-600',
  Submitted: 'bg-amber-100 text-amber-700',
  UnderReview: 'bg-amber-100 text-amber-700',
  DocumentsRequired: 'bg-amber-100 text-amber-700',
  Uploaded: 'bg-amber-100 text-amber-700',
  Approved: 'bg-green-100 text-green-700',
  Verified: 'bg-green-100 text-green-700',
  Rejected: 'bg-red-100 text-red-700',
  Withdrawn: 'bg-gray-100 text-gray-500',
  Expired: 'bg-gray-100 text-gray-500',
  NotUploaded: 'bg-gray-100 text-gray-500',
}

const StatusBadge = ({ status }) => (
  <span className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${STATUS_STYLES[status] ?? 'bg-gray-100 text-gray-500'}`}>
    {status}
  </span>
)

const firstError = (err) => err.response?.data?.title ?? err.response?.data?.errors?.['']?.[0]

export default ApplicationDetail
