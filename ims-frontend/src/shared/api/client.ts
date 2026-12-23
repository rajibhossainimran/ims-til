import axios, { type AxiosError, type AxiosRequestConfig, type InternalAxiosRequestConfig } from 'axios'
import { env } from '@/app/config/env'
import { AUTH_ROUTES } from '@/app/config/constants'

export interface ApiError {
  message: string
  status?: number
}

const ACCESS_KEY = 'ims_access_token'
const REFRESH_KEY = 'ims_refresh_token'

export const getAccessToken = () => localStorage.getItem(ACCESS_KEY)

/** Whose token it is. Only to notice a change of user; the server checks the token itself. */
export function tokenUserId(token: string | null) {
  try {
    return Number(JSON.parse(atob(token!.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))).sub)
  } catch {
    return null
  }
}

/** Tabs share the token. Runs when another tab signs out, or signs in as someone else. */
export function onUserChange(userId: number, changed: () => void) {
  const listen = (e: StorageEvent) => {
    if ((e.key === ACCESS_KEY || e.key === null) && tokenUserId(getAccessToken()) !== userId) changed()
  }
  window.addEventListener('storage', listen)
  return () => window.removeEventListener('storage', listen)
}

export function setTokens(tokens: { accessToken: string; refreshToken: string } | null) {
  if (tokens) {
    localStorage.setItem(ACCESS_KEY, tokens.accessToken)
    localStorage.setItem(REFRESH_KEY, tokens.refreshToken)
  } else {
    localStorage.removeItem(ACCESS_KEY)
    localStorage.removeItem(REFRESH_KEY)
  }
}

export const apiClient = axios.create({ baseURL: env.API_BASE_URL, timeout: 30000 })

apiClient.interceptors.request.use((config) => {
  const token = getAccessToken()
  if (token) config.headers.Authorization = `Bearer ${token}`
  return config
})

async function refresh(usedToken: string | null): Promise<string> {
  const run = async () => {
    // Another request or tab may have refreshed while this one waited.
    const current = getAccessToken()
    if (current && current !== usedToken) return current
    const refreshToken = localStorage.getItem(REFRESH_KEY)
    if (!refreshToken) throw new Error('no refresh token')
    const res = await axios.post(`${env.API_BASE_URL}/auth/refresh`, { refreshToken })
    setTokens(res.data.data)
    return res.data.data.accessToken as string
  }
  // A refresh token works once, so tabs must take turns.
  return navigator.locks ? navigator.locks.request('ims-refresh', run) : run()
}

function toLogin() {
  setTokens(null)
  if (!location.pathname.startsWith('/auth')) location.href = `${AUTH_ROUTES.LOGIN}?expired=1`
}

apiClient.interceptors.response.use(
  (response) => response,
  async (error: AxiosError<{ message?: string; title?: string; errors?: Record<string, string[]> }>) => {
    const request = error.config as (InternalAxiosRequestConfig & { retried?: boolean }) | undefined
    const status = error.response?.status

    if (status === 401 && request && !request.retried && !request.url?.startsWith('/auth/login')) {
      request.retried = true
      const used = String(request.headers.Authorization ?? '').replace('Bearer ', '') || null
      let token: string
      try {
        token = await refresh(used)
      } catch (cause) {
        // Only a refused token ends the session; a network failure must not sign the user out.
        if (!axios.isAxiosError(cause) || cause.response) toLogin()
        return Promise.reject({ message: 'Your session has ended. Please sign in again.', status } satisfies ApiError)
      }
      request.headers.Authorization = `Bearer ${token}`
      return apiClient(request)
    }

    let data = error.response?.data
    if (data instanceof Blob) data = await data.text().then(JSON.parse).catch(() => undefined)
    const fieldErrors = data?.errors ? Object.values(data.errors).flat().join(' ') : undefined
    const fallback =
      status === 403 ? 'You do not have permission to do this.'
      : status === 429 ? 'Too many attempts. Please wait a minute.'
      : status === 404 ? 'The record or API endpoint was not found. Restart the API server and try again.'
      : status && status >= 500 ? 'The API could not save this change. Restart the API server and check its log for the error.'
      : !error.response ? 'The server cannot be reached.'
      : 'Something went wrong. Please try again.'
    return Promise.reject({ message: data?.message || fieldErrors || fallback, status } satisfies ApiError)
  },
)

// The API wraps every result as { success, message, data }.
export const api = {
  get: <T>(url: string, params?: object) =>
    apiClient.get<{ data: T }>(url, { params }).then((r) => r.data.data),
  post: <T = unknown>(url: string, body: unknown = {}, config?: AxiosRequestConfig) =>
    apiClient.post<{ data: T }>(url, body, config).then((r) => r.data.data),
  put: <T = unknown>(url: string, body: unknown) =>
    apiClient.put<{ data: T }>(url, body).then((r) => r.data.data),
  delete: <T = unknown>(url: string) =>
    apiClient.delete<{ data: T }>(url).then((r) => r.data.data),
}
