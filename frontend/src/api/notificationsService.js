import axiosInstance from './axiosInstance'

// NOTIF-01. Same thin-wrapper pattern as the other *Service files.
const notificationsService = {
  getMyNotifications: () => axiosInstance.get('/notifications'),
  getUnreadCount: () => axiosInstance.get('/notifications/unread-count'),
  markAsRead: (notificationId) => axiosInstance.post(`/notifications/${notificationId}/read`),
  markAllAsRead: () => axiosInstance.post('/notifications/read-all'),
}

export default notificationsService
