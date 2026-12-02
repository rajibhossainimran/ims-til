import { useEffect, useRef } from 'react'
import { Link } from 'react-router-dom'
import * as Menu from '@radix-ui/react-dropdown-menu'
import { AlertOctagon, Bell, CheckCircle2, ClipboardCheck, CornerUpLeft, PackageCheck, type LucideIcon } from 'lucide-react'
import { useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import { useGet } from '@/hooks/useApi'
import { cn, fmtDateTime } from '@/shared/lib/utils'

export interface Notification { key: string; kind: 'receive' | 'approve' | 'returned' | 'shortage'; title: string; detail: string; link: string; at: string | null }
export interface Notifications { total: number; receipts: number; approvals: number; items: Notification[] }

const icons: Record<Notification['kind'], [LucideIcon, string]> = {
  receive: [PackageCheck, 'bg-good-soft text-good'],
  approve: [ClipboardCheck, 'bg-transit-soft text-transit'],
  returned: [CornerUpLeft, 'bg-short-soft text-short'],
  shortage: [AlertOctagon, 'bg-damaged-soft text-damaged'],
}

/** Checked every 30 seconds and whenever the window comes back into view. */
export const useNotifications = () => useGet<Notifications>('/notifications', {}, 30_000).data

/** Tells about tasks that arrived while the page was open; the first load only fills the list. */
function useAnnounce(items: Notification[] | undefined) {
  const client = useQueryClient()
  const seen = useRef<Set<string> | null>(null)
  useEffect(() => {
    if (!items) return
    if (seen.current) {
      const fresh = items.filter((i) => !seen.current!.has(i.key))
      if (fresh.length === 1) toast.info(fresh[0].title, { description: fresh[0].detail, duration: 8000 })
      else if (fresh.length > 1) toast.info(`${fresh.length} new tasks are waiting for you`, { duration: 8000 })
      // The page on screen (dashboard, lists) shows the new task too, without a reload.
      if (fresh.length) client.invalidateQueries({ predicate: (q) => q.queryKey[0] !== '/notifications' && q.queryKey[0] !== 'user-photo' })
    }
    seen.current = new Set(items.map((i) => i.key))
  }, [items, client])
}

/** The bell in the header, with everything waiting for this user. */
export function NotificationBell() {
  const data = useNotifications()
  useAnnounce(data?.items)
  const total = data?.total ?? 0
  return (
    <Menu.Root modal={false}>
      <Menu.Trigger aria-label={total ? `Notifications, ${total} waiting` : 'Notifications'}
        className="relative flex size-10 items-center justify-center rounded-full text-muted hover:bg-brand-soft hover:text-brand-dark data-[state=open]:bg-brand-soft data-[state=open]:text-brand-dark">
        <Bell className="size-5" />
        {total > 0 && <span className="absolute -top-0.5 -right-0.5 flex h-5 min-w-5 items-center justify-center rounded-full bg-damaged px-1 text-[11px] font-bold text-white ring-2 ring-white">{total > 99 ? '99+' : total}</span>}
      </Menu.Trigger>
      <Menu.Portal>
        <Menu.Content align="end" sideOffset={8} collisionPadding={12}
          className="no-print z-30 flex max-h-[min(520px,80dvh)] w-[min(380px,calc(100vw-24px))] flex-col overflow-hidden rounded-2xl border border-line bg-white shadow-xl shadow-ink/10 focus:outline-none">
          <div className="flex items-baseline justify-between border-b border-line px-4 py-3">
            <span className="font-bold text-ink">Notifications</span>
            {total > 0 && <span className="text-[13px] text-muted">{total} waiting</span>}
          </div>
          {!data?.items.length ? (
            <div className="flex flex-col items-center gap-2 px-4 py-10 text-center">
              <CheckCircle2 className="size-8 text-good" />
              <p className="font-semibold text-ink">All done</p>
              <p className="text-[13px] text-muted">Deliveries to confirm and documents to approve show up here.</p>
            </div>
          ) : (
            <div className="min-h-0 overflow-y-auto p-1.5">
              {data.items.map((n) => {
                const [Icon, tone] = icons[n.kind]
                return (
                  <Menu.Item key={n.key} asChild>
                    <Link to={n.link} className="flex gap-3 rounded-xl px-2.5 py-2.5 outline-none data-highlighted:bg-canvas">
                      <span className={cn('flex size-9 shrink-0 items-center justify-center rounded-lg', tone)}><Icon className="size-[18px]" /></span>
                      <span className="min-w-0">
                        <span className="block font-semibold break-words text-ink">{n.title}</span>
                        <span className="block text-[13px] break-words text-muted">{n.detail}</span>
                        {n.at && <span className="block text-xs text-muted/80">{fmtDateTime(n.at)}</span>}
                      </span>
                    </Link>
                  </Menu.Item>
                )
              })}
            </div>
          )}
        </Menu.Content>
      </Menu.Portal>
    </Menu.Root>
  )
}
