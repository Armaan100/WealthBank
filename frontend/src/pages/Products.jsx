import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { productsService } from '../api/applicationsService'

// APP-01: browsing the catalog is public - no login needed.
const Products = () => {
  const [products, setProducts] = useState(null)

  useEffect(() => {
    productsService.getCatalog().then(({ data }) => setProducts(data))
  }, [])

  if (!products) {
    return <p className="mx-auto max-w-4xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  return (
    <section className="mx-auto max-w-4xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Our products</h1>
      <p className="mt-2 text-sm text-gray-600">Browse what we offer. Sign in to check eligibility and apply.</p>

      <div className="mt-8 grid gap-4 sm:grid-cols-2">
        {products.map((product) => (
          <Link
            key={product.code}
            to={`/products/${product.code}`}
            className="rounded-xl border border-gray-200 p-5 hover:border-brand-400 hover:shadow-sm"
          >
            <span className="text-xs font-semibold uppercase tracking-wide text-brand-600">{product.category}</span>
            <h2 className="mt-1 text-lg font-semibold text-gray-900">{product.name}</h2>
            <p className="mt-2 text-sm text-gray-600">{product.description}</p>
            <ul className="mt-3 space-y-1 text-sm text-gray-500">
              {product.features.map((feature) => (
                <li key={feature}>- {feature}</li>
              ))}
            </ul>
          </Link>
        ))}
      </div>
    </section>
  )
}

export default Products
