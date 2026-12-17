import { Chip, Paper, Skeleton, Stack, Table, TableBody, TableCell, TableHead, TableRow, Typography } from '@mui/material'
import { HealthChip } from '../components/HealthChip'
import { PageHeader } from '../components/common'
import { runtimeHealthUrl, usePlaneHealth } from '../api/mcpServers'
import { useRuntimeServers, useRuntimeStatus } from '../api/runtime'

const stateColor = (s?: string) => (s === 'Healthy' ? 'success' : s === 'Degraded' ? 'warning' : 'error')

export function RuntimeOverviewPage() {
  const h = usePlaneHealth('runtime', runtimeHealthUrl)
  const status = useRuntimeStatus()
  const servers = useRuntimeServers()

  return (
    <>
      <PageHeader title="Runtime Overview" subtitle="Execute, process, orchestrate and deliver — the execution plane" />
      <Stack direction={{ xs: 'column', md: 'row' }} sx={{ gap: 2, mb: 2 }}>
        <Paper sx={{ p: 2.5, flex: 1 }}>
          <Stack direction="row" sx={{ alignItems: 'center', gap: 2 }}>
            <Typography variant="subtitle1">Runtime host</Typography>
            {h.isPending ? <Skeleton width={80} /> : <Chip size="small" variant="outlined" label={h.data?.state} color={stateColor(h.data?.state)} />}
          </Stack>
          <Typography variant="caption" color="text.secondary">
            The runtime keeps executing from its persisted configuration even if Control or this UI is offline. Degraded means its message broker is not connected.
          </Typography>
        </Paper>
        <Paper sx={{ p: 2.5, flex: 1 }}>
          <Typography variant="overline" color="text.secondary">Workers online</Typography>
          <Typography variant="h4" data-testid="workers-online">{status.data ? status.data.workersOnline : '—'}</Typography>
          <Typography variant="caption" color="text.secondary">
            {status.data ? `${status.data.workersTotal} ever registered · reported to Control over the message channel` : 'Reported to Control over the message channel'}
          </Typography>
        </Paper>
        <Paper sx={{ p: 2.5, flex: 1 }}>
          <Typography variant="overline" color="text.secondary">Configuration sync</Typography>
          <Typography variant="h4" data-testid="sync-summary">{status.data ? `${status.data.serversInSync}/${status.data.serversTotal}` : '—'}</Typography>
          <Typography variant="caption" color="text.secondary">{status.data ? `${status.data.serversPending} pending acknowledgement` : 'Servers acknowledged by the runtime'}</Typography>
        </Paper>
      </Stack>

      <Paper sx={{ p: 2.5 }}>
        <Typography variant="subtitle1" gutterBottom>Server configuration sync</Typography>
        {servers.isPending ? <Skeleton height={80} /> : servers.isError ? (
          <Typography color="error">Could not load runtime sync state.</Typography>
        ) : servers.data.length === 0 ? (
          <Typography variant="body2" color="text.secondary">No servers registered yet.</Typography>
        ) : (
          <Table size="small">
            <TableHead><TableRow><TableCell>Server</TableCell><TableCell>Environment</TableCell><TableCell align="right">Desired</TableCell><TableCell align="right">Runtime has</TableCell><TableCell>State</TableCell><TableCell>Health</TableCell></TableRow></TableHead>
            <TableBody>
              {servers.data.map((s) => (
                <TableRow key={s.serverId}>
                  <TableCell>{s.name}</TableCell>
                  <TableCell>{s.environment}</TableCell>
                  <TableCell align="right">v{s.desiredConfigVersion}</TableCell>
                  <TableCell align="right">{s.ackedConfigVersion == null ? '—' : `v${s.ackedConfigVersion}`}</TableCell>
                  <TableCell><Chip size="small" variant="outlined" color={s.syncState === 'InSync' ? 'success' : 'warning'} label={s.syncState === 'InSync' ? 'In sync' : 'Pending'} /></TableCell>
                  <TableCell><HealthChip server={s} /></TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </Paper>
    </>
  )
}
