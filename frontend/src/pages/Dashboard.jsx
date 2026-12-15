import { Link } from 'react-router-dom'
import OnboardingTracker from '../components/dashboard/OnboardingTracker'
import { useAuth } from '../context/AuthContext'

const Dashboard = () => {
  const { user } = useAuth()

  // Each staff account has exactly ONE role (Officer, Agent or Admin - see
  // docs/01-business-requirements.md §2's "a user has exactly one role"),
  // never a CustomerProfile (only customers get one at registration), so
  // the onboarding tracker has nothing to fetch for any of them. An Admin
  // sees every staff queue; Officer/Agent each see only their own.
  const roles = user?.roles ?? []
  const isOfficer = roles.includes('Officer') || roles.includes('Admin')
  const isAgent = roles.includes('Agent') || roles.includes('Admin')
  const isAdmin = roles.includes('Admin')
  const isSubAdmin = roles.includes('SubAdmin')
  const isStaff = isOfficer || isAgent || isSubAdmin

  return (
    <section className="mx-auto max-w-2xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Welcome, {user?.displayName}</h1>
      <p className="mt-2 text-sm text-gray-600">{user?.email}</p>
      <p className="mt-1 text-sm text-gray-500">Role: {user?.roles?.join(', ')}</p>

      {isStaff ? (
        <div className="mt-6 flex flex-wrap gap-3">
          <Link
            to="/customers/search"
            className="inline-block rounded-lg border border-gray-300 px-4 py-2 text-sm font-semibold text-gray-700 hover:border-brand-400"
          >
            Search customers
          </Link>
          {(isOfficer || isSubAdmin) && (
            <Link
              to="/officer/applications"
              className="inline-block rounded-lg bg-brand-500 px-4 py-2 text-sm font-semibold text-white hover:bg-brand-600"
            >
              Applications queue
            </Link>
          )}
          {(isOfficer || isSubAdmin) && (
            <Link
              to="/officer/kyc"
              className="inline-block rounded-lg border border-gray-300 px-4 py-2 text-sm font-semibold text-gray-700 hover:border-brand-400"
            >
              KYC queue
            </Link>
          )}
          {(isAgent || isOfficer) && (
            <Link
              to="/agent/tickets"
              className="inline-block rounded-lg border border-gray-300 px-4 py-2 text-sm font-semibold text-gray-700 hover:border-brand-400"
            >
              Tickets queue
            </Link>
          )}
          {(isAdmin || isSubAdmin) && (
            <>
              <Link
                to="/admin/staff"
                className="inline-block rounded-lg border border-gray-300 px-4 py-2 text-sm font-semibold text-gray-700 hover:border-brand-400"
              >
                Staff accounts
              </Link>
              <Link
                to="/admin/dashboard"
                className="inline-block rounded-lg border border-gray-300 px-4 py-2 text-sm font-semibold text-gray-700 hover:border-brand-400"
              >
                Operations dashboard
              </Link>
              <Link
                to="/admin/audit-log"
                className="inline-block rounded-lg border border-gray-300 px-4 py-2 text-sm font-semibold text-gray-700 hover:border-brand-400"
              >
                Audit log
              </Link>
              <Link
                to="/admin/kyc-access-requests"
                className="inline-block rounded-lg border border-gray-300 px-4 py-2 text-sm font-semibold text-gray-700 hover:border-brand-400"
              >
                KYC access requests
              </Link>
              <Link
                to="/admin/application-access-requests"
                className="inline-block rounded-lg border border-gray-300 px-4 py-2 text-sm font-semibold text-gray-700 hover:border-brand-400"
              >
                Application access requests
              </Link>
            </>
          )}
        </div>
      ) : (
        <>
          <OnboardingTracker />
          <div className="mt-4 flex gap-4">
            <Link to="/applications" className="text-sm font-medium text-brand-600 hover:text-brand-700">
              View my applications
            </Link>
            <Link to="/tickets" className="text-sm font-medium text-brand-600 hover:text-brand-700">
              Support tickets
            </Link>
          </div>
        </>
      )}

      <div className="mt-6 flex items-center gap-4">
        <Link to="/change-password" className="text-sm font-medium text-gray-600 hover:text-brand-700">
          Change password
        </Link>
      </div>
    </section>
  )
}

export default Dashboard
