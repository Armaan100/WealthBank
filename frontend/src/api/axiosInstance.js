import axios from 'axios'

// baseURL: '/api' (relative) when the frontend and API share one origin -
// that was the CloudFront design (see explain/02-aws-deployment-map.md,
// Phase 8) and still works for local dev (Vite's dev proxy below).
//
// VITE_API_URL overrides it with a full origin, e.g.
// "https://api.gogoiarmaan.dev", for the current Cloudflare Pages + separate
// API-domain setup (see explain/04-cloudflare-pivot.md, Pages section) -
// frontend and API are on different hostnames there, so a relative path
// would resolve against the WRONG origin. Cross-origin means real CORS on
// the backend and SameSite=None on the refresh cookie instead of Strict.
const apiOrigin = import.meta.env.VITE_API_URL ?? ''
const axiosInstance = axios.create({
  baseURL: `${apiOrigin}/api`,
  withCredentials: true, // sends the HttpOnly refresh-token cookie
})

// --- In-memory access token -------------------------------------------------
// The access token lives ONLY here, in a plain JS variable - never in
// localStorage/sessionStorage. That's the whole point of the "access token
// in memory, refresh token in an HttpOnly cookie" design (see
// docs/02-architecture.md §7): localStorage is readable by any script on
// the page, so an XSS bug would hand an attacker the token directly. A
// plain variable disappears the moment the tab closes or reloads - which is
// exactly why AuthContext calls /auth/refresh once on app start, to get a
// fresh one back from the still-valid HttpOnly cookie.
let accessToken = null

export const getAccessToken = () => accessToken
export const setAccessToken = (token) => {
  accessToken = token
}

// Lets AuthContext react when a session can no longer be salvaged (the
// interceptor below tried /auth/refresh and even THAT failed) - e.g. to
// clear the logged-in user from state so the UI reflects reality. Avoids a
// circular import between this file and AuthContext.
let onSessionExpired = () => {}
export const setOnSessionExpired = (handler) => {
  onSessionExpired = handler
}

axiosInstance.interceptors.request.use((config) => {
  if (accessToken) {
    config.headers.Authorization = `Bearer ${accessToken}`
  }
  return config
})

// Transparent refresh-and-retry: if a request fails with 401 (access token
// expired - they only last 15 minutes), silently call /auth/refresh and
// retry the ORIGINAL request once with the new token. The calling page
// never sees the 401 at all in the common case - this is what makes a
// 15-minute access token practical instead of annoying.
axiosInstance.interceptors.response.use(
  (response) => response,
  async (error) => {
    const { config, response } = error
    const isAuthEndpoint =
      config?.url?.includes('/auth/login') || config?.url?.includes('/auth/refresh')

    if (response?.status !== 401 || isAuthEndpoint || config._retried) {
      return Promise.reject(error)
    }

    config._retried = true // guarantees at most one retry - never an infinite loop

    try {
      const refreshResponse = await axiosInstance.post('/auth/refresh')
      setAccessToken(refreshResponse.data.accessToken)
      config.headers.Authorization = `Bearer ${refreshResponse.data.accessToken}`
      return axiosInstance(config)
    } catch (refreshError) {
      setAccessToken(null)
      onSessionExpired()
      return Promise.reject(refreshError)
    }
  },
)

export default axiosInstance
