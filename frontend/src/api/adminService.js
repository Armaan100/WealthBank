import axiosInstance from './axiosInstance'

// ADM-01..03. Admin only.
const adminService = {
  createStaffUser: (fullName, email, role) => axiosInstance.post('/admin/staff', { fullName, email, role }),
  getStaffUsers: () => axiosInstance.get('/admin/staff'),
  deactivateStaffUser: (userId) => axiosInstance.post(`/admin/staff/${userId}/deactivate`),
  reactivateStaffUser: (userId) => axiosInstance.post(`/admin/staff/${userId}/reactivate`),
  getDashboard: () => axiosInstance.get('/admin/dashboard'),
  getAuditLog: (params) => axiosInstance.get('/admin/audit-log', { params }),
}

export default adminService
