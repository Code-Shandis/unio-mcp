import { create } from 'zustand'

interface AuthState {
  token: string | null
  tenantId: string | null
  signIn: (token: string, tenantId: string) => void
  signOut: () => void
}

const KEY = 'unio.auth'
const saved = (() => {
  try { return JSON.parse(sessionStorage.getItem(KEY) ?? 'null') as { token: string; tenantId: string } | null } catch { return null }
})()

// sessionStorage (not localStorage): the token dies with the tab. Replaced by OIDC code+PKCE in Phase 2.
export const useAuth = create<AuthState>((set) => ({
  token: saved?.token ?? null,
  tenantId: saved?.tenantId ?? null,
  signIn: (token, tenantId) => { sessionStorage.setItem(KEY, JSON.stringify({ token, tenantId })); set({ token, tenantId }) },
  signOut: () => { sessionStorage.removeItem(KEY); set({ token: null, tenantId: null }) },
}))
