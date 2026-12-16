import * as signalR from '@microsoft/signalr'
import { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react'
import { getAccessToken } from '../api/axiosInstance'
import notificationsService from '../api/notificationsService'
import { useAuth } from './AuthContext'

const NotificationsContext = createContext(null)

// NOTIF-01/03: the bell icon's data, kept in one place so both the Navbar's
// badge and its dropdown read the same live list instead of each polling
// separately. Connects to the SignalR hub only once a user is actually
// logged in - there's nothing to push to a logged-out visitor.
export const NotificationsProvider = ({ children }) => {
  const { user } = useAuth()
  const [notifications, setNotifications] = useState([])
  const [unreadCount, setUnreadCount] = useState(0)
  const connectionRef = useRef(null)

  useEffect(() => {
    if (!user) {
      setNotifications([])
      setUnreadCount(0)
      connectionRef.current?.stop()
      connectionRef.current = null
      return
    }

    let active = true

    const load = async () => {
      const [list, count] = await Promise.all([
        notificationsService.getMyNotifications(),
        notificationsService.getUnreadCount(),
      ])
      if (active) {
        setNotifications(list.data)
        setUnreadCount(count.data.count)
      }
    }
    load()

    // See src/api/axiosInstance.js: VITE_API_URL makes this absolute
    // cross-origin, same reasoning as the relative "/api" baseURL there.
    const hubUrl = `${import.meta.env.VITE_API_URL ?? ''}/hubs/notifications`
    const connection = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl, { accessTokenFactory: () => getAccessToken() })
      .withAutomaticReconnect()
      .build()

    connection.on('notification', (notification) => {
      setNotifications((prev) => [notification, ...prev])
      setUnreadCount((prev) => prev + 1)
    })

    connection.start().catch(() => {
      // Real-time push is a convenience (NOTIF-03) - the notification rows
      // themselves (already fetched above) are the source of truth, so a
      // failed/blocked WebSocket connection is never treated as fatal here.
    })
    connectionRef.current = connection

    return () => {
      active = false
      connection.stop()
    }
  }, [user])

  const markAsRead = useCallback(async (notificationId) => {
    await notificationsService.markAsRead(notificationId)
    setNotifications((prev) => prev.map((n) => (n.id === notificationId ? { ...n, isRead: true } : n)))
    setUnreadCount((prev) => Math.max(0, prev - 1))
  }, [])

  const markAllAsRead = useCallback(async () => {
    await notificationsService.markAllAsRead()
    setNotifications((prev) => prev.map((n) => ({ ...n, isRead: true })))
    setUnreadCount(0)
  }, [])

  return (
    <NotificationsContext.Provider value={{ notifications, unreadCount, markAsRead, markAllAsRead }}>
      {children}
    </NotificationsContext.Provider>
  )
}

export const useNotifications = () => {
  const context = useContext(NotificationsContext)
  if (!context) {
    throw new Error('useNotifications must be used within a NotificationsProvider')
  }
  return context
}
