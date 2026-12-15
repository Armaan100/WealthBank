import { useEffect, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import applicationsService, { productsService } from '../api/applicationsService'
import { useAuth } from '../context/AuthContext'

// APP-01/APP-02: public product detail, with an eligibility pre-check and
// "Apply" button that only make sense once the visitor is logged in.
const ProductDetail = () => {
  const { code } = useParams()
  const { user } = useAuth()
  const navigate = useNavigate()
  const [product, setProduct] = useState(null)
  const [eligibility, setEligibility] = useState(null)
  const [error, setError] = useState('')
  const [starting, setStarting] = useState(false)

  useEffect(() => {
    productsService.getDetail(code).then(({ data }) => setProduct(data))
  }, [code])

  useEffect(() => {
    if (!user) {
      return
    }

    productsService
      .getEligibility(code)
      .then(({ data }) => setEligibility(data))
      .catch(() => setEligibility(null))
  }, [code, user])

  if (!product) {
    return <p className="mx-auto max-w-2xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  const handleApply = async () => {
    setError('')
    setStarting(true)
    try {
      const { data } = await applicationsService.start(product.code)
      navigate(`/applications/${data.id}`)
    } catch (err) {
      setError(err.response?.data?.title ?? 'Could not start an application for this product.')
    } finally {
      setStarting(false)
    }
  }

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <span className="text-xs font-semibold uppercase tracking-wide text-brand-600">{product.category}</span>
      <h1 className="mt-1 text-2xl font-bold text-gray-900">{product.name}</h1>
      <p className="mt-2 text-sm text-gray-600">{product.description}</p>

      <ul className="mt-4 space-y-1 text-sm text-gray-600">
        {product.features.map((feature) => (
          <li key={feature}>- {feature}</li>
        ))}
      </ul>

      <dl className="mt-6 grid grid-cols-2 gap-3 rounded-xl border border-gray-200 p-4 text-sm">
        <dt className="text-gray-500">Age</dt>
        <dd className="text-gray-900">
          {product.minAge}
          {product.maxAge ? `-${product.maxAge}` : '+'}
        </dd>
        {product.minAnnualIncome && (
          <>
            <dt className="text-gray-500">Minimum annual income</dt>
            <dd className="text-gray-900">{product.minAnnualIncome.toLocaleString()}</dd>
          </>
        )}
        {product.requiredProductDocuments.length > 0 && (
          <>
            <dt className="text-gray-500">Documents needed</dt>
            <dd className="text-gray-900">{product.requiredProductDocuments.join(', ')}</dd>
          </>
        )}
      </dl>

      {error && <p className="mt-4 rounded-lg bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>}

      {!user && <p className="mt-6 text-sm text-gray-600">Sign in to check eligibility and apply.</p>}

      {user && eligibility && !eligibility.eligible && (
        <div className="mt-6 rounded-lg bg-amber-50 px-3 py-2 text-sm text-amber-800">
          <p className="font-medium">You may not be eligible for this product yet:</p>
          <ul className="mt-1 list-inside list-disc">
            {eligibility.reasons.map((reason) => (
              <li key={reason}>{reason}</li>
            ))}
          </ul>
        </div>
      )}

      {user && (
        <button
          type="button"
          onClick={handleApply}
          disabled={starting}
          className="mt-6 rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600 disabled:opacity-60"
        >
          {starting ? 'Starting...' : 'Apply now'}
        </button>
      )}
    </section>
  )
}

export default ProductDetail
