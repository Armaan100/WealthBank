import { BrowserRouter, Route, Routes } from 'react-router-dom'
import ProtectedRoute from './components/auth/ProtectedRoute'
import Layout from './components/layout/Layout'
import { AuthProvider } from './context/AuthContext'
import { NotificationsProvider } from './context/NotificationsContext'
import AdminDashboard from './pages/admin/AdminDashboard'
import AuditLog from './pages/admin/AuditLog'
import StaffManagement from './pages/admin/StaffManagement'
import ApplicationDetail from './pages/ApplicationDetail'
import ChangePassword from './pages/ChangePassword'
import CustomerSearch from './pages/CustomerSearch'
import Dashboard from './pages/Dashboard'
import ForgotPassword from './pages/ForgotPassword'
import Home from './pages/Home'
import About from './pages/About'
import Login from './pages/Login'
import Kyc from './pages/Kyc'
import MyApplications from './pages/MyApplications'
import NotFound from './pages/NotFound'
import ApplicationReview from './pages/officer/ApplicationReview'
import ApplicationsQueue from './pages/officer/ApplicationsQueue'
import KycQueue from './pages/officer/KycQueue'
import KycAccessRequests from './pages/admin/KycAccessRequests'
import ApplicationAccessRequests from './pages/admin/ApplicationAccessRequests'
import KycReview from './pages/officer/KycReview'
import ProductDetail from './pages/ProductDetail'
import Products from './pages/Products'
import Profile from './pages/Profile'
import RaiseTicket from './pages/RaiseTicket'
import Register from './pages/Register'
import ResetPassword from './pages/ResetPassword'
import TicketDetail from './pages/TicketDetail'
import Tickets from './pages/Tickets'
import TicketsQueue from './pages/agent/TicketsQueue'
import VerifyEmail from './pages/VerifyEmail'

const App = () => {
  return (
    <AuthProvider>
      <NotificationsProvider>
        <BrowserRouter>
          <Routes>
            <Route element={<Layout />}>
              <Route path="/" element={<Home />} />
              <Route path="/about" element={<About />} />
              <Route path="/register" element={<Register />} />
              <Route path="/login" element={<Login />} />
              <Route path="/verify-email" element={<VerifyEmail />} />
              <Route path="/forgot-password" element={<ForgotPassword />} />
              <Route path="/reset-password" element={<ResetPassword />} />
              <Route path="/products" element={<Products />} />
              <Route path="/products/:code" element={<ProductDetail />} />

              <Route element={<ProtectedRoute />}>
                <Route path="/change-password" element={<ChangePassword />} />
                <Route path="/dashboard" element={<Dashboard />} />
                <Route path="/profile" element={<Profile />} />
                <Route path="/kyc" element={<Kyc />} />
                <Route path="/applications" element={<MyApplications />} />
                <Route path="/applications/:id" element={<ApplicationDetail />} />
                <Route path="/tickets" element={<Tickets />} />
                <Route path="/tickets/new" element={<RaiseTicket />} />
                <Route path="/tickets/:id" element={<TicketDetail />} />
              </Route>

              <Route element={<ProtectedRoute roles={['Officer', 'Admin', 'SubAdmin']} />}>
                <Route path="/officer/kyc" element={<KycQueue />} />
                <Route path="/officer/kyc/:customerUserId" element={<KycReview />} />
              </Route>

              <Route element={<ProtectedRoute roles={['Officer', 'Admin', 'SubAdmin']} />}>
                <Route path="/officer/applications" element={<ApplicationsQueue />} />
                <Route path="/officer/applications/:id" element={<ApplicationReview />} />
              </Route>

              <Route element={<ProtectedRoute roles={['Officer', 'Agent', 'Admin', 'SubAdmin']} />}>
                <Route path="/customers/search" element={<CustomerSearch />} />
              </Route>

              <Route element={<ProtectedRoute roles={['Agent', 'Admin', 'SubAdmin', 'Officer']} />}>
                <Route path="/agent/tickets" element={<TicketsQueue />} />
              </Route>

              <Route element={<ProtectedRoute roles={['Admin', 'SubAdmin']} />}>
                <Route path="/admin/staff" element={<StaffManagement />} />
                <Route path="/admin/dashboard" element={<AdminDashboard />} />
                <Route path="/admin/audit-log" element={<AuditLog />} />
                <Route path="/admin/kyc-access-requests" element={<KycAccessRequests />} />
                <Route path="/admin/application-access-requests" element={<ApplicationAccessRequests />} />
              </Route>

              <Route path="*" element={<NotFound />} />
            </Route>
          </Routes>
        </BrowserRouter>
      </NotificationsProvider>
    </AuthProvider>
  )
}

export default App
