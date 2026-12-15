import type { ReactElement } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { CssBaseline, ThemeProvider } from '@mui/material'
import { BrowserRouter, Navigate, Route, Routes } from 'react-router'
import { ApiError } from './api/client'
import { AppShell } from './components/AppShell'
import { nav } from './navigation'
import { LoginPage } from './pages/LoginPage'
import { McpServersPage } from './pages/McpServersPage'
import { ControlOverviewPage } from './pages/OverviewPage'
import { RuntimeOverviewPage } from './pages/RuntimeOverviewPage'
import { UnifiedOverviewPage } from './pages/UnifiedOverviewPage'
import { PlannedPage } from './pages/PlannedPage'
import { useAuth } from './store/auth'
import { theme } from './theme'

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 10_000,
      // Never retry client errors (4xx); retry transient/network failures twice.
      retry: (n, e) => !(e instanceof ApiError && e.status >= 400 && e.status < 500) && n < 2,
    },
  },
})

const implemented: Record<string, ReactElement> = {
  '/': <UnifiedOverviewPage />,
  '/control': <ControlOverviewPage />,
  '/control/mcp-registry': <McpServersPage />,
  '/runtime': <RuntimeOverviewPage />,
}

export default function App() {
  const token = useAuth((s) => s.token)
  return (
    <ThemeProvider theme={theme}>
      <CssBaseline />
      <QueryClientProvider client={queryClient}>
        <BrowserRouter>
          {!token ? <LoginPage /> : (
            <Routes>
              <Route element={<AppShell />}>
                {nav.map((n) => <Route key={n.path} index={n.path === '/'} path={n.path === '/' ? undefined : n.path}
                  element={implemented[n.path] ?? <PlannedPage title={n.label} phase={n.phase} />} />)}
                <Route path="*" element={<Navigate to="/" replace />} />
              </Route>
            </Routes>
          )}
        </BrowserRouter>
      </QueryClientProvider>
    </ThemeProvider>
  )
}
