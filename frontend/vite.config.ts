import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// /api calls are forwarded to the ASP.NET backend, so the browser sees a single origin.
export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api': 'http://localhost:5169',
      '/swagger': 'http://localhost:5169',
    },
  },
})
