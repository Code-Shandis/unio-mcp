import { useQuery } from '@tanstack/react-query'
import { api } from './client'

/** What the Runtime plane has reported back to Control. Control never calls the runtime; this is pushed data. */
export interface RuntimeStatus {
  workersOnline: number
  workersTotal: number
  lastWorkerSeenAt: string | null
  serversTotal: number
  serversInSync: number
  serversPending: number
}

export interface RuntimeServerSync {
  serverId: string
  name: string
  environment: string
  desiredConfigVersion: number
  ackedConfigVersion: number | null
  ackedAt: string | null
  syncState: 'InSync' | 'Pending'
  /** Latest connectivity probe reported by the runtime. 'unknown' = never reported; 'stale' = runtime stopped reporting. */
  health: 'healthy' | 'unreachable' | 'timeout' | 'blocked' | 'unknown' | 'stale'
  healthError: string | null
  toolCount: number | null
  latencyMs: number | null
  healthCheckedAt: string | null
}

export const useRuntimeStatus = () =>
  useQuery({ queryKey: ['runtime', 'status'], queryFn: () => api<RuntimeStatus>('/api/v1/runtime/status'), refetchInterval: 10_000 })

export const useRuntimeServers = () =>
  useQuery({ queryKey: ['runtime', 'servers'], queryFn: () => api<RuntimeServerSync[]>('/api/v1/runtime/servers?limit=100'), refetchInterval: 10_000 })

/** Health by server id for lists elsewhere (registry). Failure degrades to no data rather than breaking the page. */
export const useRuntimeHealthById = () => {
  const q = useRuntimeServers()
  return { map: new Map((Array.isArray(q.data) ? q.data : []).map((s) => [s.serverId, s])), loaded: q.isSuccess }
}
