import { Link } from 'react-router-dom'

const NotFound = () => {
  return (
    <section className="mx-auto flex max-w-6xl flex-col items-center px-4 py-24 text-center sm:px-6">
      <p className="text-sm font-semibold text-brand-600">404</p>
      <h1 className="mt-2 text-3xl font-bold text-gray-900">
        Page not found
      </h1>
      <p className="mt-3 text-gray-600">
        This page doesn&apos;t exist yet, or you followed a broken link.
      </p>
      <Link
        to="/"
        className="mt-8 rounded-lg bg-brand-500 px-5 py-2.5 text-sm font-semibold text-white hover:bg-brand-600"
      >
        Back to home
      </Link>
    </section>
  )
}

export default NotFound
