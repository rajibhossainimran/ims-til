import type { ReactNode } from 'react'
import { AlertTriangle, ChevronLeft, ChevronRight, Inbox } from 'lucide-react'
import { Link } from 'react-router-dom'
import { cn, fmtQty, humanize, round3 } from '@/shared/lib/utils'
import type { ApiError } from '@/shared/api/client'
import { Button, IconButton } from './button'
import { Loader } from './loader'

/** With pinActions the buttons of a long form stay at the bottom of a phone screen. */
export function PageHeader({ title, description, actions, back, pinActions }: { title: ReactNode; description?: ReactNode; actions?: ReactNode; back?: string; pinActions?: boolean }) {
  return (
    <div className="no-print mb-5 flex flex-wrap items-end justify-between gap-x-3 gap-y-4">
      <div className="min-w-0">
        {back && <Link to={back} className="mb-1 inline-flex items-center gap-1 pointer-coarse:py-2 text-[13px] font-medium text-muted hover:text-brand"><ChevronLeft className="size-4" />Back</Link>}
        <h1 className="text-xl font-bold tracking-tight break-words text-ink sm:text-2xl">{title}</h1>
        {description && <p className="mt-1 max-w-2xl text-muted">{description}</p>}
      </div>
      {actions && (
        <div className={cn('flex flex-wrap gap-2 max-sm:w-full max-sm:*:flex-1',
          pinActions && 'max-sm:fixed max-sm:inset-x-0 max-sm:bottom-0 max-sm:z-10 max-sm:border-t max-sm:border-line max-sm:bg-white max-sm:p-3 max-sm:pb-[calc(12px+env(safe-area-inset-bottom))]')}>{actions}</div>
      )}
    </div>
  )
}

export function Card({ title, actions, children, className, flush }: { title?: ReactNode; actions?: ReactNode; children: ReactNode; className?: string; flush?: boolean }) {
  return (
    <section className={cn('card rounded-xl border border-line bg-white', className)}>
      {(title || actions) && (
        <div className="flex flex-wrap items-center justify-between gap-2 border-b border-line px-4 py-3.5 sm:px-5">
          <h2 className="min-w-0 font-bold text-ink max-sm:has-[.filters,.filter-wide]:w-full">{title}</h2>
          {actions && <div className="no-print flex flex-wrap items-center gap-2">{actions}</div>}
        </div>
      )}
      <div className={flush ? '' : 'p-4 sm:p-5'}>{children}</div>
    </section>
  )
}

const tones = {
  neutral: 'bg-canvas text-body', brand: 'bg-brand-soft text-brand-dark', good: 'bg-good-soft text-good',
  transit: 'bg-transit-soft text-transit', damaged: 'bg-damaged-soft text-damaged', short: 'bg-short-soft text-short',
}
export type Tone = keyof typeof tones

export function Badge({ tone = 'neutral', children }: { tone?: Tone; children: ReactNode }) {
  return <span className={cn('inline-flex items-center gap-1 rounded-md px-2 py-0.5 text-xs font-semibold whitespace-nowrap', tones[tone])}>{children}</span>
}

const statusTones: Record<string, Tone> = {
  Draft: 'neutral', Submitted: 'transit', Returned: 'short', Approved: 'good', Rejected: 'damaged', Cancelled: 'damaged',
  Dispatched: 'transit', PartiallyReceived: 'transit', Received: 'good',
}
export const StatusBadge = ({ status }: { status: string }) => <Badge tone={statusTones[status]}>{humanize(status)}</Badge>
export const ActiveBadge = ({ active }: { active: boolean }) => <Badge tone={active ? 'good' : 'neutral'}>{active ? 'Active' : 'Inactive'}</Badge>
export const CategoryBadge = ({ name, approval }: { name: string; approval?: boolean }) =>
  <Badge tone={approval ? 'transit' : 'neutral'}>{name}{approval && ' (approval)'}</Badge>

export function Empty({ title = 'Nothing here yet', children }: { title?: string; children?: ReactNode }) {
  return (
    <div className="flex flex-col items-center gap-2 px-5 py-12 text-center">
      <Inbox className="size-8 text-muted/50" />
      <p className="font-semibold text-ink">{title}</p>
      {children && <div className="max-w-md text-muted">{children}</div>}
    </div>
  )
}

/** Loading, error and data for one query. */
export function Loaded<T>({ query, children }: {
  query: { data: T | undefined; error: unknown; refetch: () => unknown }; children: (data: T) => ReactNode
}) {
  if (query.data !== undefined) return children(query.data)
  if (!query.error) return <Loader />
  return (
    <div className="flex flex-col items-center gap-3 px-5 py-12 text-center" role="alert">
      <AlertTriangle className="size-8 text-transit" />
      <p className="font-semibold text-ink">{(query.error as ApiError).message}</p>
      <Button variant="outline" size="sm" onClick={() => query.refetch()}>Try again</Button>
    </div>
  )
}

export interface Column<T> {
  /** Empty for the buttons of a row. */
  header: string
  cell: (row: T) => ReactNode
  num?: boolean
  className?: string
}

export function Table<T>({ columns, rows, rowKey, empty, footer }: {
  columns: Column<T>[]; rows: T[]; rowKey: (row: T) => string | number; empty?: ReactNode; footer?: ReactNode
}) {
  if (rows.length === 0) return <>{empty ?? <Empty />}</>
  return (
    <div className="table-box scroll-x overflow-x-auto">
      <table role="table" data-wide={columns.length > 6 || undefined} className="table-cards w-full border-collapse text-left">
        <thead>
          <tr className="border-b border-line bg-canvas/60 text-[12.5px] text-muted">
            {columns.map((c, i) => <th key={i} className={cn('px-4 py-2.5 font-semibold whitespace-nowrap', c.num && 'num', c.className)}>{c.header}</th>)}
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={rowKey(row)} role="row" className="border-b border-emerald-500 last:border-0 hover:bg-brand-soft/30">
              {columns.map((c, i) => <td key={i} role="cell" data-label={c.header} className={cn('px-4 py-2.5 align-middle', c.num && 'num text-ink', c.className)}><div className="cell">{c.cell(row)}</div></td>)}
            </tr>
          ))}
        </tbody>
        {footer && <tfoot className="border-t-2 border-line font-bold text-ink">{footer}</tfoot>}
      </table>
    </div>
  )
}

export const PAGE_SIZES = [10, 20, 50, 100]

/** Page buttons, and the number of rows per page when onPageSize is given. */
export function Pagination({ page, totalPages, totalCount, onPage, pageSize, onPageSize, sizes = PAGE_SIZES }: {
  page: number; totalPages: number; totalCount: number; onPage: (page: number) => void
  pageSize?: number; onPageSize?: (size: number) => void; sizes?: number[]
}) {
  if (totalCount === 0) return null
  const first = pageSize ? (page - 1) * pageSize + 1 : 0
  const last = pageSize ? Math.min(page * pageSize, totalCount) : 0
  return (
    <div className="no-print flex flex-wrap items-center justify-between gap-x-4 gap-y-2 border-t border-line px-4 py-2.5 text-[13px] text-muted">
      <span>{pageSize ? `${first}–${last} of ${totalCount}` : `${totalCount} ${totalCount === 1 ? 'record' : 'records'}`}</span>
      <span className="flex flex-wrap items-center gap-x-4 gap-y-2">
        {onPageSize && (
          <label className="flex items-center gap-2">Rows per page
            <select value={pageSize} onChange={(e) => onPageSize(Number(e.target.value))}
              className="h-8 rounded-lg border border-line bg-white px-2 font-semibold text-ink focus:border-brand focus:outline-none pointer-coarse:h-10">
              {sizes.map((n) => <option key={n} value={n}>{n}</option>)}
            </select>
          </label>
        )}
        {totalPages > 1 && (
          <span className="flex items-center gap-1">
            <IconButton label="Previous page" disabled={page <= 1} onClick={() => onPage(page - 1)}><ChevronLeft className="size-4" /></IconButton>
            Page {page} of {totalPages}
            <IconButton label="Next page" disabled={page >= totalPages} onClick={() => onPage(page + 1)}><ChevronRight className="size-4" /></IconButton>
          </span>
        )}
      </span>
    </div>
  )
}

export function Facts({ items }: { items: [string, ReactNode][] }) {
  return (
    <dl className="grid grid-cols-2 gap-x-4 gap-y-4 sm:gap-x-6 md:grid-cols-4">
      {items.map(([label, value]) => (
        <div key={label} className="min-w-0">
          <dt className="text-xs text-muted">{label}</dt>
          <dd className="mt-0.5 font-semibold break-words text-ink">{value || '-'}</dd>
        </div>
      ))}
    </dl>
  )
}

/** Where a dispatched quantity is: received good, damaged, short or still on the way. */
export function FlowBar({ good, damaged, short, transit, unit }: { good: number; damaged: number; short: number; transit: number; unit?: string }) {
  const total = good + damaged + short + transit
  const parts = [
    { label: 'Good', value: good, bar: 'bg-good', dot: 'text-good' },
    { label: 'In transit', value: round3(transit), bar: 'bg-transit', dot: 'text-transit' },
    { label: 'Damaged', value: damaged, bar: 'bg-damaged', dot: 'text-damaged' },
    { label: 'Short', value: short, bar: 'bg-short', dot: 'text-short' },
  ].filter((p) => p.value > 0)
  if (total <= 0) return <span className="text-muted">-</span>
  return (
    <div className="min-w-40">
      <div className="flex h-2 gap-0.5 overflow-hidden rounded-full bg-canvas">
        {parts.map((p) => <span key={p.label} className={p.bar} style={{ width: `${(p.value / total) * 100}%`, minWidth: 4 }} />)}
      </div>
      <div className="mt-1 flex flex-wrap gap-x-3 text-xs">
        {parts.map((p) => <span key={p.label} className={cn('font-semibold', p.dot)}>{p.label} {fmtQty(p.value)}{unit ? ` ${unit}` : ''}</span>)}
      </div>
    </div>
  )
}

export function Tabs<T extends string>({ value, onChange, tabs }: { value: T; onChange: (value: T) => void; tabs: { value: T; label: string; count?: number }[] }) {
  return (
    <div role="tablist" className="no-print mb-4 flex gap-1 overflow-x-auto border-b border-line">
      {tabs.map((t) => (
        <button key={t.value} type="button" role="tab" aria-selected={t.value === value} onClick={() => onChange(t.value)}
          className={cn('-mb-px border-b-2 px-4 py-2.5 font-semibold whitespace-nowrap',
            t.value === value ? 'border-brand text-brand-dark' : 'border-transparent text-muted hover:text-ink')}>
          {t.label}{t.count !== undefined && <span className="ml-2 rounded-full bg-canvas px-2 py-0.5 text-xs">{t.count}</span>}
        </button>
      ))}
    </div>
  )
}
