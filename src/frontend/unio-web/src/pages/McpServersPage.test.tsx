import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { McpServersPage } from './McpServersPage'
import { useAuth } from '../store/auth'

const server = (over = {}) => ({
  id: '11111111-1111-1111-1111-111111111111', name: 'docs-server', description: null, transport: 'StreamableHttp', hostingMode: 'Remote',
  environment: 'Development', status: 'Registered', group: null, endpoint: 'https://8.8.8.8/mcp', command: null, tags: ['ai'],
  canControlLifecycle: false, createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z', ...over,
})
const page = (items: unknown[]) => new Response(JSON.stringify({ items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 }), { status: 200 })

function renderPage() {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<QueryClientProvider client={qc}><McpServersPage /></QueryClientProvider>)
}

describe('McpServersPage', () => {
  beforeEach(() => useAuth.setState({ token: 't', tenantId: 'x' }))
  afterEach(() => vi.restoreAllMocks())

  it('renders servers returned by the API', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(page([server()]))
    renderPage()
    expect(await screen.findByText('docs-server')).toBeInTheDocument()
    expect(screen.getByText('Registered')).toBeInTheDocument()
  })

  it('shows the health the runtime reported next to each server, and still renders when health is unavailable', async () => {
    const id = '11111111-1111-1111-1111-111111111111'
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (u) => String(u).startsWith('/api/v1/runtime/servers')
      ? new Response(JSON.stringify([{ serverId: id, name: 'docs-server', environment: 'Development', desiredConfigVersion: 1, ackedConfigVersion: 1, ackedAt: null, syncState: 'InSync', health: 'unreachable', healthError: 'refused', toolCount: 0, latencyMs: 3, healthCheckedAt: null }]))
      : page([server()]))
    renderPage()
    expect(await screen.findByText('Unreachable')).toBeInTheDocument()
  })

  it('renders the registry when the runtime health request fails', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (u) => String(u).startsWith('/api/v1/runtime/servers') ? new Response(null, { status: 500 }) : page([server()]))
    renderPage()
    expect(await screen.findByText('docs-server')).toBeInTheDocument()
  })

  it('shows an empty state with a call to action', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(page([]))
    renderPage()
    expect(await screen.findByText('No MCP servers registered yet.')).toBeInTheDocument()
  })

  it('shows an error with retry when the API fails', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify({ title: 'An unexpected error occurred.', correlationId: 'ref-1' }), { status: 500 }))
    renderPage()
    expect(await screen.findByText(/unexpected error/i)).toBeInTheDocument()
    expect(screen.getByText(/ref-1/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument()
  })

  it('validates the register form client-side before calling the API', async () => {
    const f = vi.spyOn(globalThis, 'fetch').mockResolvedValue(page([]))
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Register server' }))
    await userEvent.click(screen.getByRole('button', { name: 'Register' }))
    expect(await screen.findByText('Name is required')).toBeInTheDocument()
    expect(f.mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'POST')).toBe(false)
  })

  it('asks for confirmation before deleting', async () => {
    const f = vi.spyOn(globalThis, 'fetch').mockImplementation(async (_u, init) =>
      (init as RequestInit | undefined)?.method === 'DELETE' ? new Response(null, { status: 204 }) : page([server()]))
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Delete docs-server' }))
    expect(screen.getByText('Delete MCP server?')).toBeInTheDocument()
    expect(f.mock.calls.some(([, i]) => (i as RequestInit | undefined)?.method === 'DELETE')).toBe(false)
    await userEvent.click(screen.getByRole('button', { name: 'Delete' }))
    await waitFor(() => expect(f.mock.calls.some(([, i]) => (i as RequestInit | undefined)?.method === 'DELETE')).toBe(true))
  })
})
