import { create } from 'zustand'
import { api, getAccessToken, setTokens, tokenUserId } from '@/shared/api/client'

export interface CurrentUser {
  id: number
  username: string
  fullName: string | null
  email: string | null
  photo: string | null
  isSuperAdmin: boolean
  roles: string[]
  permissions: string[]
  storeIds: number[]
}

interface AuthState {
  user: CurrentUser | null
  login: (identifier: string, password: string) => Promise<void>
  load: () => Promise<void>
  logout: () => Promise<void>
}

export const useAuthStore = create<AuthState>((set) => ({
  user: null,
  login: async (identifier, password) => {
    const tokens = await api.post<{ accessToken: string; refreshToken: string }>('/auth/login', { identifier, password })
    // Another tab may have signed in as someone else meanwhile; that session is replaced, so end it.
    const old = getAccessToken()
    if (old && tokenUserId(old) !== tokenUserId(tokens.accessToken)) await api.post('/auth/logout').catch(() => undefined)
    setTokens(tokens)
    set({ user: await api.get<CurrentUser>('/auth/me') })
  },
  load: async () => set({ user: await api.get<CurrentUser>('/auth/me') }),
  logout: async () => {
    await api.post('/auth/logout').catch(() => undefined) // signing out locally must always work
    setTokens(null)
    set({ user: null })
  },
}))
