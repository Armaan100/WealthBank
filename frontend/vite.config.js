import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      // Forwards /api/* and /health/* to the real backend during local dev,
      // so the browser only ever sees ONE origin (http://localhost:5173) -
      // no CORS setup needed. This mirrors CloudFront's own path-based
      // routing in AWS exactly: /api/*, /hubs/* and /health/* all go to the
      // server, everything else (/*) is the static frontend
      // (see explain/02-aws-deployment-map.md, Phase 8).
      '/api': {
        target: 'http://localhost:5000',
        changeOrigin: true,
      },
      '/health': {
        target: 'http://localhost:5000',
        changeOrigin: true,
      },
      // NOTIF-03's SignalR hub - needs ws: true, the other two don't.
      '/hubs': {
        target: 'http://localhost:5000',
        changeOrigin: true,
        ws: true,
      },
    },
  },
})
