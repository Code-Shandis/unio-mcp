import { Box, Chip, Grid, Paper, Skeleton, Stack, Typography } from '@mui/material'
import { Link as RouterLink } from 'react-router'
import { controlHealthUrl, runtimeHealthUrl, useServerCount, usePlaneHealth, type PlaneHealth } from '../api/mcpServers'
import { PageHeader } from '../components/common'
import { useRuntimeStatus } from '../api/runtime'

const color = (s?: PlaneHealth['state']) => (s === 'Healthy' ? 'success' : s === 'Degraded' ? 'warning' : s ? 'error' : 'default')
const rank: Record<PlaneHealth['state'], number> = { Healthy: 0, Degraded: 1, Unhealthy: 2, Unreachable: 3 }

function PlaneCard(props: { to: string; title: string; tagline: string; health?: PlaneHealth; loading: boolean; children?: React.ReactNode }) {
  return (
    <Paper component={RouterLink} to={props.to} sx={{ p: 2.5, display: 'block', textDecoration: 'none', color: 'inherit', height: '100%', '&:hover': { borderColor: 'primary.main' } }}>
      <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mb: 0.5 }}>
        <Typography variant="overline" color="text.secondary" sx={{ letterSpacing: 1 }}>{props.title}</Typography>
        {props.loading ? <Skeleton width={70} /> : props.health
          ? <Chip size="small" variant="outlined" color={color(props.health.state)} label={props.health.state} />
          : <Chip size="small" variant="outlined" label="No data source" />}
      </Stack>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 1.5 }}>{props.tagline}</Typography>
      {props.children}
    </Paper>
  )
}

export function UnifiedOverviewPage() {
  const control = usePlaneHealth('control', controlHealthUrl)
  const runtime = usePlaneHealth('runtime', runtimeHealthUrl)
  const servers = useServerCount()
  const rt = useRuntimeStatus()

  // Overall = worst of the planes that actually report. The Observability plane has no data source in the UI yet, so it is
  // shown as such instead of being counted as healthy.
  const known = [control.data, runtime.data].filter((h): h is PlaneHealth => !!h)
  const overall = known.length ? known.reduce((w, h) => (rank[h.state] > rank[w.state] ? h : w)) : undefined

  return (
    <>
      <PageHeader title="Unified Overview" subtitle="Operational state of all three planes — select a plane to drill down"
        actions={overall && <Chip color={color(overall.state)} label={`Platform: ${overall.state}`} data-testid="overall-health" />} />
      <Grid container spacing={2}>
        <Grid size={{ xs: 12, md: 4 }}>
          <PlaneCard to="/control" title="UNIO CONTROL" tagline="Decide · configure · govern · manage" health={control.data} loading={control.isPending}>
            <Typography variant="h4" data-testid="control-servers">{servers.data ?? '—'}</Typography>
            <Typography variant="caption" color="text.secondary">registered MCP servers</Typography>
          </PlaneCard>
        </Grid>
        <Grid size={{ xs: 12, md: 4 }}>
          <PlaneCard to="/runtime" title="UNIO RUNTIME" tagline="Execute · process · orchestrate · deliver" health={runtime.data} loading={runtime.isPending}>
            {rt.data && <Typography variant="h4" data-testid="runtime-workers">{rt.data.workersOnline}</Typography>}
            {rt.data && <Typography variant="caption" color="text.secondary" component="div" sx={{ mb: 1 }}>workers online · {rt.data.serversInSync}/{rt.data.serversTotal} servers in sync</Typography>}
            <Typography variant="caption" color="text.secondary">
              {runtime.data?.state === 'Degraded' ? 'Broker not connected — running on persisted configuration.' : runtime.data?.state === 'Unreachable' ? 'Runtime host not reachable.' : 'Receives configuration from Control over a signed, durable channel.'}
            </Typography>
          </PlaneCard>
        </Grid>
        <Grid size={{ xs: 12, md: 4 }}>
          <PlaneCard to="/observability/health" title="UNIO OBSERVABILITY" tagline="Monitor · analyse · detect · report" loading={false}>
            <Typography variant="caption" color="text.secondary">Metrics, logs and traces are collected (Prometheus/Loki/Tempo) but not yet surfaced here.</Typography>
          </PlaneCard>
        </Grid>
      </Grid>
      <Box sx={{ mt: 3 }}><Typography variant="caption" color="text.secondary">Only measured values are shown. Counts for executions, workers and alerts appear when those subsystems exist (see docs/CHECKLIST.md).</Typography></Box>
    </>
  )
}
