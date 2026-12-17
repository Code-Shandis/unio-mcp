import AddIcon from '@mui/icons-material/Add'
import ChecklistIcon from '@mui/icons-material/ChecklistOutlined'
import DeleteOutlineIcon from '@mui/icons-material/DeleteOutlineOutlined'
import PauseCircleOutlineIcon from '@mui/icons-material/PauseCircleOutlineOutlined'
import PlayCircleOutlineIcon from '@mui/icons-material/PlayCircleOutlineOutlined'
import { Box, Button, Chip, IconButton, MenuItem, Paper, Snackbar, Stack, TextField, Tooltip, Typography } from '@mui/material'
import { DataGrid, type GridColDef, type GridPaginationModel, type GridSortModel } from '@mui/x-data-grid'
import { useEffect, useMemo, useState } from 'react'
import { environments, statuses, useDeleteServer, useMcpServers, useToggleServer, type McpServer } from '../api/mcpServers'
import { useRuntimeHealthById } from '../api/runtime'
import { HealthChip } from '../components/HealthChip'
import { ServerCatalogDialog } from '../components/ServerCatalogDialog'
import { ConfirmDialog, ErrorAlert, PageHeader, StatusChip } from '../components/common'
import { RegisterServerDialog } from './RegisterServerDialog'

const sortField: Record<string, string> = { name: 'name', status: 'status', createdAt: 'created' }

export function McpServersPage() {
  const [search, setSearch] = useState('')
  const [debounced, setDebounced] = useState('')
  const [environment, setEnvironment] = useState('')
  const [status, setStatus] = useState('')
  const [paging, setPaging] = useState<GridPaginationModel>({ page: 0, pageSize: 25 })
  const [sort, setSort] = useState<GridSortModel>([{ field: 'name', sort: 'asc' }])
  const [registerOpen, setRegisterOpen] = useState(false)
  const [pendingDelete, setPendingDelete] = useState<McpServer | null>(null)
  const [catalogFor, setCatalogFor] = useState<McpServer | null>(null)
  const [toast, setToast] = useState<string | null>(null)

  useEffect(() => { const t = setTimeout(() => { setDebounced(search); setPaging((p) => ({ ...p, page: 0 })) }, 300); return () => clearTimeout(t) }, [search])

  const apiSort = sort[0] ? `${sort[0].sort === 'desc' ? '-' : ''}${sortField[sort[0].field] ?? 'name'}` : undefined
  const q = useMcpServers({ search: debounced, environment, status, sort: apiSort, page: paging.page + 1, pageSize: paging.pageSize })
  const { map: health } = useRuntimeHealthById()
  const toggle = useToggleServer()
  const del = useDeleteServer()

  const columns = useMemo<GridColDef<McpServer>[]>(() => [
    { field: 'name', headerName: 'Name', flex: 1.2, minWidth: 180 },
    { field: 'environment', headerName: 'Environment', width: 130, sortable: false },
    { field: 'status', headerName: 'Status', width: 130, renderCell: (p) => <StatusChip status={p.value as string} /> },
    { field: 'health', headerName: 'Runtime health', width: 140, sortable: false,
      renderCell: (p) => { const h = health.get(p.row.id); return h ? <HealthChip server={h} /> : <Typography variant="body2" color="text.secondary">—</Typography> } },
    { field: 'hostingMode', headerName: 'Hosting', width: 120, sortable: false,
      renderCell: (p) => <Tooltip title={p.value === 'Remote' ? 'Remote endpoint: observed only, cannot be started or stopped by UNIO' : 'Supervised by UNIO'}><span>{p.value}</span></Tooltip> },
    { field: 'endpoint', headerName: 'Endpoint', flex: 1.4, minWidth: 200, sortable: false },
    { field: 'tags', headerName: 'Tags', flex: 1, minWidth: 140, sortable: false,
      renderCell: (p) => <Stack direction="row" sx={{ gap: 0.5, alignItems: "center", height: "100%" }}>{(p.value as string[]).map((t) => <Chip key={t} size="small" label={t} />)}</Stack> },
    { field: 'createdAt', headerName: 'Created', width: 120, valueFormatter: (v: string) => new Date(v).toLocaleDateString() },
    { field: 'actions', headerName: '', width: 128, minWidth: 128, sortable: false, align: 'right',
      renderCell: (p) => {
        const disabled = p.row.status === 'Disabled'
        return (
          <>
            <Tooltip title="Capabilities (tools, resources, prompts)"><IconButton size="small" aria-label={`Capabilities of ${p.row.name}`} onClick={() => setCatalogFor(p.row)}><ChecklistIcon fontSize="small" /></IconButton></Tooltip>
            <Tooltip title={disabled ? 'Enable' : 'Disable'}>
              <IconButton size="small" aria-label={`${disabled ? 'Enable' : 'Disable'} ${p.row.name}`}
                onClick={() => toggle.mutate({ id: p.row.id, enable: disabled }, { onSuccess: () => setToast(`${p.row.name} ${disabled ? 'enabled' : 'disabled'}`) })}>
                {disabled ? <PlayCircleOutlineIcon fontSize="small" /> : <PauseCircleOutlineIcon fontSize="small" />}
              </IconButton>
            </Tooltip>
            <Tooltip title="Delete"><IconButton size="small" aria-label={`Delete ${p.row.name}`} onClick={() => setPendingDelete(p.row)}><DeleteOutlineIcon fontSize="small" /></IconButton></Tooltip>
          </>
        )
      } },
  ], [toggle, health])

  return (
    <>
      <PageHeader title="MCP Servers" subtitle="Register and govern the MCP servers your agents can use"
        actions={<Button variant="contained" startIcon={<AddIcon />} onClick={() => setRegisterOpen(true)}>Register server</Button>} />

      <Stack direction={{ xs: "column", md: "row" }} sx={{ gap: 2, mb: 2 }}>
        <TextField size="small" label="Search" value={search} onChange={(e) => setSearch(e.target.value)} sx={{ minWidth: 260 }} />
        <TextField size="small" select label="Environment" value={environment} sx={{ minWidth: 160 }}
          onChange={(e) => { setEnvironment(e.target.value); setPaging((p) => ({ ...p, page: 0 })) }}>
          <MenuItem value="">All</MenuItem>{environments.map((e) => <MenuItem key={e} value={e}>{e}</MenuItem>)}
        </TextField>
        <TextField size="small" select label="Status" value={status} sx={{ minWidth: 160 }}
          onChange={(e) => { setStatus(e.target.value); setPaging((p) => ({ ...p, page: 0 })) }}>
          <MenuItem value="">All</MenuItem>{statuses.map((s) => <MenuItem key={s} value={s}>{s}</MenuItem>)}
        </TextField>
      </Stack>

      {q.isError && <Box sx={{ mb: 2 }}><ErrorAlert error={q.error} onRetry={() => q.refetch()} /></Box>}
      {toggle.isError && <Box sx={{ mb: 2 }}><ErrorAlert error={toggle.error} /></Box>}

      {q.data && q.data.totalCount === 0 ? (
        <Paper sx={{ p: 6 }}>
          <Stack sx={{ alignItems: 'center', gap: 1 }}>
            <Typography>{debounced || environment || status ? 'No servers match your filters.' : 'No MCP servers registered yet.'}</Typography>
            {!(debounced || environment || status) && <Button onClick={() => setRegisterOpen(true)}>Register your first server</Button>}
          </Stack>
        </Paper>
      ) : (
        <Paper sx={{ height: 560 }}>
          <DataGrid rows={q.data?.items ?? []} columns={columns} loading={q.isFetching}
            rowCount={q.data?.totalCount ?? 0} paginationMode="server" sortingMode="server" disableColumnFilter
            paginationModel={paging} onPaginationModelChange={setPaging} pageSizeOptions={[10, 25, 50, 100]}
            sortModel={sort} onSortModelChange={setSort} disableRowSelectionOnClick />
        </Paper>
      )}

      <ServerCatalogDialog serverId={catalogFor?.id ?? null} serverName={catalogFor?.name ?? ''} onClose={() => setCatalogFor(null)} />
      <RegisterServerDialog open={registerOpen} onClose={() => setRegisterOpen(false)} />
      <ConfirmDialog open={!!pendingDelete} title="Delete MCP server?" destructive confirmLabel="Delete" busy={del.isPending}
        body={<>This removes <strong>{pendingDelete?.name}</strong> from the registry. Agents assigned to it will lose access.</>}
        onClose={() => setPendingDelete(null)}
        onConfirm={() => pendingDelete && del.mutate(pendingDelete.id, { onSuccess: () => { setToast(`${pendingDelete.name} deleted`); setPendingDelete(null) } })} />
      <Snackbar open={!!toast} autoHideDuration={4000} onClose={() => setToast(null)} message={toast} />
    </>
  )
}
