import { zodResolver } from '@hookform/resolvers/zod'
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, MenuItem, Stack, TextField } from '@mui/material'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { ApiError } from '../api/client'
import { environments, registerSchema, useRegisterServer, type RegisterForm } from '../api/mcpServers'

export function RegisterServerDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const register = useRegisterServer()
  const { control, register: field, handleSubmit, reset, setError, formState: { errors } } = useForm<RegisterForm>({
    resolver: zodResolver(registerSchema),
    defaultValues: { name: '', description: '', environment: 'Development', transport: 'StreamableHttp', endpoint: '', command: '', args: '', credentialSecretRef: '', tags: '' },
  })
  const transport = useWatch({ control, name: 'transport' })

  const close = () => { reset(); register.reset(); onClose() }

  const onSubmit = handleSubmit((values) =>
    register.mutate(values, {
      onSuccess: close,
      onError: (e) => {
        if (e instanceof ApiError) {
          // Map server-side field errors (property names are PascalCase from FluentValidation) back onto the form.
          for (const [k, msgs] of Object.entries(e.fieldErrors)) {
            const name = (k.charAt(0).toLowerCase() + k.slice(1)) as keyof RegisterForm
            if (name in values) setError(name, { message: msgs[0] })
          }
        }
      },
    }))

  const apiError = register.error instanceof ApiError ? register.error : null

  return (
    <Dialog open={open} onClose={close} fullWidth maxWidth="sm">
      <form noValidate onSubmit={onSubmit}>
      <DialogTitle>Register MCP server</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          {apiError && Object.keys(apiError.fieldErrors).length === 0 && (
            <Alert severity="error">{apiError.message}{apiError.problem.correlationId && ` (ref ${apiError.problem.correlationId})`}</Alert>
          )}
          <TextField label="Name" required autoFocus {...field('name')} error={!!errors.name} helperText={errors.name?.message} />
          <Controller name="transport" control={control} render={({ field: f }) => (
            <TextField select label="Transport" {...f}>
              <MenuItem value="StreamableHttp">Streamable HTTP (remote endpoint)</MenuItem>
              <MenuItem value="Stdio">STDIO (local process)</MenuItem>
            </TextField>
          )} />
          {transport === 'StreamableHttp' ? (
            <TextField label="Endpoint URL" required placeholder="https://mcp.example.com/mcp" {...field('endpoint')}
              error={!!errors.endpoint} helperText={errors.endpoint?.message ?? 'Streamable HTTP endpoint. Private and metadata addresses are blocked.'} />
          ) : (
            <>
              <TextField label="Command" required placeholder="my-mcp-server" {...field('command')}
                error={!!errors.command} helperText={errors.command?.message ?? 'Must be on the runtime\'s allowlist; STDIO is disabled on the runtime by default.'} />
              <TextField label="Arguments" multiline minRows={2} placeholder="one argument per line" {...field('args')} />
            </>
          )}
          <TextField label="Credential reference" placeholder="env:MY_TOKEN" {...field('credentialSecretRef')}
            error={!!errors.credentialSecretRef} helperText={errors.credentialSecretRef?.message ?? 'Optional. Names a secret held by the runtime; the secret value is never entered or stored here.'} />
          <Controller name="environment" control={control} render={({ field: f }) => (
            <TextField select label="Environment" {...f}>{environments.map((e) => <MenuItem key={e} value={e}>{e}</MenuItem>)}</TextField>
          )} />
          <TextField label="Description" multiline minRows={2} {...field('description')} error={!!errors.description} helperText={errors.description?.message} />
          <TextField label="Tags" placeholder="comma, separated" {...field('tags')} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={close} disabled={register.isPending}>Cancel</Button>
        <Button type="submit" variant="contained" disabled={register.isPending}>{register.isPending ? 'Registering…' : 'Register'}</Button>
      </DialogActions>
      </form>
    </Dialog>
  )
}
