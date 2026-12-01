import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import path from 'path'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: { alias: { '@': path.resolve(import.meta.dirname, './src') } },
  server: {
    port: 3100, // HRCMS uses 3000
    proxy: { '/api': { target: process.env.IMS_API_URL ?? 'http://localhost:5080', changeOrigin: true } },
  },
})
