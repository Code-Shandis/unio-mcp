import { Chip, Tooltip } from '@mui/material'
import type { RuntimeServerSync } from '../api/runtime'

const view: Record<RuntimeServerSync['health'], { label: string; color: 'success' | 'error' | 'warning' | 'default' }> = {
  healthy: { label: 'Healthy', color: 'success' },
  unreachable: { label: 'Unreachable', color: 'error' },
  timeout: { label: 'Timed out', color: 'error' },
  blocked: { label: 'Blocked', color: 'warning' },
  unauthorized: { label: 'Unauthorized', color: 'error' },
  credential_error: { label: 'Credential missing', color: 'warning' },
  stale: { label: 'Stale', color: 'warning' },
  unknown: { label: 'Not probed', color: 'default' },
}

const hint = (s: RuntimeServerSync) => {
  switch (s.health) {
    case 'healthy': return `${s.toolCount ?? 0} tools · ${s.latencyMs ?? 0} ms`
    case 'unauthorized': return s.healthError ?? 'The server rejected the credentials'
    case 'credential_error': return s.healthError ?? 'The runtime could not resolve the credential reference'
    case 'blocked': return s.healthError ?? 'Blocked by the runtime network policy'
    case 'stale': return 'The runtime has stopped reporting health for this server'
    case 'unknown': return 'The runtime has not reported a probe for this server yet'
    default: return s.healthError ?? 'Probe failed'
  }
}

/** Connectivity as observed by the runtime plane (pushed to Control; Control never probes servers itself). */
export function HealthChip({ server }: { server: RuntimeServerSync }) {
  const v = view[server.health] ?? view.unknown
  return <Tooltip title={hint(server)}><Chip size="small" variant="outlined" color={v.color} label={v.label} /></Tooltip>
}
