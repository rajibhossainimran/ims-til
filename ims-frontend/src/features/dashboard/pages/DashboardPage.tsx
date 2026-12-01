import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import {
  ArrowRightLeft, CheckCircle2, ChevronRight, ClipboardCheck, PackageX, Plus, ShoppingCart, TrendingDown, Truck, type LucideIcon,
} from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'
import { LinkButton } from '@/components/ui/button'
import { Card, Empty, Loaded, PageHeader } from '@/components/ui/display'
import { useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { cn, fmtCompact, fmtDate, fmtMoney, fmtQty, today } from '@/shared/lib/utils'
import type { Dashboard } from '../types'

const monthName = (month: string, style: 'short' | 'long' = 'short') => new Date(`${month}-01T00:00:00`).toLocaleDateString('en-GB', { month: style })
const plural = (count: number, word: string) => `${count} ${count === 1 ? word : `${word}s`}`

function Panel({ title, note, children, className }: { title: string; note?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <section className={cn('flex min-w-0 flex-col rounded-2xl border border-line bg-white', className)}>
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-0.5 px-6 pt-5 pb-4">
        <h2 className="text-base font-bold text-ink">{title}</h2>
        {note && <span className="text-[13px] text-muted">{note}</span>}
      </div>
      {children}
    </section>
  )
}

interface Part { label: string; note: string; value: number; color: string; to: string }

/** The one headline figure, and where that stock is. */
function StockHero({ parts }: { parts: Part[] }) {
  const total = parts.reduce((sum, p) => sum + p.value, 0)
  return (
    <section className="flex min-w-0 flex-col justify-between gap-7 rounded-2xl bg-ink p-6 text-white sm:p-7">
      <div>
        <h2 className="text-[15px] text-white/75">Total stock value</h2>
        <p className="mt-1 text-4xl font-bold tracking-tight sm:text-5xl"><span className="mr-2 font-semibold text-white/60">৳</span>{fmtMoney(total)}</p>
        {total === 0 && <p className="mt-2 text-white/75">No stock yet. Stock is added when a purchase is approved.</p>}
      </div>
      <div>
        <div className="flex h-3.5 gap-0.5 overflow-hidden rounded-full bg-ink-2" aria-hidden="true">
          {parts.filter((p) => p.value > 0).map((p) => (
            <div key={p.label} title={`${p.label}: ৳ ${fmtMoney(p.value)}`} style={{ flexGrow: p.value / total, flexBasis: 0, minWidth: 4, background: p.color }} />
          ))}
        </div>
        <div className="mt-4 grid gap-x-3 gap-y-1 sm:grid-cols-3">
          {parts.map((p) => (
            <Link key={p.label} to={p.to} className="-mx-2 rounded-xl px-2 py-2 hover:bg-ink-2 focus-visible:outline-white">
              <span className="flex items-center gap-2 text-white/75"><span className="size-2.5 rounded-full" style={{ background: p.color }} />{p.label}</span>
              <span className="mt-1 block text-xl font-bold">৳ {fmtCompact(p.value)}
                {total > 0 && <span className="ml-2 text-sm font-medium text-white/65">{p.value > 0 && p.value / total < 0.01 ? '<1' : Math.round((p.value / total) * 100)}%</span>}
              </span>
              <span className="block text-[13px] text-white/65">{p.note}</span>
            </Link>
          ))}
        </div>
      </div>
    </section>
  )
}

interface Todo { label: string; count: number; to: string; icon: LucideIcon }

function Waiting({ todo }: { todo: Todo[] }) {
  const count = todo.reduce((sum, t) => sum + t.count, 0)
  return (
    <Panel title="Waiting for you" note={count > 0 && plural(count, 'task')}>
      {todo.length === 0 ? (
        <div className="flex flex-1 flex-col items-center justify-center gap-2 px-6 pt-4 pb-10 text-center">
          <CheckCircle2 className="size-9 text-good" />
          <p className="font-semibold text-ink">All done</p>
          <p className="text-muted">Nothing is waiting for you.</p>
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

function Tile({ label, value, note, icon: Icon, tone, to }: { label: string; value: string; note: string; icon: LucideIcon; tone: string; to?: string }) {
  const body = (
    <>
      <span className={cn('flex size-11 shrink-0 items-center justify-center rounded-xl', tone)}><Icon className="size-5" /></span>
      <span className="min-w-0">
        <span className="block text-[13px] text-muted">{label}</span>
        <span className="block text-2xl leading-tight font-bold tracking-tight text-ink">{value}</span>
        <span className="block text-[13px] text-muted">{note}</span>
      </span>
    </>
  )
  const className = 'flex min-w-0 items-start gap-4 rounded-2xl border border-line bg-white p-5 max-sm:flex-col max-sm:gap-3 max-sm:p-4'
  return to ? <Link to={to} className={cn(className, 'hover:border-brand')}>{body}</Link> : <div className={className}>{body}</div>
}

/** Round axis steps: 1, 2, 2.5 or 5 times a power of ten. */
function axis(max: number) {
  const raw = Math.max(max, 1) / 4
  const power = 10 ** Math.floor(Math.log10(raw))
  const step = [1, 2, 2.5, 5, 10].map((n) => n * power).find((n) => n >= raw)!
  const count = Math.max(1, Math.ceil(max / step))
  return Array.from({ length: count + 1 }, (_, i) => i * step)
}

function Months({ months }: { months: { month: string; amount: number }[] }) {
  const max = Math.max(...months.map((m) => m.amount))
  if (max <= 0) return <Empty title="No approved purchases in these six months" />
  const ticks = axis(max)
  const top = ticks[ticks.length - 1]
  return (
    <div className="px-6 pb-5">
      <div className="relative h-60 pt-6">
        <div className="absolute inset-x-0 top-6 bottom-0" aria-hidden="true">
          {ticks.map((t) => (
            <div key={t} className={cn('absolute inset-x-0 border-t', t === 0 ? 'border-muted/50' : 'border-line')} style={{ bottom: `${(t / top) * 100}%` }}>
              <span className="absolute left-0 w-16 -translate-y-1/2 bg-white pr-2 text-xs text-muted">{fmtCompact(t).replace('.00', '')}</span>
            </div>
          ))}
        </div>
        <div className="relative ml-16 flex h-full items-end">
          {months.map((m, i) => (
            <div key={m.month} tabIndex={0} role="img" aria-label={`${monthName(m.month, 'long')}: ৳ ${fmtMoney(m.amount)}`} className="group relative flex h-full flex-1 flex-col items-center justify-end rounded-lg">
              {m.amount > 0 && <span className={cn('mb-1 text-xs font-semibold whitespace-nowrap text-ink', m.amount < max && i < months.length - 1 && 'max-sm:hidden')}>{fmtCompact(m.amount)}</span>}
              <div className={cn('w-3/5 max-w-12 shrink-0 rounded-t-md', i === months.length - 1 ? 'bg-brand' : 'bg-[#8fc3ea]')}
                style={{ height: `${(m.amount / top) * 100}%`, minHeight: m.amount > 0 ? 3 : 0 }} />
              <span className={cn('pointer-events-none invisible absolute bottom-full z-10 -mb-5 rounded-lg bg-ink px-3 py-1.5 text-xs whitespace-nowrap text-white group-hover:visible group-focus-visible:visible', i < 2 ? 'left-0' : i > 3 && 'right-0')}>
                {monthName(m.month, 'long')} <b className="ml-1">৳ {fmtMoney(m.amount)}</b>
              </span>
            </div>
          ))}
        </div>
      </div>
      <div className="mt-2 ml-16 flex text-[13px]" aria-hidden="true">
        {months.map((m, i) => <span key={m.month} className={cn('flex-1 text-center', i === months.length - 1 ? 'font-bold text-ink' : 'text-muted')}>{monthName(m.month)}</span>)}
      </div>
    </div>
  )
}

function Categories({ rows }: { rows: { categoryName: string; value: number }[] }) {
  const sorted = [...rows].sort((a, b) => b.value - a.value)
  const max = Math.max(...sorted.map((r) => r.value), 1)
  if (sorted.length === 0) return <Empty title="No categories yet" />
  return (
    <ul className="flex flex-1 flex-col justify-around gap-5 px-6 pb-6">{sorted.map((r) => (
      <li key={r.categoryName}>
        <div className="mb-2 flex items-baseline justify-between gap-3"><span className="truncate font-semibold text-ink">{r.categoryName}</span><span className="num text-ink">৳ {fmtMoney(r.value)}</span></div>
        <div className="h-2.5 rounded-full bg-brand-soft"><div className="h-full rounded-full bg-brand" style={{ width: `${(r.value / max) * 100}%`, minWidth: r.value > 0 ? 6 : 0 }} /></div>
      </li>
    ))}</ul>
  )
}

function SubStores({ stores }: { stores: Dashboard['stores'] }) {
  const max = Math.max(...stores.map((s) => s.value), 1)
  return (
    <ul className="px-3 pb-3">{stores.map((s) => (
      <li key={s.storeId}>
        <Link to={`${R.SUB_STORES}?store=${s.storeId}`} className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-5 gap-y-2 rounded-xl px-3 py-2.5 hover:bg-canvas">
          <span className="min-w-0">
            <span className="block truncate font-semibold text-ink">{s.storeName}</span>
            <span className="text-[13px] text-muted">{plural(s.itemCount, 'item')}{s.damagedValue > 0 && <span className="text-damaged">, damaged ৳ {fmtMoney(s.damagedValue)}</span>}</span>
          </span>
          <span className="order-last col-span-2 h-2 rounded-full bg-good-soft"><span className="block h-full rounded-full bg-good" style={{ width: `${(s.value / max) * 100}%`, minWidth: s.value > 0 ? 6 : 0 }} /></span>
          <span className="num font-semibold text-ink">৳ {fmtMoney(s.value)}</span>
        </Link>
      </li>
    ))}</ul>
  )
}

function LowStock({ items }: { items: Dashboard['lowStock'] }) {
  if (items.length === 0) return <Empty title="All items are above their minimum">Set a minimum stock on items to be warned here.</Empty>
  return (
    <ul className="px-6 pb-4">{items.map((i) => (
      <li key={i.itemId} className="border-t border-line/70 py-2.5 first:border-0 first:pt-0">
        <div className="flex items-baseline justify-between gap-4">
          <span className="min-w-0 truncate font-semibold text-ink">{i.itemName} <span className="text-xs font-normal text-muted">{i.sku}</span></span>
          <span className="num"><b className="text-damaged">{fmtQty(i.available)}</b> of {fmtQty(i.minimumStock)} {i.unitName}</span>
        </div>
        <div className="mt-1.5 h-1.5 rounded-full bg-damaged-soft"><div className="h-full rounded-full bg-damaged" style={{ width: `${Math.min(100, (i.available / i.minimumStock) * 100)}%` }} /></div>
      </li>
    ))}</ul>
  )
}

export function DashboardPage() {
  const { can, user } = usePermissions()
  if (!can('DASHBOARD')) return (
    <>
      <PageHeader title={`Welcome, ${user?.fullName ?? user?.username}`} />
      <Card><Empty title="Choose a page from the menu">Your role does not include the dashboard figures.</Empty></Card>
    </>
  )
  return <DashboardContent />
}

function DashboardContent() {
  const { can, user } = usePermissions()
  const query = useGet<Dashboard>('/dashboard')
  return (
    <>
      <PageHeader title={`Welcome, ${user?.fullName ?? user?.username}`} description={`Stock overview for ${fmtDate(today())}`}
        actions={<>
          {can('STOCK_ISSUE', 'CREATE') && <LinkButton variant="outline" to={`${R.STOCK_ISSUES}/new`} icon={<ArrowRightLeft className="size-4" />}>New stock issue</LinkButton>}
          {can('PURCHASE', 'CREATE') && <LinkButton to={`${R.PURCHASES}/new`} icon={<Plus className="size-4" />}>New purchase</LinkButton>}
        </>} />
      <Loaded query={query}>{(d) => <Figures d={d} />}</Loaded>
    </>
  )
}

function Figures({ d }: { d: Dashboard }) {
  const { can } = usePermissions()
  const main = d.stores.find((s) => s.type === 'Main')
  const subs = d.stores.filter((s) => s.type === 'Sub')
  const sum = (pick: (s: Dashboard['stores'][number]) => number, list = d.stores) => list.reduce((total, s) => total + pick(s), 0)
  const damaged = sum((s) => s.damagedValue)
  const thisMonth = d.purchases?.months.at(-1)
  const lastMonth = d.purchases?.months.at(-2)

  const parts: Part[] = []
  if (main) parts.push({ label: 'Main store', note: `${plural(main.itemCount, 'item')} in stock`, value: main.value, color: '#3d9fe0', to: R.MAIN_STORE })
  if (main && d.inTransitValue !== null) parts.push({ label: 'In transit', note: 'On the way to sub-stores', value: d.inTransitValue, color: '#d48a1f', to: R.STOCK_ISSUES })
  if (subs.length > 0) parts.push({ label: 'Sub-stores', note: plural(subs.length, 'sub-store'), value: sum((s) => s.value, subs), color: '#22b577', to: R.SUB_STORES })

  const todo: Todo[] = [
    { label: 'Purchases to approve', count: d.pending.purchases, to: `${R.APPROVALS}?tab=purchases`, icon: ClipboardCheck },
    { label: 'Stock issues to approve', count: d.pending.stockIssues, to: `${R.APPROVALS}?tab=stock-issues`, icon: ClipboardCheck },
    { label: 'Distributions to approve', count: d.pending.distributions, to: `${R.APPROVALS}?tab=distributions`, icon: ClipboardCheck },
    { label: 'Deliveries to confirm', count: d.pending.receipts, to: R.RECEIVING, icon: Truck },
    { label: 'Open shortages', count: d.openShortages ?? 0, to: R.SHORTAGES, icon: TrendingDown },
    { label: 'Purchases returned for correction', count: d.purchases?.returnedCount ?? 0, to: `${R.PURCHASES}?status=Returned`, icon: ShoppingCart },
  ].filter((t) => t.count > 0)

  const quiet = 'bg-good-soft text-good'
  const tiles = [
    main && <Tile key="low" label="Low stock items" value={String(d.lowStockCount)} note="At or below minimum" icon={TrendingDown} tone={d.lowStockCount > 0 ? 'bg-damaged-soft text-damaged' : quiet} to={`${R.MAIN_STORE}?low=1`} />,
    main && <Tile key="damaged" label="Damaged stock" value={`৳ ${fmtCompact(damaged)}`} note="Not in the total above" icon={PackageX} tone={damaged > 0 ? 'bg-damaged-soft text-damaged' : quiet} to={can('DAMAGED_STOCK') ? R.DAMAGED : undefined} />,
    thisMonth && <Tile key="month" label={`Purchased in ${monthName(thisMonth.month, 'long')}`} value={`৳ ${fmtCompact(thisMonth.amount)}`} note={lastMonth ? `${monthName(lastMonth.month, 'long')}: ৳ ${fmtCompact(lastMonth.amount)}` : 'Approved purchases'} icon={ShoppingCart} tone="bg-brand-soft text-brand-dark" to={R.PURCHASES} />,
    d.purchases && <Tile key="wait" label="Purchases in approval" value={String(d.purchases.submittedCount)} note={plural(d.purchases.draftCount, 'draft')} icon={ClipboardCheck} tone={d.purchases.submittedCount > 0 ? 'bg-transit-soft text-transit' : quiet} to={`${R.PURCHASES}?status=Submitted`} />,
  ].filter(Boolean)

  return (
    <div className="space-y-5">
      <div className={cn('grid gap-5', parts.length > 0 && 'xl:grid-cols-[minmax(0,1.9fr)_minmax(0,1fr)]')}>
        {parts.length > 0 && <StockHero parts={parts} />}
        <Waiting todo={todo} />
      </div>
      {tiles.length > 0 && <div className={cn('grid grid-cols-2 gap-3 sm:gap-5', tiles.length === 4 && 'xl:grid-cols-4')}>{tiles}</div>}
      {(d.purchases || main) && <div className={cn('grid gap-5', d.purchases && main && 'lg:grid-cols-[minmax(0,1.6fr)_minmax(0,1fr)] xl:grid-cols-[minmax(0,1.9fr)_minmax(0,1fr)]')}>
        {d.purchases && <Panel title="Approved purchases by month" note="৳, last six months"><Months months={d.purchases.months} /></Panel>}
        {main && <Panel title="Main store value by category"><Categories rows={d.mainStoreCategories} /></Panel>}
      </div>}
      {(subs.length > 0 || main) && <div className={cn('grid gap-5', subs.length > 0 && main && 'lg:grid-cols-2')}>
        {subs.length > 0 && <Panel title="Sub-store stock value"><SubStores stores={subs} /></Panel>}
        {main && <Panel title="Low stock" note={d.lowStockCount > d.lowStock.length && <Link className="font-semibold text-brand hover:underline" to={`${R.MAIN_STORE}?low=1`}>See all {d.lowStockCount}</Link>}><LowStock items={d.lowStock} /></Panel>}
      </div>}
    </div>
  )
}
