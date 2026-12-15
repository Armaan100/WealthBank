import axiosInstance from './axiosInstance'

// KYC-01..08. Same thin-wrapper pattern as authService/profileService.
const kycService = {
  getStatus: () => axiosInstance.get('/kyc/status'),
  uploadDocument: (documentType, file) => {
    const form = new FormData()
    form.append('file', file)
    return axiosInstance.post(`/kyc/documents/${documentType}`, form, {
      headers: { 'Content-Type': 'multipart/form-data' },
    })
  },
  getDownloadUrl: (documentId) => axiosInstance.get(`/kyc/documents/${documentId}/download-url`),

  // Officer/Admin/SubAdmin only.
  getQueue: () => axiosInstance.get('/kyc/queue'),
  getCustomerStatus: (customerUserId) => axiosInstance.get(`/kyc/customers/${customerUserId}/status`),
  verifyDocument: (documentId) => axiosInstance.post(`/kyc/documents/${documentId}/verify`),
  rejectDocument: (documentId, reasonCode, comment) =>
    axiosInstance.post(`/kyc/documents/${documentId}/reject`, { reasonCode, comment }),

  // KYC assignment - the "push" path (Admin/SubAdmin only) and the "pull"
  // path (Officer requesting access, Admin/SubAdmin deciding).
  getAssignableStaff: () => axiosInstance.get('/kyc/assignable-staff'),
  assignCase: (customerUserId, assigneeUserId) =>
    axiosInstance.post(`/kyc/customers/${customerUserId}/assign`, { assigneeUserId }),
  requestAccess: (customerUserId) => axiosInstance.post(`/kyc/customers/${customerUserId}/request-access`),
  getAccessRequests: () => axiosInstance.get('/kyc/access-requests'),
  decideAccessRequest: (requestId, approve, note) =>
    axiosInstance.post(`/kyc/access-requests/${requestId}/decide`, { approve, note }),
}

export default kycService
