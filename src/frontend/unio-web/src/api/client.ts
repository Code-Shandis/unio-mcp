import { useAuth } from '../store/auth'

export interface ProblemDetails {
  type?: string
  title: string
  status: number
  code?: string
  correlationId?: string
  errors?: Record<string, string[]>
}

export class ApiError extends Error {
  readonly problem: ProblemDetails
  constructor(problem: ProblemDetails) {
    super(problem.title)
    this.problem = problem
  }
  get status() { return this.problem.status }
  get fieldErrors() { return this.problem.errors ?? {} }
}

async function toProblem(res: Response): Promise<ProblemDetails> {
  try {
    const body = await res.json()
    if (body && typeof body.title === 'string') return { ...body, status: res.status }
  } catch { /* not JSON */ }
  return { title: res.statusText || 'Request failed', status: res.status }
}

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const token = useAuth.getState().token
  const headers = new Headers(init.headers)
  if (init.body && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
  if (token) headers.set('Authorization', `Bearer ${token}`)

  let res: Response
  try {
    res = await fetch(path, { ...init, headers })
  } catch {
    throw new ApiError({ title: 'Cannot reach the UNIO API. Check your connection.', status: 0 })
  }

  if (res.status === 401) useAuth.getState().signOut()
  if (!res.ok) throw new ApiError(await toProblem(res))
  if (res.status === 204) return undefined as T
  return (await res.json()) as T
}
