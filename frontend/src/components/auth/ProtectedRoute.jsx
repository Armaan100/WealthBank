import { Navigate, Outlet, useLocation } from 'react-router-dom'
import { useAuth } from '../../context/AuthContext'

// Matches the IAP_OFFICIAL pattern of a per-role route guard. Only one role
// exists end-to-end so far (Customer), so this checks "is anyone logged
// in" - it takes an optional `roles` list so it's ready to gate
// Officer/Admin-only pages later without changing its shape.
const ProtectedRoute = ({ roles }) => {
  const { user, loading } = useAuth()
  const location = useLocation()

  if (loading) {
    // Still restoring the session from the refresh cookie (see
    // AuthContext) - redirecting now would wrongly bounce a logged-in
    // user to /login before we actually know they're logged out.
    return null
  }

  if (!user) {
    return <Navigate to="/login" state={{ from: location.pathname }} replace />
  }

  if (roles && !roles.some((role) => user.roles?.includes(role))) {
    return <Navigate to="/" replace />
  }

  // AUTH-09: a staff account that hasn't changed its temporary password
  // yet can't reach anything else - the server enforces this too
  // (MustChangePasswordMiddleware), this is just what stops the UI from
  // even trying and getting a confusing 403 back.
  if (user.mustChangePassword && location.pathname !== '/change-password') {
    return <Navigate to="/change-password" replace />
  }

  return <Outlet />
}

export default ProtectedRoute
