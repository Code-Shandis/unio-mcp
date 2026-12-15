import { Alert, Box, Button, Chip, Dialog, DialogActions, DialogContent, DialogContentText, DialogTitle, Stack, Typography } from '@mui/material'
import type { ReactNode } from 'react'
import { ApiError } from '../api/client'

const statusColor: Record<string, 'success' | 'warning' | 'error' | 'default' | 'info'> = {
  Ready: 'success', Registered: 'info', Connecting: 'info', Degraded: 'warning', Unreachable: 'error', Disabled: 'default',
}

export function StatusChip({ status }: { status: string }) {
  return <Chip size="small" label={status} color={statusColor[status] ?? 'default'} variant="outlined" />
}

export function PageHeader({ title, subtitle, actions }: { title: string; subtitle?: string; actions?: ReactNode }) {
  return (
    <Stack direction="row" sx={{ justifyContent: "space-between", alignItems: "flex-start", mb: 3, gap: 2 }}>
      <Box>
        <Typography variant="h5" component="h1">{title}</Typography>
        {subtitle && <Typography variant="body2" color="text.secondary">{subtitle}</Typography>}
      </Box>
      {actions}
    </Stack>
  )
}

export function ErrorAlert({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  const e = error instanceof ApiError ? error : null
  return (
    <Alert severity="error" action={onRetry && <Button color="inherit" size="small" onClick={onRetry}>Retry</Button>}>
      {e ? e.message : 'Something went wrong.'}
      {e?.problem.correlationId && <Typography variant="caption" sx={{ display: "block" }}>Reference: {e.problem.correlationId}</Typography>}
    </Alert>
  )
}

export function ConfirmDialog(props: {
  open: boolean; title: string; body: ReactNode; confirmLabel: string; destructive?: boolean; busy?: boolean
  onConfirm: () => void; onClose: () => void
}) {
  return (
    <Dialog open={props.open} onClose={props.onClose} maxWidth="xs" fullWidth>
      <DialogTitle>{props.title}</DialogTitle>
      <DialogContent><DialogContentText component="div">{props.body}</DialogContentText></DialogContent>
      <DialogActions>
        <Button onClick={props.onClose} disabled={props.busy}>Cancel</Button>
        <Button onClick={props.onConfirm} disabled={props.busy} color={props.destructive ? 'error' : 'primary'} variant="contained">
          {props.confirmLabel}
        </Button>
      </DialogActions>
    </Dialog>
  )
}
