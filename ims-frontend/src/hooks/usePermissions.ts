import { useAuthStore } from '@/features/auth/store/auth.store'

/** Hides what the user cannot do; the API enforces it. */
export function usePermissions() {
  const user = useAuthStore((s) => s.user)
  const can = (module: string, action = 'VIEW') =>
    !!user && (user.isSuperAdmin || user.permissions.includes(`${module}.${action}`))
  return { user, can }
}
