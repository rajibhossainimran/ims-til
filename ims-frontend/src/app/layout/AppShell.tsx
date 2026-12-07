import { useEffect, useState } from 'react'
import { Link, NavLink, Outlet, useLocation } from 'react-router-dom'
import { Menu, X } from 'lucide-react'
import logo from '@/assets/logos/til-logo.png'
import { APP_ROUTES } from '@/app/config/constants'
import { env } from '@/app/config/env'
import { IconButton } from '@/components/ui/button'
import { useHeartbeat } from '@/hooks/useHeartbeat'
import { onUserChange } from '@/shared/api/client'
import { usePermissions } from '@/hooks/usePermissions'
import { cn } from '@/shared/lib/utils'
import { menu } from './menuConfig'
import { NotificationBell, useNotifications } from './Notifications'
import { UserMenu } from './UserMenu'
import { DhakaClock } from './DhakaClock'

export function Brand() {
  return (
    <span className="flex items-center gap-3">
      <img src={logo} alt="" className="size-12 shrink-0 rounded-full bg-white p-px" />
      <span className="leading-tight">
        <span className="block text-lg font-bold text-white">{env.APP_NAME}</span>
        <span className="block text-xs text-white/65">{env.COMPANY}</span>
      </span>
    </span>
  )
}

export function AppShell() {
  const { can, user } = usePermissions()
  const userId = user?.id
  useHeartbeat()
  // A page must not go on showing one user while sending requests as another.
  useEffect(() => (userId === undefined ? undefined : onUserChange(userId, () => location.reload())), [userId])
  const { pathname } = useLocation()
  const [open, setOpen] = useState(false)
  useEffect(() => { setOpen(false); window.scrollTo(0, 0) }, [pathname])
  // The page behind the open menu stays still.
  useEffect(() => {
    document.body.style.overflow = open ? 'hidden' : ''
    const wide = matchMedia('(min-width: 64rem)')
    const close = () => { if (wide.matches) setOpen(false) }
    wide.addEventListener('change', close)
    return () => { document.body.style.overflow = ''; wide.removeEventListener('change', close) }
  }, [open])

  // Everyone gets the counts, whatever their role; the dashboard is not needed for them.
  const waiting = useNotifications()
  const counts: Record<string, number> = waiting
    ? { [APP_ROUTES.APPROVALS]: waiting.approvals, [APP_ROUTES.RECEIVING]: waiting.receipts }
    : {}

  return (
    <div className="min-h-dvh lg:pl-60 print:pl-0">
      {open && <button type="button" aria-label="Close menu" className="no-print fixed inset-0 z-20 bg-ink/50 lg:hidden" onClick={() => setOpen(false)} />}
      <aside className={cn('no-print fixed inset-y-0 left-0 z-30 flex w-72 max-w-[85vw] flex-col bg-ink pl-[env(safe-area-inset-left)] transition-transform lg:w-60 lg:visible lg:translate-x-0', open ? 'translate-x-0' : 'invisible -translate-x-full')}>
        <div className="flex items-center justify-between px-5 py-5">
          <Link to={APP_ROUTES.DASHBOARD}><Brand /></Link>
          <IconButton label="Close menu" className="text-white lg:hidden" onClick={() => setOpen(false)}><X className="size-5" /></IconButton>
        </div>
        <nav aria-label="Main" className="flex-1 overflow-y-auto overscroll-contain px-3 pb-[calc(24px+env(safe-area-inset-bottom))] [scrollbar-width:thin] [scrollbar-color:var(--color-ink-2)_transparent]">
          {menu.map((group) => {
            const items = group.items.filter((i) => i.any.length === 0 || i.any.some((p) => can(...(p.split('.') as [string, string?]))))
            return items.length > 0 && (
              <div key={group.title} className="mb-4">
                <p className="px-3 pb-1 text-xs font-semibold text-white/45">{group.title}</p>
                {items.map(({ to, label, icon: Icon }) => (
                  <NavLink key={to} to={to} className={({ isActive }) => cn('flex items-center gap-3 rounded-lg px-3 py-2 font-medium pointer-coarse:py-3',
                    isActive ? 'bg-ink-2 text-white [&>svg]:text-leaf' : 'text-white/75 hover:bg-ink-2/60 hover:text-white')}>
                    <Icon className="size-[18px] shrink-0" />
                    <span className="flex-1">{label}</span>
                    {counts[to] > 0 && <span className="rounded-full bg-leaf px-2 text-xs font-bold text-ink">{counts[to]}</span>}
                  </NavLink>
                ))}
              </div>
            )
          })}
        </nav>
      </aside>

      <header className="no-print sticky top-0 z-10 flex h-16 items-center gap-3 border-b border-line bg-white/95 px-4 backdrop-blur lg:px-8">
        <IconButton label="Open menu" className="lg:hidden" onClick={() => setOpen(true)}><Menu className="size-5" /></IconButton>
        <span className="hidden font-semibold text-muted sm:block">{env.APP_FULL_NAME}</span>
        <DhakaClock className="absolute left-1/2 hidden -translate-x-1/2 xl:flex" />
        <div className="ml-auto flex items-center gap-2"><NotificationBell /><UserMenu /></div>
      </header>

      <main className={cn('mx-auto px-[max(16px,env(safe-area-inset-left))] py-5 max-sm:pb-28 sm:py-6 lg:px-8 print:max-w-none print:p-0', pathname === APP_ROUTES.DASHBOARD || pathname === APP_ROUTES.LEDGER ? 'max-w-none' : 'max-w-[1400px]')}><Outlet /></main>
    </div>
  )
}
