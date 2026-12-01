import { useEffect, useState, type ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router-dom'
import { APP_ROUTES, AUTH_ROUTES } from '@/app/config/constants'
import { UnauthorizedPage } from '@/app/pages/StatusPages'
import { Button } from '@/components/ui/button'
import { FullPageLoader } from '@/components/ui/loader'
import { useAuthStore } from '@/features/auth/store/auth.store'
import { usePermissions } from '@/hooks/usePermissions'
import { getAccessToken, type ApiError } from '@/shared/api/client'

export function AuthGuard({ children }: { children: ReactNode }) {
  const location = useLocation()
  const { user, load } = useAuthStore()
  const [error, setError] = useState<string | null>(null)
  const hasToken = !!getAccessToken()

  const start = () => {
    setError(null)
    load().catch((e: ApiError) => setError(e.message))
  }
  useEffect(() => {
    if (hasToken && !useAuthStore.getState().user) start()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [hasToken])

  if (!hasToken) return <Navigate to={AUTH_ROUTES.LOGIN} state={{ from: location.pathname }} replace />
  if (error && !user) return (
    <div className="flex min-h-dvh flex-col items-center justify-center gap-3">
      <p className="font-semibold text-ink">{error}</p>
      <Button onClick={start}>Try again</Button>
    </div>
  )
  if (!user) return <FullPageLoader />
  return children
}

export function GuestGuard({ children }: { children: ReactNode }) {
  const location = useLocation()
  useAuthStore((s) => s.user) // re-renders after sign-in; the token decides, as in AuthGuard
  if (getAccessToken()) return <Navigate to={(location.state as { from?: string } | null)?.from ?? APP_ROUTES.DASHBOARD} replace />
  return children
}

/** Any one of the permissions ("MODULE" or "MODULE.ACTION") opens the page. */
export function PermissionGuard({ any, children }: { any: string[]; children: ReactNode }) {
  const { can } = usePermissions()
  const allowed = any.length === 0 || any.some((p) => can(...(p.split('.') as [string, string?])))
  return allowed ? children : <UnauthorizedPage />
}
