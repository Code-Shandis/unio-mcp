import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { useAuth } from '../store/auth'
import { RuntimeOverviewPage } from './RuntimeOverviewPage'

const json = (b: unknown) => new Response(JSON.stringify(b), { headers: { 'content-type': 'application/json' } })
function mockFetch(h: Record<string, () => Response>) {
  return vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
    const url = String(input)
    const k = Object.keys(h).find((x) => url.startsWith(x))
    if (!k) throw new TypeError('network')
    return h[k]()
  })
}
const renderPage = () => render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><RuntimeOverviewPage /></QueryClientProvider>)

describe('RuntimeOverviewPage', () => {
  beforeEach(() => useAuth.setState({ token: 't', tenantId: 'x' }))
  afterEach(() => vi.restoreAllMocks())

  it('shows workers, sync summary and per-server state reported by the runtime', async () => {
    mockFetch({
      '/plane/runtime/health/ready': () => new Response('Healthy'),
      '/api/v1/runtime/status': () => json({ workersOnline: 2, workersTotal: 3, lastWorkerSeenAt: null, serversTotal: 4, serversInSync: 3, serversPending: 1 }),
      '/api/v1/runtime/servers': () => json([
        { serverId: 'a', name: 'github-tools', environment: 'Production', desiredConfigVersion: 2, ackedConfigVersion: 2, ackedAt: null, syncState: 'InSync', health: 'healthy', healthError: null, toolCount: 4, latencyMs: 20, healthCheckedAt: null },
        { serverId: 'b', name: 'jira', environment: 'Development', desiredConfigVersion: 3, ackedConfigVersion: null, ackedAt: null, syncState: 'Pending', health: 'unknown', healthError: null, toolCount: null, latencyMs: null, healthCheckedAt: null },
      ]),
    })
    renderPage()
    await waitFor(() => expect(screen.getByTestId('workers-online')).toHaveTextContent('2'))
    await waitFor(() => expect(screen.getByTestId('sync-summary')).toHaveTextContent('3/4'))
    expect(await screen.findByText('github-tools')).toBeInTheDocument()
    expect(screen.getByText('In sync')).toBeInTheDocument()
    expect(screen.getByText('Pending')).toBeInTheDocument()
    expect(within(screen.getByText('github-tools').closest('tr')!).getByText('Healthy')).toBeInTheDocument()
    expect(screen.getByText('Not probed')).toBeInTheDocument()   // no report yet is shown as such, never as healthy
    expect(screen.getByText('—', { selector: 'td' })).toBeInTheDocument()   // never-acknowledged server shows no version, not a made-up one
  })

  it('says so when sync state cannot be loaded instead of showing zeros', async () => {
    mockFetch({ '/plane/runtime/health/ready': () => new Response('Healthy') })
    renderPage()
    expect(await screen.findByText('Could not load runtime sync state.')).toBeInTheDocument()
    expect(screen.getByTestId('workers-online')).toHaveTextContent('—')
  })

  it('shows an empty state when no servers are registered', async () => {
    mockFetch({
      '/plane/runtime/health/ready': () => new Response('Healthy'),
      '/api/v1/runtime/status': () => json({ workersOnline: 0, workersTotal: 0, lastWorkerSeenAt: null, serversTotal: 0, serversInSync: 0, serversPending: 0 }),
      '/api/v1/runtime/servers': () => json([]),
    })
    renderPage()
    expect(await screen.findByText('No servers registered yet.')).toBeInTheDocument()
  })
})
