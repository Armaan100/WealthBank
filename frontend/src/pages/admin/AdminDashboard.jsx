import { useEffect, useState } from 'react'
import adminService from '../../api/adminService'
import { useAuth } from '../../context/AuthContext'

// ADM-02. Sentiment/AI-acceptance-rate metrics aren't included - they read
// from the AI assistant (AI-02/AI-04), which isn't built yet. For a
// SubAdmin, every figure here is already scoped server-side to applications/
// tickets handled by staff THEY created.
const AdminDashboard = () => {
  const { user } = useAuth()
  const isMainAdmin = user?.roles?.includes('Admin')
  const [metrics, setMetrics] = useState(null)

  useEffect(() => {
    adminService.getDashboard().then(({ data }) => setMetrics(data))
  }, [])

  if (!metrics) {
    return <p className="mx-auto max-w-3xl px-4 py-16 text-sm text-gray-500 sm:px-6">Loading...</p>
  }

  return (
    <section className="mx-auto max-w-3xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Operations dashboard</h1>
      <p className="mt-1 text-sm text-gray-500">
        {isMainAdmin ? 'Bank-wide figures.' : 'Figures for applications and tickets handled by staff you created.'}
      </p>

      <div className="mt-6 grid grid-cols-3 gap-4">
        <div className="rounded-xl border border-gray-200 p-4">
          <p className="text-xs text-gray-500">Avg. decision time</p>
          <p className="mt-1 text-2xl font-bold text-gray-900">
            {metrics.averageDecisionTimeHours === null ? '-' : `${metrics.averageDecisionTimeHours.toFixed(1)}h`}
          </p>
        </div>
        <div className={`rounded-xl border p-4 ${metrics.slaBreachCount > 0 ? 'border-red-300 bg-red-50' : 'border-gray-200'}`}>
          <p className="text-xs text-gray-500">SLA breaches (&gt;48h)</p>
          <p className="mt-1 text-2xl font-bold text-gray-900">{metrics.slaBreachCount}</p>
        </div>
        <div className="rounded-xl border border-gray-200 p-4">
          <p className="text-xs text-gray-500">Open tickets</p>
          <p className="mt-1 text-2xl font-bold text-gray-900">{metrics.openTicketCount}</p>
        </div>
      </div>

      <h2 className="mt-8 text-sm font-semibold text-gray-900">Applications by status</h2>
      <div className="mt-3 space-y-1">
        {metrics.applicationsByStatus.map((entry) => (
          <div key={entry.status} className="flex items-center justify-between rounded-lg border border-gray-200 px-3 py-2 text-sm">
            <span>{entry.status}</span>
            <span className="font-semibold text-gray-900">{entry.count}</span>
          </div>
        ))}
      </div>

      <h2 className="mt-8 text-sm font-semibold text-gray-900">Applications by product</h2>
      <div className="mt-3 space-y-1">
        {metrics.applicationsByProduct.map((entry) => (
          <div key={entry.productCode} className="flex items-center justify-between rounded-lg border border-gray-200 px-3 py-2 text-sm">
            <span>{entry.productName}</span>
            <span className="font-semibold text-gray-900">{entry.count}</span>
          </div>
        ))}
      </div>
    </section>
  )
}

export default AdminDashboard
