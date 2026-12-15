import axiosInstance from './axiosInstance'

// Thin wrapper around the one axios instance - pages call `authService.register(...)`
// instead of calling axios directly, so the request shape and endpoint path
// live in exactly one place.
const authService = {
  register: (payload) => axiosInstance.post('/auth/register', payload),
  login: (payload) => axiosInstance.post('/auth/login', payload),
  // No body: the refresh token travels as the HttpOnly cookie automatically
  // (withCredentials: true on the instance) - the browser attaches it, this
  // code never sees or touches the raw token value.
  refresh: () => axiosInstance.post('/auth/refresh'),
  logout: () => axiosInstance.post('/auth/logout'),
  me: () => axiosInstance.get('/auth/me'),
  confirmEmail: (userId, token) => axiosInstance.post('/auth/confirm-email', { userId, token }),
  resendVerification: (email) => axiosInstance.post('/auth/resend-verification', { email }),
  forgotPassword: (email) => axiosInstance.post('/auth/forgot-password', { email }),
  resetPassword: (userId, token, newPassword) =>
    axiosInstance.post('/auth/reset-password', { userId, token, newPassword }),
  changePassword: (currentPassword, newPassword) =>
    axiosInstance.post('/auth/change-password', { currentPassword, newPassword }),
}

export default authService
