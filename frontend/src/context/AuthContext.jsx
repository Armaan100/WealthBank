import { createContext, useContext, useEffect, useState } from 'react'
import authService from '../api/authService'
import { setAccessToken, setOnSessionExpired } from '../api/axiosInstance'

const AuthContext = createContext(null)

export const AuthProvider = ({ children }) => {
  const [user, setUser] = useState(null)
  // Starts true: we don't know yet whether a valid refresh-token cookie
  // exists until the /auth/refresh call below finishes. Rendering routes
  // before that would flash a "logged out" state even for a returning user.
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    // Lets the axios interceptor clear React state when a session truly
    // can't be salvaged (refresh itself failed) - see axiosInstance.js.
    setOnSessionExpired(() => setUser(null))

    // "On page reload the SPA calls /auth/refresh once to restore the
    // session from the cookie" - docs/02-architecture.md §7. The access
    // token lives only in memory, so it's gone after every reload; the
    // HttpOnly refresh cookie survives, and this is what turns it back
    // into a usable session.
    const restoreSession = async () => {
      try {
        const { data } = await authService.refresh()
        setAccessToken(data.accessToken)
        const me = await authService.me()
        setUser(me.data)
      } catch {
        // No valid cookie (never logged in, or it expired) - not an error,
        // just means the visitor is logged out. Nothing to show for it.
        setAccessToken(null)
        setUser(null)
      } finally {
        setLoading(false)
      }
    }

    restoreSession()
  }, [])

  const login = async (email, password) => {
    const { data } = await authService.login({ email, password })
    setAccessToken(data.accessToken)
    setUser(data.user)
    return data.user
  }

  const logout = async () => {
    try {
      await authService.logout()
    } finally {
      setAccessToken(null)
      setUser(null)
    }
  }

  // AUTH-09: after a successful change-password, the server returns a
  // fresh token pair whose must_change_password claim is already false -
  // this applies that new session without a second round trip or reload.
  const applySession = (data) => {
    setAccessToken(data.accessToken)
    setUser(data.user)
  }

  return (
    <AuthContext.Provider value={{ user, loading, login, logout, applySession }}>
      {children}
    </AuthContext.Provider>
  )
}

// Matches the IAP_OFFICIAL pattern: throws if used outside the provider,
// so a missing <AuthProvider> is caught immediately during development
// instead of silently returning undefined deep in some component tree.
export const useAuth = () => {
  const context = useContext(AuthContext)
  if (!context) {
    throw new Error('useAuth must be used within an AuthProvider')
  }
  return context
}
