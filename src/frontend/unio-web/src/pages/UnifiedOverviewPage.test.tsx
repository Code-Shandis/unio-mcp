import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { nav, planeTitle } from '../navigation'
import { useAuth } from '../store/auth'
import { UnifiedOverviewPage } from './UnifiedOverviewPage'

function mockFetch(handlers: Record<string, () => Response | Promise<Response>>) {
  return vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
    const url = String(input)
    const key = Object.keys(handlers).find((k) => url.startsWith(k))
    if (!key) throw new TypeError('network')
    return handlers[key]()
  })
}
const servers = () => new Response(JSON.stringify({ items: [], page: 1, pageSize: 1, totalCount: 7, totalPages: 7 }))

function renderOverview() {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<QueryClientProvider client={qc}><MemoryRouter><UnifiedOverviewPage /></MemoryRouter></QueryClientProvider>)
}

describe('navigation', () => {
  it('exposes the three planes with the specified entries', () => {
    const by = (p: string) => nav.filter((n) => n.plane === p).map((n) => n.label)
    expect(by('control')).toEqual(['Overview', 'MCP Registry', 'Agent Registry', 'Tool Registry', 'Workflow Definitions', 'Governance', 'Organisations', 'Access Management', 'Runtime Administration'])
    expect(by('runtime')).toEqual(['Runtime Overview', 'MCP Connections', 'Active Workers', 'Agent Executions', 'Tool Executions', 'Workflow Executions', 'Execution Queue', 'Runtime Capacity'])
    expect(by('observability')).toEqual(['System Health', 'Metrics Explorer', 'Distributed Traces', 'Centralised Logs', 'Alerts', 'Performance Analytics', 'Infrastructure Monitoring', 'Execution Analytics'])
    expect(planeTitle.control).toBe('UNIO CONTROL')
  })
  it('has unique routes', () => expect(new Set(nav.map((n) => n.path)).size).toBe(nav.length))
})

describe('UnifiedOverviewPage', () => {
  beforeEach(() => useAuth.setState({ token: 't', tenantId: 'x' }))
  afterEach(() => vi.restoreAllMocks())

  it('shows the worst plane health as the platform state', async () => {
    mockFetch({
      '/health/ready': () => new Response('Healthy'),
      '/plane/runtime/health/ready': () => new Response('Degraded'),
      '/api/v1/mcp-servers': servers,
    })
    renderOverview()
    expect(await screen.findByTestId('overall-health')).toHaveTextContent('Platform: Degraded')
    expect(screen.getByTestId('control-servers')).toHaveTextContent('7')
  })

  it('reports an unreachable runtime instead of hiding it', async () => {
    mockFetch({ '/health/ready': () => new Response('Healthy'), '/api/v1/mcp-servers': servers })   // runtime URL => network error
    renderOverview()
    expect(await screen.findByTestId('overall-health')).toHaveTextContent('Platform: Unreachable')
    expect(await screen.findByText('Runtime host not reachable.')).toBeInTheDocument()
  })

  it('never claims observability health without a data source', async () => {
    mockFetch({ '/health/ready': () => new Response('Healthy'), '/plane/runtime/health/ready': () => new Response('Healthy'), '/api/v1/mcp-servers': servers })
    renderOverview()
    expect(await screen.findByText('No data source')).toBeInTheDocument()
  })
})
