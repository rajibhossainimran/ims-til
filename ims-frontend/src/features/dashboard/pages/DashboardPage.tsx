import { useState, type CSSProperties, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import {
  AlertTriangle, ArrowDownToLine, ArrowRightLeft, ArrowUpFromLine, CheckCircle2, ChevronRight, ClipboardCheck, Plus, Send, ShoppingCart,
  TrendingDown, Truck, Undo2, Warehouse, type LucideIcon,
} from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'
import { LinkButton } from '@/components/ui/button'
import { Badge, Card, Empty, Loaded, PageHeader } from '@/components/ui/display'
import { Select } from '@/components/ui/form'
import { useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { cn, fmtCompact, fmtDate, fmtMoney, fmtQty, humanize, today } from '@/shared/lib/utils'
import type { Dashboard, DocumentStats, Flow, FlowKind, Movement } from '../types'
import office from '@/assets/images/office.jpg'

const periods = { today: 'Today', '7d': 'Last 7 days', month: 'This month', '90d': 'Last 3 months', all: 'All time' } as const
type Period = keyof typeof periods

const plural = (count: number, word: string) => `${count} ${count === 1 ? word : `${word}s`}`
const monthName = (month: string, style: 'short' | 'long' = 'short') => new Date(`${month}-01T00:00:00`).toLocaleDateString('en-GB', { month: style })
const tk = (value: number) => `৳ ${fmtCompact(value)}`

const flowInfo: Record<FlowKind, { label: string; color: string; in: boolean }> = {
  purchased: { label: 'Purchased', color: '#1c7ed6', in: true },
  received: { label: 'Received from issue', color: '#12875f', in: true },
  returned: { label: 'Returned in', color: '#0ca678', in: true },
  issued: { label: 'Issued to sub-stores', color: '#e8590c', in: false },
  distributed: { label: 'Distributed to people', color: '#c2255c', in: false },
  sentBack: { label: 'Sent back to main', color: '#f59f00', in: false },
  writtenOff: { label: 'Written off', color: '#868e96', in: false },
}

const count = (s: DocumentStats | null | undefined, ...statuses: string[]) =>
  s?.statuses.filter((x) => statuses.includes(x.status)).reduce((sum, x) => sum + x.count, 0) ?? 0

// ============= BUILDING BLOCKS =============

/** A coloured figure card: the headline number and up to four figures under it. */
function Kpi({ title, period, value, gradient, icon: Icon, to, parts }: {
  title: string; period: string; value: string; gradient: string; icon: LucideIcon; to?: string
  parts: { label: string; value: string | number }[]
}) {
  const body = (
    <>
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <p className="text-[13px] font-bold tracking-wide uppercase">{title}</p>
          <p className="text-[11px] font-semibold tracking-wide text-white/70 uppercase">{period}</p>
        </div>
        <span className="flex size-10 shrink-0 items-center justify-center rounded-xl bg-white/15"><Icon className="size-5" /></span>
      </div>
      <p className="mt-2 text-[32px] leading-none font-bold tracking-tight">{value}</p>
      <div className={cn('mt-4 grid gap-y-2 border-t border-white/25 pt-3', parts.length >= 3 ? 'grid-cols-3' : 'grid-cols-2', parts.length === 4 && 'grid-cols-2')}>
        {parts.map((p) => (
          <div key={p.label} className="min-w-0 px-1 [&:not(:first-child)]:border-white/20">
            <p className="truncate text-[11px] font-semibold text-white/80 uppercase">{p.label}</p>
            <p className="text-base font-bold">{p.value}</p>
          </div>
        ))}
      </div>
    </>
  )
  const className = 'block min-w-0 rounded-2xl border border-black p-5 text-white shadow-sm shadow-ink/10'
  return to
    ? <Link to={to} className={cn(className, 'transition-transform hover:-translate-y-0.5')} style={{ background: gradient }}>{body}</Link>
    : <div className={className} style={{ background: gradient }}>{body}</div>
}

function Panel({ title, note, children, className, actions }: { title: string; note?: ReactNode; children: ReactNode; className?: string; actions?: ReactNode }) {
  return (
    <section className={cn('flex min-w-0 flex-col rounded-2xl border border-black bg-white', className)}>
      <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-1 px-5 pt-4 pb-3">
        <div className="min-w-0">
          <h2 className="text-base font-bold text-ink">{title}</h2>
          {note && <p className="text-[13px] text-muted">{note}</p>}
        </div>
        {actions}
      </div>
      {children}
    </section>
  )
}

/** Round axis steps: 1, 2, 2.5 or 5 times a power of ten. */
function axis(max: number) {
  const raw = Math.max(max, 1) / 4
  const power = 10 ** Math.floor(Math.log10(raw))
  const step = [1, 2, 2.5, 5, 10].map((n) => n * power).find((n) => n >= raw)!
  const n = Math.max(1, Math.ceil(max / step))
  return Array.from({ length: n + 1 }, (_, i) => i * step)
}

/** Vertical bars with a value axis; each group may hold several bars. */
function Bars({ groups, series, height = 'h-60' }: {
  groups: { key: string; label: string; short?: string; strong?: boolean; values: number[] }[]
  series: { label: string; color: string }[]; height?: string
}) {
  const max = Math.max(...groups.flatMap((g) => g.values))
  if (max <= 0) return <Empty title="Nothing moved in this time" />
  const ticks = axis(max)
  const top = ticks[ticks.length - 1]
  return (
    <div className="px-5 pb-4">
      {series.length > 1 && <div className="mb-2 flex flex-wrap gap-4 text-[13px]">{series.map((s) => <span key={s.label} className="flex items-center gap-1.5"><span className="size-2.5 rounded-sm" style={{ background: s.color }} />{s.label}</span>)}</div>}
      <div className={cn('relative pt-2', height)}>
        <div className="absolute inset-x-0 top-2 bottom-0" aria-hidden="true">
          {ticks.map((t) => (
            <div key={t} className={cn('absolute inset-x-0 border-t', t === 0 ? 'border-muted/50' : 'border-line')} style={{ bottom: `${(t / top) * 100}%` }}>
              <span className="absolute left-0 w-14 -translate-y-1/2 bg-white pr-2 text-[11px] text-muted">{fmtCompact(t)}</span>
            </div>
          ))}
        </div>
        <div className="relative ml-14 flex h-full items-end">
          {groups.map((g, gi) => (
            <div key={g.key} tabIndex={0} role="img" aria-label={`${g.label}: ${g.values.map((v, i) => `${series[i].label} ৳ ${fmtMoney(v)}`).join(', ')}`}
              className="group relative flex h-full flex-1 items-end justify-center gap-[2px] rounded-md px-[2px] hover:bg-canvas/80 focus-visible:bg-canvas/80">
              {g.values.map((v, i) => (
                <div key={i} className="w-full max-w-5 rounded-t-[4px]" style={{ height: `${(v / top) * 100}%`, minHeight: v > 0 ? 3 : 0, background: series[i].color }} />
              ))}
              <span className={cn('pointer-events-none invisible absolute bottom-full z-10 mb-1 rounded-lg bg-ink px-3 py-1.5 text-xs whitespace-nowrap text-white shadow-lg group-hover:visible group-focus-visible:visible',
                gi < 3 ? 'left-0' : gi > groups.length - 4 ? 'right-0' : 'left-1/2 -translate-x-1/2')}>
                <b className="block">{g.label}</b>
                {g.values.map((v, i) => <span key={i} className="block">{series[i].label}: ৳ {fmtMoney(v)}</span>)}
              </span>
            </div>
          ))}
        </div>
      </div>
      <div className="mt-1.5 ml-14 flex text-[11px]" aria-hidden="true">
        {groups.map((g, i) => <span key={g.key} className={cn('flex-1 truncate text-center', g.strong ? 'font-bold text-ink' : 'text-muted', groups.length > 8 && i % 2 === 1 && 'max-sm:invisible')}>{g.short ? <><span className="sm:hidden">{g.short}</span><span className="max-sm:hidden">{g.label}</span></> : g.label}</span>)}
      </div>
    </div>
  )
}

/** A ring of shares with the total in the middle and a legend with values. */
function Donut({ parts, center, money = true }: { parts: { label: string; value: number; color: string; to?: string }[]; center: string; money?: boolean }) {
  const shown = parts.filter((p) => p.value > 0)
  const total = shown.reduce((s, p) => s + p.value, 0)
  if (total <= 0) return <Empty title="Nothing to show yet" />
  const r = 42, c = 2 * Math.PI * r
  let offset = 0
  const fmt = (v: number) => (money ? `৳ ${fmtCompact(v)}` : fmtQty(v))
  return (
    <div className="flex flex-1 flex-wrap items-center justify-center gap-6 px-5 pb-5">
      <div className="relative size-44 shrink-0">
        <svg viewBox="0 0 100 100" className="size-full -rotate-90" role="img" aria-label={shown.map((p) => `${p.label} ${fmt(p.value)}`).join(', ')}>
          <circle cx="50" cy="50" r={r} fill="none" stroke="var(--color-canvas)" strokeWidth="13" />
          {shown.map((p) => {
            const length = (p.value / total) * c
            const gap = shown.length > 1 ? Math.min(1.2, length / 3) : 0
            const el = <circle key={p.label} cx="50" cy="50" r={r} fill="none" stroke={p.color} strokeWidth="13" strokeDasharray={`${Math.max(length - gap, 0.5)} ${c}`} strokeDashoffset={-offset}><title>{`${p.label}: ${fmt(p.value)}`}</title></circle>
            offset += length
            return el
          })}
        </svg>
        <div className="absolute inset-0 flex flex-col items-center justify-center text-center">
          <span className="text-[11px] text-muted">{center}</span>
          <span className="text-lg font-bold text-ink">{fmt(total)}</span>
        </div>
      </div>
      <ul className="min-w-44 flex-1 space-y-1.5">
        {parts.map((p) => {
          const row = <>
            <span className="size-2.5 shrink-0 rounded-full" style={{ background: p.color }} />
            <span className="min-w-0 flex-1 truncate">{p.label}</span>
            <span className="num font-semibold text-ink">{fmt(p.value)}</span>
            <span className="w-10 text-right text-xs text-muted">{total > 0 ? Math.round((p.value / total) * 100) : 0}%</span>
          </>
          return <li key={p.label}>{p.to ? <Link to={p.to} className="-mx-2 flex items-center gap-2 rounded-lg px-2 py-0.5 hover:bg-canvas">{row}</Link> : <span className="flex items-center gap-2">{row}</span>}</li>
        })}
      </ul>
    </div>
  )
}

function FlowBars({ flows }: { flows: Flow[] }) {
  const max = Math.max(...flows.map((f) => f.value), 1)
  if (flows.every((f) => f.value === 0 && f.documents === 0)) return <Empty title="Nothing moved in this time" />
  return (
    <ul className="flex flex-1 flex-col justify-around gap-3 px-5 pb-5">
      {flows.map((f) => {
        const info = flowInfo[f.kind]
        const Icon = info.in ? ArrowDownToLine : ArrowUpFromLine
        return (
          <li key={f.kind}>
            <div className="mb-1 flex items-baseline justify-between gap-3">
              <span className="flex min-w-0 items-center gap-1.5 font-semibold text-ink"><Icon className="size-3.5 shrink-0" style={{ color: info.color }} /><span className="truncate">{info.label}</span></span>
              <span className="num text-[13px] whitespace-nowrap"><b className="text-ink">৳ {fmtCompact(f.value)}</b> <span className="text-muted">· {plural(f.documents, 'doc')}</span></span>
            </div>
            <div className="h-2 rounded-full bg-canvas"><div className="h-full rounded-full" style={{ width: `${(f.value / max) * 100}%`, minWidth: f.value > 0 ? 6 : 0, background: info.color }} /></div>
          </li>
        )
      })}
    </ul>
  )
}

function TodayMovements({ rows }: { rows: Movement[] }) {
  if (rows.length === 0) return <Empty title="Nothing has moved today yet">Purchases, receipts, issues and returns of today show up here.</Empty>
  return (
    <div className="overflow-x-auto px-2 pb-3">
      <table className="w-full min-w-[640px] text-left">
        <thead className="text-xs text-muted">
          <tr className="border-b border-line">{['Time', 'Item', 'Store', 'Movement', 'Quantity', 'Document'].map((h) => <th key={h} className={cn('px-3 py-2 font-semibold', h === 'Quantity' && 'text-right')}>{h}</th>)}</tr>
        </thead>
        <tbody>
          {rows.map((m, i) => (
            <tr key={i} className="border-b border-line/60 last:border-0">
              <td className="px-3 py-2 whitespace-nowrap text-muted">{new Date(m.postedAt).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })}</td>
              <td className="px-3 py-2 font-semibold text-ink">{m.itemName}</td>
              <td className="px-3 py-2">{m.storeName}</td>
              <td className="px-3 py-2"><Badge tone={m.condition === 'Damaged' ? 'damaged' : m.quantity > 0 ? 'good' : 'transit'}>{humanize(m.movementType)}</Badge></td>
              <td className="num px-3 py-2 text-right whitespace-nowrap"><b className={m.quantity > 0 ? 'text-good' : 'text-damaged'}>{m.quantity > 0 ? '+' : '−'}{fmtQty(Math.abs(m.quantity))}</b> <span className="text-xs text-muted">{m.unitName}</span></td>
              <td className="px-3 py-2 whitespace-nowrap">{m.documentNo}<span className="block text-xs text-muted">{m.postedByName}</span></td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

interface Todo { label: string; count: number; to: string; icon: LucideIcon }

function Waiting({ todo }: { todo: Todo[] }) {
  const total = todo.reduce((sum, t) => sum + t.count, 0)
  return (
    <Panel title="Waiting for you" note={total > 0 ? plural(total, 'task') : 'Nothing to do'}>
      {todo.length === 0 ? (
        <div className="flex flex-1 flex-col items-center justify-center gap-2 px-6 pt-2 pb-8 text-center">
          <CheckCircle2 className="size-9 text-good" />
          <p className="font-semibold text-ink">All done</p>
        </div>
      ) : (
        <ul className="space-y-1 px-3 pb-3">{todo.map(({ label, count: n, to, icon: Icon }) => (
          <li key={label}>
            <Link to={to} className="flex items-center gap-3 rounded-xl px-3 py-2 hover:bg-canvas">
              <span className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-brand-soft text-brand-dark"><Icon className="size-[18px]" /></span>
              <span className="min-w-0 flex-1 font-medium text-ink">{label}</span>
              <span className="text-lg font-bold text-ink">{n}</span><ChevronRight className="size-4 text-muted" />
            </Link>
          </li>
        ))}</ul>
      )}
    </Panel>
  )
}

function LowStock({ d }: { d: Dashboard }) {
  if (d.lowStock.length === 0) return <Empty title="All items are above their minimum">Set a minimum stock on items to be warned here.</Empty>
  return (
    <ul className="px-5 pb-4">{d.lowStock.map((i) => (
      <li key={i.itemId} className="border-t border-line/70 py-2.5 first:border-0 first:pt-0">
        <div className="flex items-baseline justify-between gap-4">
          <span className="min-w-0 truncate font-semibold text-ink">{i.itemName}</span>
          <span className="num text-[13px] whitespace-nowrap"><b className="text-damaged">{fmtQty(i.available)}</b> / {fmtQty(i.minimumStock)} {i.unitName}</span>
        </div>
        <div className="mt-1.5 h-1.5 rounded-full bg-damaged-soft"><div className="h-full rounded-full bg-damaged" style={{ width: `${Math.min(100, (i.available / i.minimumStock) * 100)}%` }} /></div>
      </li>
    ))}</ul>
  )
}

/**
 * Lays out however many cards the user may see with no hole on a wide screen: up to max in one row, otherwise
 * rows of three or four, and a short last row is widened to the full width.
 */
function Fill({ items, gap, max = 5 }: { items: ReactNode[]; gap: string; max?: number }) {
  const shown = items.filter(Boolean)
  const n = shown.length
  const cols = n <= max ? n : max >= 4 && (n % 4 === 0 || n % 4 === 3) ? 4 : 3
  const rest = n % cols
  return (
    <div className={cn('grid', gap, n > 1 && 'sm:grid-cols-2', 'xl:[grid-template-columns:repeat(var(--cols),minmax(0,1fr))]')} style={{ '--cols': cols } as CSSProperties}>
      {shown.map((item, i) => {
        // The last row on a wide screen, and an odd last card on a tablet, take the space left over.
        const span = rest > 0 && i >= n - rest ? Math.floor(cols / rest) + (i === n - 1 ? cols % rest : 0) : 1
        const oddLast = n > 1 && n % 2 === 1 && i === n - 1
        return <div key={i} className={cn('grid min-w-0', oddLast && 'sm:col-span-2', 'xl:col-span-(--span)')} style={{ '--span': span } as CSSProperties}>{item}</div>
      })}
    </div>
  )
}

// ============= PAGE =============

export function DashboardPage() {
  const { can, user } = usePermissions()
  if (!can('DASHBOARD')) return (
    <>
      <PageHeader title={`Welcome, ${user?.fullName ?? user?.username}`} />
      <Card className="border-black"><Empty title="Choose a page from the menu">Your role does not include the dashboard figures.</Empty></Card>
    </>
  )
  return <DashboardContent />
}

function DashboardContent() {
  const { can, user } = usePermissions()
  const [period, setPeriod] = useState<Period>(() => (localStorage.getItem('dashboard-period') as Period | null) ?? 'month')
  const choose = (p: Period) => { setPeriod(p); try { localStorage.setItem('dashboard-period', p) } catch { /* private mode */ } }
  const query = useGet<Dashboard>('/dashboard', { period }, 60_000)
  return (
    <div className="relative isolate">
      {/* The office photo behind the figures, under a white veil; it stays put while the page scrolls. */}
      <div aria-hidden className="pointer-events-none fixed inset-0 -z-10 bg-cover bg-center print:hidden"
        style={{ backgroundImage: `linear-gradient(135deg, rgb(255 255 255 / 0.88), rgb(255 255 255 / 0.88)), url(${office})` }} />
      <PageHeader title={`Welcome, ${user?.fullName ?? user?.username}`} description="Everything at a glance"
        actions={<>
          <label className="flex items-center gap-2 text-[13px] font-semibold text-muted">
            <span className="max-sm:hidden">Show</span>
            <Select aria-label="Period" className="w-40" value={period} onChange={(e) => choose(e.target.value as Period)}>
              {Object.entries(periods).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
            </Select>
          </label>
          {can('STOCK_ISSUE', 'CREATE') && <LinkButton variant="outline" to={`${R.STOCK_ISSUES}/new`} icon={<ArrowRightLeft className="size-4" />}>New stock issue</LinkButton>}
          {can('PURCHASE', 'CREATE') && <LinkButton to={`${R.PURCHASES}/new`} icon={<Plus className="size-4" />}>New purchase</LinkButton>}
        </>} />
      <Loaded query={query}>{(d) => <Figures d={d} period={period} />}</Loaded>
    </div>
  )
}

const gradients = {
  orange: 'linear-gradient(135deg,#f76707,#d9480f)',
  blue: 'linear-gradient(135deg,#1c7ed6,#1864ab)',
  green: 'linear-gradient(135deg,#2f9e44,#2b8a3e)',
  teal: 'linear-gradient(135deg,#0c8599,#0b7285)',
  slate: 'linear-gradient(135deg,#495057,#343a40)',
  navy: 'linear-gradient(135deg,#1e3a8a,#172554)',
  magenta: 'linear-gradient(135deg,#d6336c,#a61e4d)',
  purple: 'linear-gradient(135deg,#7048e8,#5f3dc4)',
}

function Figures({ d, period }: { d: Dashboard; period: Period }) {
  const { can } = usePermissions()
  const a = d.activity
  const label = periods[period]
  const main = d.stores.find((s) => s.type === 'Main')
  const subs = d.stores.filter((s) => s.type === 'Sub')
  const subValue = subs.reduce((s, x) => s + x.value, 0)
  const damaged = d.stores.reduce((s, x) => s + x.damagedValue, 0)
  const transit = d.inTransitValue ?? 0
  const totalValue = (main?.value ?? 0) + subValue + transit
  const flow = (list: Flow[], ...kinds: FlowKind[]) => list.filter((f) => kinds.includes(f.kind))
  const sumOf = (list: Flow[], key: 'value' | 'documents' | 'lines') => list.reduce((s, f) => s + f[key], 0)
  const inToday = flow(a.today, 'purchased', 'received', 'returned')
  const outToday = flow(a.today, 'issued', 'distributed', 'sentBack')

  const todo: Todo[] = [
    { label: 'Purchases to approve', count: d.pending.purchases, to: `${R.APPROVALS}?tab=purchases`, icon: ClipboardCheck },
    { label: 'Stock issues to approve', count: d.pending.stockIssues, to: `${R.APPROVALS}?tab=stock-issues`, icon: ClipboardCheck },
    { label: 'Distributions to approve', count: d.pending.distributions, to: `${R.APPROVALS}?tab=distributions`, icon: ClipboardCheck },
    { label: 'Deliveries to confirm', count: d.pending.receipts, to: R.RECEIVING, icon: Truck },
    { label: 'Open shortages', count: d.openShortages ?? 0, to: R.SHORTAGES, icon: TrendingDown },
    { label: 'Purchases returned to you', count: d.purchases?.returnedCount ?? 0, to: `${R.PURCHASES}?status=Returned`, icon: ShoppingCart },
  ].filter((t) => t.count > 0)

  const cards = [
    d.stores.length > 0 && <Kpi key="stock" title="Stock value" period="Right now" value={tk(totalValue)} gradient={gradients.orange} icon={Warehouse} to={main ? R.MAIN_STORE : R.SUB_STORES}
      parts={[...(main ? [{ label: 'Main store', value: tk(main.value) }] : []), ...(subs.length ? [{ label: 'Sub-stores', value: tk(subValue) }] : []), ...(d.inTransitValue !== null ? [{ label: 'In transit', value: tk(transit) }] : []), { label: 'Damaged', value: tk(damaged) }].slice(0, 4)} />,
    a.purchases && <Kpi key="pur" title="Purchases" period={label} value={String(a.purchases.total)} gradient={gradients.blue} icon={ShoppingCart} to={R.PURCHASES}
      parts={[{ label: 'Approved', value: count(a.purchases, 'Approved') }, { label: 'Pending', value: count(a.purchases, 'Submitted') }, { label: 'Draft', value: count(a.purchases, 'Draft', 'Returned') }]} />,
    a.stockIssues && <Kpi key="iss" title="Stock issues" period={label} value={String(a.stockIssues.total)} gradient={gradients.green} icon={ArrowRightLeft} to={R.STOCK_ISSUES}
      parts={[{ label: 'Transit', value: count(a.stockIssues, 'Dispatched', 'PartiallyReceived') }, { label: 'Received', value: count(a.stockIssues, 'Received') }, { label: 'Approval', value: a.stockIssues.waiting }]} />,
    a.distributions && <Kpi key="dst" title="Distributions" period={label} value={String(a.distributions.total)} gradient={gradients.teal} icon={Send} to={R.DISTRIBUTIONS}
      parts={[{ label: 'Given', value: count(a.distributions, 'Dispatched', 'PartiallyReceived', 'Received') }, { label: 'Confirmed', value: count(a.distributions, 'Received') }, { label: 'Draft', value: count(a.distributions, 'Draft', 'Returned') }]} />,
    a.returns && <Kpi key="ret" title="Returns" period={label} value={String(a.returns.total)} gradient={gradients.slate} icon={Undo2} to={R.RETURNS}
      parts={[{ label: 'Sub-store', value: count(a.returns, 'SubStore') }, { label: 'People', value: count(a.returns, 'User', 'Department') }, { label: 'Outside', value: count(a.returns, 'External') }]} />,
    d.stores.length > 0 && <Kpi key="in" title="Received today" period={fmtDate(today())} value={tk(sumOf(inToday, 'value'))} gradient={gradients.navy} icon={ArrowDownToLine}
      parts={[{ label: 'Purchase', value: sumOf(flow(a.today, 'purchased'), 'documents') }, { label: 'Issue', value: sumOf(flow(a.today, 'received'), 'documents') }, { label: 'Return', value: sumOf(flow(a.today, 'returned'), 'documents') }]} />,
    d.stores.length > 0 && <Kpi key="out" title="Issued today" period={fmtDate(today())} value={tk(sumOf(outToday, 'value'))} gradient={gradients.magenta} icon={ArrowUpFromLine}
      parts={[{ label: 'Sub-store', value: sumOf(flow(a.today, 'issued'), 'documents') }, { label: 'People', value: sumOf(flow(a.today, 'distributed'), 'documents') }, { label: 'Sent back', value: sumOf(flow(a.today, 'sentBack'), 'documents') }]} />,
    <Kpi key="alert" title="Needs attention" period="Right now" value={String(todo.reduce((s, t) => s + t.count, 0) + d.lowStockCount)} gradient={gradients.purple} icon={AlertTriangle}
      parts={[{ label: 'Low stock', value: d.lowStockCount }, { label: 'Confirm', value: d.pending.receipts }, { label: 'Shortage', value: d.openShortages ?? 0 }]} />,
  ].filter(Boolean)

  const storeParts = [
    ...(main ? [{ label: 'Main store', value: main.value, color: '#1c7ed6', to: R.MAIN_STORE }] : []),
    ...subs.map((s, i) => ({ label: s.storeName, value: s.value, color: ['#2f9e44', '#0ca678', '#f59f00', '#7048e8', '#d6336c', '#15aabf', '#82c91e'][i % 7], to: `${R.SUB_STORES}?store=${s.storeId}` })),
    ...(d.inTransitValue !== null ? [{ label: 'In transit', value: transit, color: '#e8590c', to: R.STOCK_ISSUES }] : []),
  ]
  const statusColors: Record<string, string> = { Draft: '#adb5bd', Submitted: '#f59f00', Returned: '#fab005', Approved: '#1c7ed6', Rejected: '#c2255c', Dispatched: '#e8590c', PartiallyReceived: '#7048e8', Received: '#2f9e44' }
  const issueParts = (a.stockIssues?.statuses ?? []).map((s) => ({ label: humanize(s.status), value: s.count, color: statusColors[s.status] ?? '#868e96' }))
  const categoryColors = ['#1c7ed6', '#2f9e44', '#f59f00', '#7048e8', '#d6336c', '#15aabf']
  const days = a.days.map((x, i) => ({ key: x.date, label: new Date(`${x.date}T00:00:00`).toLocaleDateString('en-GB', { day: '2-digit', month: 'short' }), short: x.date.slice(8), strong: i === a.days.length - 1, values: [x.in, x.out] }))

  return (
    <div className="space-y-5">
      <Fill gap="gap-4" items={cards} />

      {d.stores.length > 0 && (
        <div className="grid gap-5 xl:grid-cols-[minmax(0,1.7fr)_minmax(0,1fr)]">
          <Panel title="Stock in and out" note="Value per day, last 14 days, in the stores you can see">
            <Bars groups={days} series={[{ label: 'In', color: '#2f9e44' }, { label: 'Out', color: '#e8590c' }]} />
          </Panel>
          <Panel title="Where the stock is" note="Value right now"><Donut parts={storeParts} center="Total" /></Panel>
        </div>
      )}

      <Fill gap="gap-5" max={3} items={[
        d.stores.length > 0 && <Panel key="flow" title="Movement" note={`${label}, by kind`}><FlowBars flows={a.period} /></Panel>,
        a.stockIssues && <Panel key="iss" title="Stock issue vouchers" note={`${label}, by status`}><Donut parts={issueParts} center="Vouchers" money={false} /></Panel>,
        main && <Panel key="cat" title="Main store by category" note="Value right now"><Donut parts={d.mainStoreCategories.map((c, i) => ({ label: c.categoryName, value: c.value, color: categoryColors[i % categoryColors.length] }))} center="Main store" /></Panel>,
        <Waiting key="todo" todo={todo} />,
        d.purchases && <Panel key="pur" title="Approved purchases" note="By month, last six months">
          <Bars height="h-52" series={[{ label: 'Approved', color: '#1c7ed6' }]} groups={d.purchases.months.map((m, i) => ({ key: m.month, label: monthName(m.month), strong: i === d.purchases!.months.length - 1, values: [m.amount] }))} />
        </Panel>,
      ]} />

      <div className={cn('grid gap-5', main && 'xl:grid-cols-[minmax(0,1.7fr)_minmax(0,1fr)]')}>
        {d.stores.length > 0 && <Panel title="Today's movements" note="Latest first" actions={<Link to={R.LEDGER} className="text-[13px] font-semibold text-brand hover:underline">Open stock ledger</Link>}><TodayMovements rows={a.todayMovements} /></Panel>}
        {main && <Panel title="Low stock" note={`${d.lowStockCount} at or below minimum`} actions={d.lowStockCount > d.lowStock.length && <Link className="text-[13px] font-semibold text-brand hover:underline" to={`${R.MAIN_STORE}?low=1`}>See all</Link>}><LowStock d={d} /></Panel>}
      </div>
      {!can('MAIN_STORE') && d.stores.length === 0 && <Card className="border-black"><Empty title="No store figures for your role" /></Card>}
    </div>
  )
}
