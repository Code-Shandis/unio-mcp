import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { api, ApiError } from './client'
import { useAuth } from '../store/auth'

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

describe('api client', () => {
  beforeEach(() => useAuth.setState({ token: 'tok', tenantId: 't' }))
  afterEach(() => vi.restoreAllMocks())

  it('sends the bearer token', async () => {
    const f = vi.spyOn(globalThis, 'fetch').mockResolvedValue(json({ ok: 1 }))
    await api('/x')
    expect((f.mock.calls[0][1]!.headers as Headers).get('Authorization')).toBe('Bearer tok')
  })

  it('maps problem details with field errors and correlation id', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      json({ title: 'One or more validation errors occurred.', code: 'validation.failed', correlationId: 'abc', errors: { Name: ['Required'] } }, 400))
    const err = (await api("/x").catch((e: unknown) => e)) as ApiError
    expect(err).toBeInstanceOf(ApiError)
    expect(err.status).toBe(400)
    expect(err.fieldErrors.Name).toEqual(['Required'])
    expect(err.problem.correlationId).toBe('abc')
  })

  it('signs out on 401', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(null, { status: 401 }))
    await api('/x').catch(() => undefined)
    expect(useAuth.getState().token).toBeNull()
  })

  it('reports an unreachable API as status 0', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('network'))
    const err = (await api("/x").catch((e: unknown) => e)) as ApiError
    expect(err.status).toBe(0)
  })

  it('returns undefined for 204', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(null, { status: 204 }))
    expect(await api('/x', { method: 'DELETE' })).toBeUndefined()
  })
})
