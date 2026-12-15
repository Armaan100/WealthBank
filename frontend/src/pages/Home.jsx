import { Link } from 'react-router-dom'
import HeroIllustration from '../components/home/HeroIllustration'

const Home = () => {
  return (
    <section className="mx-auto max-w-6xl px-4 py-20 sm:px-6 sm:py-28">
      <div className="flex flex-col items-center gap-12 md:flex-row md:justify-between">
        <div className="max-w-2xl">
          <h1 className="text-4xl font-bold tracking-tight text-gray-900 sm:text-5xl">
            Open an account.
            <br />
            <span className="text-brand-600">Apply in minutes.</span>
          </h1>
          <p className="mt-6 max-w-xl text-lg text-gray-600">
            Savings, fixed deposits, credit cards, personal loans and wealth
            management - one secure profile, one KYC, every product you need.
          </p>
          <div className="mt-8 flex flex-wrap gap-4">
            <Link
              to="/register"
              className="rounded-lg bg-brand-500 px-6 py-3 text-sm font-semibold text-white shadow-sm transition hover:bg-brand-600"
            >
              Create your account
            </Link>
            <Link
              to="/login"
              className="rounded-lg border border-gray-300 px-6 py-3 text-sm font-semibold text-gray-700 transition hover:border-brand-300 hover:text-brand-700"
            >
              I already have an account
            </Link>
          </div>
        </div>
        <div className="hidden shrink-0 md:block">
          <HeroIllustration />
        </div>
      </div>
    </section>
  )
}

export default Home
