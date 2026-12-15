import axiosInstance from './axiosInstance'

// TKT-01..07. Same thin-wrapper pattern as the other *Service files.
const ticketsService = {
  raise: (category, subject, description, linkedApplicationId) =>
    axiosInstance.post('/tickets', { category, subject, description, linkedApplicationId }),
  getMyTickets: () => axiosInstance.get('/tickets'),
  getDetail: (ticketId) => axiosInstance.get(`/tickets/${ticketId}`),
  addCustomerMessage: (ticketId, body) => axiosInstance.post(`/tickets/${ticketId}/messages`, { body }),

  // Agent/Admin only.
  getQueue: (params) => axiosInstance.get('/tickets/queue', { params }),
  addAgentMessage: (ticketId, body, isInternalNote) =>
    axiosInstance.post(`/tickets/${ticketId}/agent-messages`, { body, isInternalNote }),
  pickUp: (ticketId) => axiosInstance.post(`/tickets/${ticketId}/pickup`),
  resolve: (ticketId) => axiosInstance.post(`/tickets/${ticketId}/resolve`),
  close: (ticketId) => axiosInstance.post(`/tickets/${ticketId}/close`),
  setPriority: (ticketId, priority) => axiosInstance.put(`/tickets/${ticketId}/priority`, { priority }),
}

export default ticketsService
