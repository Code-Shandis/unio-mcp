import { Alert, Box, Chip, CircularProgress, Dialog, DialogContent, DialogTitle, List, ListItem, ListItemText, Stack, Tab, Tabs, Typography } from '@mui/material'
import { useState } from 'react'
import { useServerCatalog, type CatalogEntry } from '../api/runtime'
import { ErrorAlert } from './common'

function Entries({ items, empty }: { items: CatalogEntry[]; empty: string }) {
  if (items.length === 0) return <Typography color="text.secondary" sx={{ py: 2 }}>{empty}</Typography>
  return (
    <List dense disablePadding>
      {items.map((i) => (
        <ListItem key={i.name} divider disableGutters>
          <ListItemText primary={i.name} secondary={i.description} slotProps={{ primary: { sx: { fontFamily: 'monospace', wordBreak: 'break-all' } } }} />
        </ListItem>
      ))}
    </List>
  )
}

/** Tools, resources and prompts a server offers, as discovered by the runtime. Read-only: Control never contacts the server. */
export function ServerCatalogDialog({ serverId, serverName, onClose }: { serverId: string | null; serverName: string; onClose: () => void }) {
  const q = useServerCatalog(serverId)
  const [tab, setTab] = useState(0)
  const c = q.data

  return (
    <Dialog open={!!serverId} onClose={onClose} fullWidth maxWidth="sm" aria-labelledby="catalog-title">
      <DialogTitle id="catalog-title">Capabilities · {serverName}</DialogTitle>
      <DialogContent>
        {q.isLoading && <Box sx={{ display: 'flex', justifyContent: 'center', py: 4 }}><CircularProgress size={28} /></Box>}
        {q.isError && <ErrorAlert error={q.error} onRetry={() => q.refetch()} />}
        {c && !c.discovered && (
          <Alert severity="info">Nothing discovered yet. The runtime lists a server's tools, resources and prompts after its first successful probe.</Alert>
        )}
        {c?.discovered && (
          <>
            <Stack direction="row" sx={{ gap: 1, mb: 1, flexWrap: 'wrap' }}>
              {c.serverName && <Chip size="small" label={`${c.serverName}${c.serverVersion ? ` ${c.serverVersion}` : ''}`} />}
              {c.protocolVersion && <Chip size="small" variant="outlined" label={`Protocol ${c.protocolVersion}`} />}
              {c.stale && <Chip size="small" color="warning" label="Out of date" />}
            </Stack>
            {c.discoveredAt && <Typography variant="caption" color="text.secondary">Discovered {new Date(c.discoveredAt).toLocaleString()}</Typography>}
            <Tabs value={tab} onChange={(_, v: number) => setTab(v)} sx={{ mt: 1, borderBottom: 1, borderColor: 'divider' }}>
              <Tab label={`Tools (${c.tools.length})`} />
              <Tab label={`Resources (${c.resources.length})`} />
              <Tab label={`Prompts (${c.prompts.length})`} />
            </Tabs>
            <Box sx={{ pt: 1 }}>
              {tab === 0 && <Entries items={c.tools} empty="This server offers no tools." />}
              {tab === 1 && <Entries items={c.resources} empty="This server offers no resources." />}
              {tab === 2 && <Entries items={c.prompts} empty="This server offers no prompts." />}
            </Box>
          </>
        )}
      </DialogContent>
    </Dialog>
  )
}
