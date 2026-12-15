import { useEffect, useState } from 'react'
import adminService from '../../api/adminService'
import { useAuth } from '../../context/AuthContext'

const ACTIONS = [
  'Login.Success',
  'Login.Failure',
  'Kyc.DocumentVerified',
  'Kyc.DocumentRejected',
  'Kyc.Assigned',
  'Kyc.AccessRequested',
  'Kyc.AccessApproved',
  'Kyc.AccessRejected',
  'Application.StatusChanged',
  'Application.Assigned',
  'Application.AccessRequested',
  'Application.AccessApproved',
  'Application.AccessRejected',
  'Document.Accessed',
  'Staff.Created',
  'Staff.Deactivated',
  'Staff.Reactivated',
  'Password.Changed',
]

// ADM-03.
const AuditLog = () => {
  const { user } = useAuth()
  const isMainAdmin = user?.roles?.includes('Admin')
  const [entries, setEntries] = useState(null)
  const [action, setAction] = useState('')

  useEffect(() => {
    adminService.getAuditLog({ action: action || undefined }).then(({ data }) => setEntries(data))
  }, [action])

  return (
    <section className="mx-auto max-w-4xl px-4 py-16 sm:px-6">
      <h1 className="text-2xl font-bold text-gray-900">Audit log</h1>
      <p className="mt-1 text-sm text-gray-500">
        {isMainAdmin ? 'Every action in the system.' : 'Your actions and actions by staff you created.'}
      </p>

      <select value={action} onChange={(e) => setAction(e.target.value)} className="mt-4 rounded-lg border border-gray-300 px-3 py-2 text-sm">
        <option value="">All actions</option>
        {ACTIONS.map((a) => (
          <option key={a} value={a}>
            {a}
          </option>
        ))}
      </select>

      {!entries ? (
        <p className="mt-8 text-sm text-gray-500">Loading...</p>
      ) : (
        <div className="mt-6 overflow-x-auto rounded-xl border border-gray-200">
          <table className="w-full text-left text-sm">
            <thead className="bg-gray-50 text-xs uppercase text-gray-500">
              <tr>
                <th className="px-3 py-2">When</th>
                <th className="px-3 py-2">Action</th>
                <th className="px-3 py-2">Actor</th>
                <th className="px-3 py-2">Details</th>
                <th className="px-3 py-2">IP</th>
              </tr>
            </thead>
            <tbody>
              {entries.map((entry) => (
                <tr key={entry.id} className="border-t border-gray-100">
                  <td className="px-3 py-2 text-gray-500">{new Date(entry.createdAtUtc).toLocaleString()}</td>
                  <td className="px-3 py-2 font-medium text-gray-900">{entry.action}</td>
                  <td className="px-3 py-2">{entry.actorEmail ?? '-'}</td>
                  <td className="px-3 py-2 text-gray-600">{entry.details ?? '-'}</td>
                  <td className="px-3 py-2 text-gray-500">{entry.ipAddress ?? '-'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

export default AuditLog
