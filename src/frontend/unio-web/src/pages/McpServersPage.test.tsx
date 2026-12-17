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

  it('opens the capabilities of a server: tools, resources, prompts and the negotiated protocol', async () => {
    const catalog = { serverId: '11111111-1111-1111-1111-111111111111', discovered: true, stale: false, protocolVersion: '2025-06-18', serverName: 'demo', serverVersion: '1.2',
      tools: [{ name: 'echo', description: 'Echo back' }, { name: 'ping', description: null }], resources: [{ name: 'docs://readme', description: null }],
      prompts: [], discoveredAt: '2026-01-01T00:00:00Z' }
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (u) => String(u).endsWith('/catalog') ? new Response(JSON.stringify(catalog))
      : String(u).startsWith('/api/v1/runtime/servers') ? new Response(JSON.stringify([])) : page([server()]))
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Capabilities of docs-server' }))
    expect(await screen.findByText('Protocol 2025-06-18')).toBeInTheDocument()
    expect(screen.getByText('Tools (2)')).toBeInTheDocument()
    expect(screen.getByText('echo')).toBeInTheDocument()
    expect(screen.getByText('Echo back')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('tab', { name: 'Prompts (0)' }))
    expect(screen.getByText('This server offers no prompts.')).toBeInTheDocument()
  })

  it('says so when nothing has been discovered for a server yet', async () => {
    const none = { serverId: '11111111-1111-1111-1111-111111111111', discovered: false, stale: false, protocolVersion: null, serverName: null, serverVersion: null, tools: [], resources: [], prompts: [], discoveredAt: null }
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (u) => String(u).endsWith('/catalog') ? new Response(JSON.stringify(none))
      : String(u).startsWith('/api/v1/runtime/servers') ? new Response(JSON.stringify([])) : page([server()]))
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Capabilities of docs-server' }))
    expect(await screen.findByText(/Nothing discovered yet/)).toBeInTheDocument()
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

  it('refuses a pasted secret value in the credential field, and accepts a reference', async () => {
    const f = vi.spyOn(globalThis, 'fetch').mockImplementation(async (_u, init) =>
      (init as RequestInit | undefined)?.method === 'POST' ? new Response(JSON.stringify(server()), { status: 201 }) : page([]))
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Register server' }))
    await userEvent.type(screen.getByLabelText(/^Name/), 'gh')
    await userEvent.type(screen.getByLabelText(/^Endpoint URL/), 'https://mcp.example.com/mcp')
    await userEvent.type(screen.getByLabelText('Credential reference'), 'ghp_realLookingToken')
    await userEvent.click(screen.getByRole('button', { name: 'Register' }))
    expect(await screen.findByText(/not the secret value/)).toBeInTheDocument()
    expect(f.mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'POST')).toBe(false)

    await userEvent.clear(screen.getByLabelText('Credential reference'))
    await userEvent.type(screen.getByLabelText('Credential reference'), 'env:GITHUB_TOKEN')
    await userEvent.click(screen.getByRole('button', { name: 'Register' }))
    await waitFor(() => expect(f.mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'POST')).toBe(true))
    const body = JSON.parse(String((f.mock.calls.find(([, init]) => (init as RequestInit | undefined)?.method === 'POST')![1] as RequestInit).body))
    expect(body).toMatchObject({ transport: 'StreamableHttp', credentialSecretRef: 'env:GITHUB_TOKEN', command: null })
  })

  it('registers a STDIO server with a command and one argument per line', async () => {
    const f = vi.spyOn(globalThis, 'fetch').mockImplementation(async (_u, init) =>
      (init as RequestInit | undefined)?.method === 'POST' ? new Response(JSON.stringify(server({ transport: 'Stdio' })), { status: 201 }) : page([]))
    renderPage()
    await userEvent.click(await screen.findByRole('button', { name: 'Register server' }))
    await userEvent.type(screen.getByLabelText(/^Name/), 'local')
    await userEvent.click(screen.getByRole('combobox', { name: 'Transport' }))
    await userEvent.click(await screen.findByRole('option', { name: /STDIO/ }))
    expect(screen.queryByLabelText(/^Endpoint URL/)).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Register' }))
    expect(await screen.findByText('A command is required')).toBeInTheDocument()

    await userEvent.type(screen.getByLabelText(/^Command/), 'my-mcp')
    await userEvent.type(screen.getByLabelText('Arguments'), '--root\n/data dir')
    await userEvent.click(screen.getByRole('button', { name: 'Register' }))
    await waitFor(() => expect(f.mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'POST')).toBe(true))
    const body = JSON.parse(String((f.mock.calls.find(([, init]) => (init as RequestInit | undefined)?.method === 'POST')![1] as RequestInit).body))
    expect(body).toMatchObject({ transport: 'Stdio', command: 'my-mcp', arguments: ['--root', '/data dir'], endpoint: null })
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
