import { Alert, Box, Button, Paper, Stack, TextField, Typography } from '@mui/material'
import { useState } from 'react'
import { useAuth } from '../store/auth'

const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

// Development sign-in only (the backend exposes /dev/token in Development). Phase 2 replaces this with OIDC + PKCE.
export function LoginPage() {
  const signIn = useAuth((s) => s.signIn)
  const [tenant, setTenant] = useState<string>(() => crypto.randomUUID())
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function submit(e: React.FormEvent) {
    e.preventDefault()
    setError(null)
    if (!uuid.test(tenant)) { setError('Tenant ID must be a UUID.'); return }
    setBusy(true)
    try {
      const res = await fetch('/dev/token', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ tenantId: tenant }) })
      if (!res.ok) throw new Error(res.status === 404 ? 'Development sign-in is disabled on this server.' : 'Sign-in failed.')
      signIn((await res.json()).accessToken, tenant)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Cannot reach the API.')
    } finally { setBusy(false) }
  }

  return (
    <Box sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center', p: 2 }}>
      <Paper component="form" onSubmit={submit} sx={{ p: 4, width: 440, maxWidth: '100%' }}>
        <Stack spacing={2.5}>
          <Box>
            <Typography variant="h5">UNIO <Box component="span" sx={{ color: 'primary.main' }}>MCP</Box></Typography>
            <Typography variant="body2" color="text.secondary">One Platform. All Agents. Unified Control.</Typography>
          </Box>
          <Alert severity="info">Development sign-in. Enterprise SSO (OIDC) arrives in Phase 2.</Alert>
          {error && <Alert severity="error">{error}</Alert>}
          <TextField label="Tenant ID" value={tenant} onChange={(e) => setTenant(e.target.value)} helperText="Reuse an ID to see that tenant's data." fullWidth />
          <Button type="submit" variant="contained" size="large" disabled={busy}>{busy ? 'Signing in…' : 'Sign in'}</Button>
        </Stack>
      </Paper>
    </Box>
  )
}
