import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { z } from 'zod'
import { api } from './client'

export const environments = ['Development', 'Staging', 'Production'] as const
export const statuses = ['Registered', 'Connecting', 'Ready', 'Degraded', 'Unreachable', 'Disabled'] as const

export interface McpServer {
  id: string
  name: string
  description: string | null
  transport: 'StreamableHttp' | 'Stdio'
  hostingMode: 'Remote' | 'Supervised'
  environment: (typeof environments)[number]
  status: (typeof statuses)[number]
  group: string | null
  endpoint: string | null
  command: string | null
  tags: string[]
  canControlLifecycle: boolean
  createdAt: string
  updatedAt: string
}

export interface Paged<T> { items: T[]; page: number; pageSize: number; totalCount: number; totalPages: number }

export interface ServerQuery {
  search?: string
  environment?: string
  status?: string
  sort?: string
  page: number
  pageSize: number
}

// Mirrors server-side validation for fast feedback; the API remains the authority.
export const registerSchema = z.object({
  name: z.string().trim().min(1, 'Name is required').max(120, 'At most 120 characters'),
  description: z.string().max(2000).optional(),
  environment: z.enum(environments),
  transport: z.enum(['StreamableHttp', 'Stdio']),
  endpoint: z.string().trim().optional(),
  command: z.string().trim().max(500).optional(),
  /** One argument per line, so arguments containing spaces need no quoting. */
  args: z.string().optional(),
  /** A reference such as env:NAME or file:NAME — never the secret itself. */
  credentialSecretRef: z.string().trim().max(300).regex(/^((env|file):[A-Za-z0-9._-]{1,100})?$/, 'Use a reference such as env:NAME or file:NAME, not the secret value').optional(),
  tags: z.string().optional(),
}).superRefine((v, ctx) => {
  if (v.transport === 'StreamableHttp') {
    if (!v.endpoint || !/^https?:\/\/\S+$/i.test(v.endpoint)) ctx.addIssue({ code: 'custom', path: ['endpoint'], message: 'Enter a valid http(s) URL' })
  } else if (!v.command) {
    ctx.addIssue({ code: 'custom', path: ['command'], message: 'A command is required' })
  }
})
export type RegisterForm = z.infer<typeof registerSchema>

const qs = (q: ServerQuery) => {
  const p = new URLSearchParams()
  Object.entries(q).forEach(([k, v]) => { if (v !== undefined && v !== '') p.set(k, String(v)) })
  return p.toString()
}

export const keys = { all: ['mcp-servers'] as const, list: (q: ServerQuery) => ['mcp-servers', 'list', q] as const }

export function useMcpServers(q: ServerQuery) {
  return useQuery({
    queryKey: keys.list(q),
    queryFn: () => api<Paged<McpServer>>(`/api/v1/mcp-servers?${qs(q)}`),
    placeholderData: keepPreviousData,
  })
}

export function useRegisterServer() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (f: RegisterForm) => api<McpServer>('/api/v1/mcp-servers', {
      method: 'POST',
      body: JSON.stringify({
        name: f.name, description: f.description || null, transport: f.transport, environment: f.environment,
        endpoint: f.transport === 'StreamableHttp' ? f.endpoint : null,
        command: f.transport === 'Stdio' ? f.command : null,
        arguments: f.transport === 'Stdio' ? (f.args ?? '').split(/\r?\n/).map((a) => a.trim()).filter(Boolean) : null,
        credentialSecretRef: f.credentialSecretRef || null,
        tags: (f.tags ?? '').split(',').map((t) => t.trim()).filter(Boolean),
      }),
    }),
    onSuccess: () => qc.invalidateQueries({ queryKey: keys.all }),
  })
}

export function useToggleServer() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: ({ id, enable }: { id: string; enable: boolean }) =>
      api<McpServer>(`/api/v1/mcp-servers/${id}/${enable ? 'enable' : 'disable'}`, { method: 'POST' }),
    onSuccess: () => qc.invalidateQueries({ queryKey: keys.all }),
  })
}

export function useDeleteServer() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => api<void>(`/api/v1/mcp-servers/${id}`, { method: 'DELETE' }),
    onSuccess: () => qc.invalidateQueries({ queryKey: keys.all }),
  })
}

export function useServerCount(status?: string) {
  return useQuery({
    queryKey: ['mcp-servers', 'count', status ?? 'all'],
    queryFn: () => api<Paged<McpServer>>(`/api/v1/mcp-servers?${qs({ page: 1, pageSize: 1, status })}`).then((r) => r.totalCount),
  })
}

export type PlaneHealth = { state: 'Healthy' | 'Degraded' | 'Unhealthy' | 'Unreachable'; detail: string }

/** Readiness of a plane's host. Never throws: an unreachable plane is a legitimate, displayable state. */
export function usePlaneHealth(key: string, url: string) {
  return useQuery<PlaneHealth>({
    queryKey: ['health', key],
    refetchInterval: 15_000,
    queryFn: async () => {
      try {
        const res = await fetch(url)
        const text = (await res.text()).trim()
        if (res.ok) return { state: text === 'Degraded' ? 'Degraded' : 'Healthy', detail: text || 'Healthy' }
        return { state: res.status >= 500 && res.status !== 503 ? 'Unreachable' : 'Unhealthy', detail: text || String(res.status) }
      } catch {
        return { state: 'Unreachable', detail: 'No response' }
      }
    },
  })
}

export const controlHealthUrl = '/health/ready'
export const runtimeHealthUrl = '/plane/runtime/health/ready'

export function useReadiness() {
  return usePlaneHealth('control', controlHealthUrl)
}
