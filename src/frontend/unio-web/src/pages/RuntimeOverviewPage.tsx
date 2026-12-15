import { Chip, Paper, Skeleton, Stack, Typography } from '@mui/material'
import { PageHeader } from '../components/common'
import { runtimeHealthUrl, usePlaneHealth } from '../api/mcpServers'

export function RuntimeOverviewPage() {
  const h = usePlaneHealth('runtime', runtimeHealthUrl)
  return (
    <>
      <PageHeader title="Runtime Overview" subtitle="Execute, process, orchestrate and deliver — the execution plane" />
      <Paper sx={{ p: 2.5, mb: 2 }}>
        <Stack direction="row" sx={{ alignItems: 'center', gap: 2 }}>
          <Typography variant="subtitle1">Runtime host</Typography>
          {h.isPending ? <Skeleton width={80} /> : <Chip size="small" variant="outlined" label={h.data?.state} color={h.data?.state === 'Healthy' ? 'success' : h.data?.state === 'Degraded' ? 'warning' : 'error'} />}
        </Stack>
        <Typography variant="caption" color="text.secondary">
          The runtime keeps executing from its persisted configuration even if the Control plane or this UI is offline.
          Degraded means the message broker is not connected.
        </Typography>
      </Paper>
      <Paper sx={{ p: 2.5 }}>
        <Typography variant="subtitle1" gutterBottom>Implemented in the runtime</Typography>
        <Typography variant="body2" color="text.secondary">Signed, versioned configuration intake (idempotent, dead-lettered on failure). Connections, workers, executions and capacity screens arrive with the gateway and execution engines.</Typography>
      </Paper>
    </>
  )
}
