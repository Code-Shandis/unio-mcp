/// <reference types="vitest/config" />
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

const target = process.env.VITE_API_TARGET ?? 'http://localhost:8080'

export default defineConfig({
  plugins: [react()],
  server: { port: 5173, proxy: {
      '/api': target, '/dev': target, '/health': target,
      '/plane/runtime': { target: process.env.VITE_RUNTIME_TARGET ?? 'http://localhost:8081', rewrite: (p) => p.replace(/^\/plane\/runtime/, '') },
    } },
  test: { environment: 'jsdom', globals: true, setupFiles: ['./src/test/setup.ts'], exclude: ['e2e/**', 'node_modules/**'] },
})
