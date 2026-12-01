import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import * as Menu from '@radix-ui/react-dropdown-menu'
import { ChevronDown, LogOut, UserRound } from 'lucide-react'
import { APP_ROUTES, AUTH_ROUTES } from '@/app/config/constants'
import { Avatar, PhotoDialog, displayName } from '@/components/common/UserPhoto'
import { BlocksLoader } from '@/components/ui/loader'
import { useAuthStore } from '@/features/auth/store/auth.store'
import { cn, humanize } from '@/shared/lib/utils'

const row = 'flex w-full cursor-pointer items-center gap-3 rounded-xl px-2.5 py-2 text-left outline-none select-none'
const chip = 'flex size-9 shrink-0 items-center justify-center rounded-lg'

/** The signed-in user, with the way to the profile and out. */
export function UserMenu() {
  const user = useAuthStore((s) => s.user)
  const logout = useAuthStore((s) => s.logout)
  const client = useQueryClient()
  const navigate = useNavigate()
  const [leaving, setLeaving] = useState(false)
  const [viewing, setViewing] = useState(false)
  if (!user) return null

  const name = displayName(user)
  const roles = user.roles.map(humanize).join(', ') || 'No role'

  const signOut = async () => {
    setLeaving(true)
    await logout()
    client.clear() // the next user must not see this user's data
    navigate(AUTH_ROUTES.LOGIN, { replace: true })
  }

  return (
    <>
    <Menu.Root modal={false}>
      <Menu.Trigger aria-label={`Account menu, ${name}`} disabled={leaving}
        className="flex max-w-64 items-center gap-2.5 rounded-full border border-line bg-white p-1 hover:border-brand data-[state=open]:border-brand data-[state=open]:bg-brand-soft sm:pr-3">
        <Avatar user={user} />
        <span className="hidden min-w-0 text-left leading-tight sm:block">
          <span className="block truncate text-[13px] font-semibold text-ink">{name}</span>
          <span className="block truncate text-xs text-muted">{roles}</span>
        </span>
        {leaving ? <BlocksLoader className="text-muted" /> : <ChevronDown className="hidden size-4 shrink-0 text-muted in-data-[state=open]:rotate-180 sm:block" />}
      </Menu.Trigger>
      <Menu.Portal>
        <Menu.Content align="end" sideOffset={8} collisionPadding={12}
          className="no-print z-30 w-72 rounded-2xl border border-line bg-white p-2 shadow-xl shadow-ink/10 focus:outline-none">
          <div className="flex items-center gap-3 rounded-xl bg-canvas p-3">
            {user.photo
              ? <Menu.Item onSelect={() => setViewing(true)} aria-label="View photo" title="View photo" className="cursor-zoom-in rounded-full outline-none data-highlighted:ring-2 data-highlighted:ring-brand"><Avatar user={user} size="md" /></Menu.Item>
              : <Avatar user={user} size="md" />}
            <div className="min-w-0">
              <p className="truncate font-bold text-ink">{name}</p>
              <p className="truncate text-[13px] text-muted">{user.email || `@${user.username}`}</p>
              <p className="mt-1 line-clamp-2 text-xs font-semibold text-brand-dark">{roles}</p>
            </div>
          </div>
          <div className="mt-2">
            <Menu.Item asChild>
              <Link to={APP_ROUTES.PROFILE} className={cn(row, 'data-highlighted:bg-brand-soft')}>
                <span className={cn(chip, 'bg-brand-soft text-brand-dark')}><UserRound className="size-[18px]" /></span>
                <span><span className="block font-semibold text-ink">My profile</span><span className="block text-xs text-muted">Account details and password</span></span>
              </Link>
            </Menu.Item>
            <Menu.Separator className="mx-2 my-1.5 h-px bg-line" />
            <Menu.Item onSelect={signOut} className={cn(row, 'data-highlighted:bg-damaged-soft')}>
              <span className={cn(chip, 'bg-damaged-soft text-damaged')}><LogOut className="size-[18px]" /></span>
              <span><span className="block font-semibold text-damaged">Log out</span><span className="block text-xs text-muted">End your session on this device</span></span>
            </Menu.Item>
          </div>
        </Menu.Content>
      </Menu.Portal>
    </Menu.Root>
    <PhotoDialog user={user} open={viewing} onClose={() => setViewing(false)} />
    </>
  )
}
