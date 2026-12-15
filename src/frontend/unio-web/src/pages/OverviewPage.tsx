import { Chip, Grid, Paper, Skeleton, Stack, Typography } from '@mui/material'
import { ErrorAlert, PageHeader } from '../components/common'
import { useReadiness, useServerCount } from '../api/mcpServers'

function Stat({ label, query, note }: { label: string; query: ReturnType<typeof useServerCount>; note?: string }) {
  return (
    <Paper sx={{ p: 2.5 }}>
      <Typography variant="overline" color="text.secondary">{label}</Typography>
      {query.isPending ? <Skeleton width={60} height={48} /> : query.isError ? <Typography color="error">—</Typography>
        : <Typography variant="h3" data-testid={`stat-${label}`}>{query.data}</Typography>}
      {note && <Typography variant="caption" color="text.secondary">{note}</Typography>}
    </Paper>
  )
}

export function ControlOverviewPage() {
  const total = useServerCount()
  const ready = useServerCount('Ready')
  const unreachable = useServerCount('Unreachable')
  const disabled = useServerCount('Disabled')
  const health = useReadiness()

  return (
    <>
      <PageHeader title="Control Overview" subtitle="Decide, configure, govern and manage — the state of your MCP estate" />
      {total.isError && <ErrorAlert error={total.error} onRetry={() => total.refetch()} />}
      <Grid container spacing={2} sx={{ mb: 3 }}>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}><Stat label="Registered servers" query={total} /></Grid>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}><Stat label="Ready" query={ready} note="Health probing starts in Phase 3" /></Grid>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}><Stat label="Unreachable" query={unreachable} /></Grid>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}><Stat label="Disabled" query={disabled} /></Grid>
      </Grid>
      <Paper sx={{ p: 2.5 }}>
        <Stack direction="row" sx={{ alignItems: "center", gap: 2 }}>
          <Typography variant="subtitle1">Control plane readiness</Typography>
          {health.isPending ? <Skeleton width={80} /> : (
            <Chip size="small" variant="outlined" label={health.data?.detail ?? 'Unreachable'}
              color={health.data?.state === 'Healthy' ? 'success' : health.data?.state === 'Degraded' ? 'warning' : 'error'} />
          )}
        </Stack>
        <Typography variant="caption" color="text.secondary">
          Agents, tools, executions and security alerts appear here as their modules are delivered (see checklist).
        </Typography>
      </Paper>
    </>
  )
}
