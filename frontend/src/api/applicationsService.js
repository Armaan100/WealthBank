import axiosInstance from './axiosInstance'

// APP-01/APP-02. Public catalog browsing + the eligibility pre-check.
const productsService = {
  getCatalog: () => axiosInstance.get('/products'),
  getDetail: (code) => axiosInstance.get(`/products/${code}`),
  getEligibility: (code) => axiosInstance.get(`/products/${code}/eligibility`),
}

// APP-03..09, DOC-01..03. Same thin-wrapper pattern as kycService.
const applicationsService = {
  start: (productCode) => axiosInstance.post('/applications/start', { productCode }),
  saveDraft: (applicationId, fields) => axiosInstance.put(`/applications/${applicationId}/draft`, { fields }),
  submit: (applicationId) => axiosInstance.post(`/applications/${applicationId}/submit`),
  withdraw: (applicationId) => axiosInstance.post(`/applications/${applicationId}/withdraw`),
  getMyApplications: () => axiosInstance.get('/applications'),
  getDetail: (applicationId) => axiosInstance.get(`/applications/${applicationId}`),
  uploadDocument: (applicationId, documentType, file) => {
    const form = new FormData()
    form.append('file', file)
    return axiosInstance.post(`/applications/${applicationId}/documents/${documentType}`, form, {
      headers: { 'Content-Type': 'multipart/form-data' },
    })
  },
  deleteDocument: (applicationId, documentId) =>
    axiosInstance.delete(`/applications/${applicationId}/documents/${documentId}`),
  getDownloadUrl: (applicationId, documentId) =>
    axiosInstance.get(`/applications/${applicationId}/documents/${documentId}/download-url`),
  resubmit: (applicationId) => axiosInstance.post(`/applications/${applicationId}/resubmit`),

  // BO-01..09: officer/admin/subadmin only.
  getQueue: (params) => axiosInstance.get('/applications/queue', { params }),
  getAssignableStaff: () => axiosInstance.get('/applications/assignable-staff'),
  assignCase: (applicationId, assigneeUserId) => axiosInstance.post(`/applications/${applicationId}/assign`, { assigneeUserId }),
  requestAccess: (applicationId) => axiosInstance.post(`/applications/${applicationId}/request-access`),
  getAccessRequests: () => axiosInstance.get('/applications/access-requests'),
  decideAccessRequest: (requestId, approve, note) =>
    axiosInstance.post(`/applications/access-requests/${requestId}/decide`, { approve, note }),
  verifyDocument: (applicationId, documentId) =>
    axiosInstance.post(`/applications/${applicationId}/documents/${documentId}/verify`),
  rejectDocument: (applicationId, documentId, reasonCode, comment) =>
    axiosInstance.post(`/applications/${applicationId}/documents/${documentId}/reject`, { reasonCode, comment }),
  requestDocuments: (applicationId, comment) =>
    axiosInstance.post(`/applications/${applicationId}/request-documents`, { comment }),
  approve: (applicationId) => axiosInstance.post(`/applications/${applicationId}/approve`),
  reject: (applicationId, reasonCode, internalNote) =>
    axiosInstance.post(`/applications/${applicationId}/reject`, { reasonCode, internalNote }),
}

export { productsService }
export default applicationsService
