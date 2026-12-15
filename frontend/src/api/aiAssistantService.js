import axiosInstance from './axiosInstance'

// AI-01..04, AI-07, AI-08. Agent/Admin/SubAdmin only - same thin-wrapper pattern as the other *Service files.
const aiAssistantService = {
  getInsights: (ticketId, refresh = false) => axiosInstance.get(`/tickets/${ticketId}/ai/insights`, { params: { refresh } }),
  getSuggestedReply: (ticketId, tone) => axiosInstance.post(`/tickets/${ticketId}/ai/reply`, { tone }),
  submitFeedback: (ticketId, insightId, isHelpful, comment) =>
    axiosInstance.post(`/tickets/${ticketId}/ai/insights/${insightId}/feedback`, { isHelpful, comment }),
}

export default aiAssistantService
