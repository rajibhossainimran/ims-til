import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { FileSpreadsheet, Info } from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'
import { PrintButton, PrintHeader } from '@/components/common/Print'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Badge, Card, Empty, Loaded, PageHeader, Pagination, Table } from '@/components/ui/display'
import { Checkbox, Input, Picker, SearchInput, Select } from '@/components/ui/form'
import { storeLabel, useAction, useDebounced, useGet, useLookups } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { exportExcel } from '@/shared/lib/export'
import { clean, cn, fmtDate, fmtDateTime, fmtMoney, fmtPrice, fmtQty, humanize } from '@/shared/lib/utils'
import type { Paged } from '@/shared/types'
import { usePageSize } from '@/hooks/usePageSize'

interface StockItem {
  itemId: number; sku: string; itemName: string; categoryName: string; unitName: string
  available: number; damaged: number; reserved: number; value: number; minimumStock: number; isLow: boolean
}
interface Lot {
  lotId: number; lotNo: string; source: string; purchaseId: number | null; purchaseReferenceNo: string | null; supplierName: string | null
  receivedDate: string; unitCost: number; batchNo: string | null; expiryDate: string | null; available: number; damaged: number; value: number
}
interface LedgerRow {
  id: number; postedAt: string; sku: string; itemName: string; lotNo: string; condition: string; movementType: string
  quantity: number; lotBalanceAfter: number; itemBalanceAfter: number; party: string | null; documentNo: string; postedByName: string | null; remarks: string | null
  documentKind: DocumentKind | null; documentId: number | null
}
type DocumentKind = 'purchase' | 'projectPurchase' | 'issue' | 'distribution' | 'projectDistribution' | 'receipt' | 'return'

/** The page each kind of document opens on; a receipt opens the receiver's view of its voucher. */
const documentRoutes: Record<DocumentKind, string> = {
  purchase: R.PURCHASES, projectPurchase: R.PROJECT_PURCHASES, issue: R.STOCK_ISSUES, distribution: R.DISTRIBUTIONS,
  projectDistribution: R.PROJECT_DISTRIBUTIONS, receipt: R.RECEIVING, return: R.RETURNS,
}

const LEDGER_PAGE_SIZES = [100, 200, 300, 500]

/** Stores the user may open. */
function useMyStores() {
  const { can, user } = usePermissions()
  const { stores } = useLookups()
  return stores.filter((s) => s.type === 'Main' ? can('MAIN_STORE') : s.type === 'Project' ? can('PROJECT')
    : can('SUB_STORE', 'VIEW_ALL') || (can('SUB_STORE') && user?.storeIds.includes(s.id)))
}

export function MainStorePage() {
  const { stores } = useLookups()
  const main = stores.find((s) => s.type === 'Main')
  return (
    <>
      <PageHeader title="Main store" description="Stock by item. Open the details of an item to see its batches and prices." />
      {main && <StoreStock storeId={main.id} storeName={main.name} isMain />}
    </>
  )
}

/**
 * One tab per sub-store. A sub-store divided into zones (Dhaka Cantonment) holds no stock of its own:
 * its tab shows a zone dropdown and the stock of the chosen zone.
 */
export function SubStoresPage() {
  const [params, setParams] = useSearchParams()
  const { stores } = useLookups()
  const mine = useMyStores().filter((s) => s.type === 'Sub')
  const tabs = stores.filter((s) => s.type === 'Sub' && !s.parentStoreId && mine.some((m) => m.id === s.id || m.parentStoreId === s.id))
  const current = tabs.find((s) => String(s.id) === params.get('store')) ?? tabs[0]
  const isGroup = !!current && stores.some((z) => z.parentStoreId === current.id)
  const zones = isGroup ? mine.filter((z) => z.parentStoreId === current.id).sort((a, b) => a.code.localeCompare(b.code)) : []
  const zone = zones.find((z) => String(z.id) === params.get('zone')) ?? zones[0]
  const shown = isGroup ? zone : current
  return (
    <>
      <PageHeader title="Sub-stores" description="Stock of each sub-store, item by item. A sub-store divided into zones shows the stock of the zone you choose." />
      {!current ? <Card><Empty title="No sub-store to show">You are not assigned to a sub-store, or none has been created yet.</Empty></Card> : <>
        <div className="no-print mb-4 flex flex-wrap items-center gap-2">
          {tabs.map((s) => (
            <button key={s.id} type="button" aria-pressed={s.id === current.id} onClick={() => setParams({ store: String(s.id) })}
              className={cn('rounded-lg border px-4 py-2 font-semibold', s.id === current.id ? 'border-brand bg-brand text-white' : 'border-line bg-white text-ink hover:border-brand')}>{s.name}</button>
          ))}
        </div>
        {isGroup && zones.length > 0 && (
          <div className="no-print mb-4 flex flex-wrap items-center gap-3 rounded-xl border border-line bg-white px-4 py-3">
            <label htmlFor="zone" className="font-semibold text-ink">{current.name} zone</label>
            <Select id="zone" className="w-full sm:w-96" value={zone?.id ?? ''} onChange={(e) => setParams({ store: String(current.id), zone: e.target.value })}>
              {zones.map((z, n) => <option key={z.id} value={z.id}>{n + 1}. {z.name}</option>)}
            </Select>
            <span className="text-[13px] text-muted">{zones.length} zones. Stock is issued to and returned from each zone separately.</span>
          </div>
        )}
        {!shown ? <Card><Empty title="No zone to show">You are not assigned to any zone of {current.name}.</Empty></Card>
          : <StoreStock key={shown.id} storeId={shown.id} storeName={storeLabel(stores, shown)} />}
      </>}
    </>
  )
}

export function StoreStock({ storeId, storeName, isMain }: { storeId: number; storeName: string; isMain?: boolean }) {
  const [params] = useSearchParams()
  const { categories } = useLookups()
  const [search, setSearch] = useState('')
  const [categoryId, setCategoryId] = useState('')
  // Project stock is often empty before its first purchase is received. Show the
  // catalog with zero balances there so the page is not an unexplained blank.
  const [inStockOnly, setInStockOnly] = useState(!!isMain && !params.get('low'))
  const [lowOnly, setLowOnly] = useState(!!params.get('low'))
  const [page, setPage] = useState(1)
  const [detail, setDetail] = useState<StockItem | null>(null)
  const filters = { search: useDebounced(search), categoryId, inStockOnly, lowOnly: !!isMain && lowOnly }
  const url = `/stores/${storeId}/stock`
  const query = useGet<Paged<StockItem>>(url, { ...filters, pageNumber: page })
  const byCategory = useGet<{ categoryId: number; categoryName: string; itemCount: number; value: number }[]>(`${url}/categories`)
  const exportAll = useAction(async () => {
    const rows: StockItem[] = []
    for (let n = 1, total = 1; n <= total; n++) {
      const part = await api.get<Paged<StockItem>>(url, clean({ ...filters, pageNumber: n, pageSize: 200 }))
      rows.push(...part.items)
      total = part.totalPages
    }
    await exportExcel(`stock-${storeName.toLowerCase().replace(/\s+/g, '-')}`, [
      { header: 'SKU', value: (r) => r.sku }, { header: 'Item', value: (r) => r.itemName, width: 32 }, { header: 'Category', value: (r) => r.categoryName },
      { header: 'Unit', value: (r) => r.unitName }, { header: 'Available', value: (r) => r.available }, { header: 'Damaged', value: (r) => r.damaged },
      { header: 'Value', value: (r) => r.value },
    ], rows)
  })

  return (
    <>
      <PrintHeader title={`Stock of ${storeName}`} subtitle={fmtDate(new Date().toISOString())} />
      <div className="no-print mb-5 grid gap-3 sm:grid-cols-3">
        {byCategory.data?.map((c) => (
          <button key={c.categoryId} type="button" aria-pressed={categoryId === String(c.categoryId)}
            onClick={() => { setCategoryId(categoryId === String(c.categoryId) ? '' : String(c.categoryId)); setPage(1) }}
            className={cn('rounded-xl border bg-white px-5 py-3.5 text-left hover:border-brand', categoryId === String(c.categoryId) ? 'border-brand ring-2 ring-brand/20' : 'border-line')}>
            <span className="block text-[13px] text-muted">{c.categoryName}, {c.itemCount} items</span>
            <span className="text-xl font-bold text-ink">৳ {fmtMoney(c.value)}</span>
          </button>
        ))}
      </div>
      <Card flush title={
        <div className="filters no-print flex flex-wrap items-center gap-x-4 gap-y-2 text-sm font-normal">
          <SearchInput value={search} onChange={(v) => { setSearch(v); setPage(1) }} placeholder="Search name or SKU" />
          <Select aria-label="Category" className="filter-wide w-40" value={categoryId} onChange={(e) => { setCategoryId(e.target.value); setPage(1) }}>
            <option value="">All categories</option>{categories.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </Select>
          <Checkbox label="In stock only" checked={inStockOnly} onChange={(e) => { setInStockOnly(e.target.checked); setPage(1) }} />
          {isMain && <Checkbox label="Low stock only" checked={lowOnly} onChange={(e) => { setLowOnly(e.target.checked); setPage(1) }} />}
        </div>}
        actions={<><PrintButton label="Print" /><Button variant="outline" icon={<FileSpreadsheet className="size-4" />} loading={exportAll.isPending} onClick={() => exportAll.mutate(undefined)}>Excel</Button></>}>
        <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => r.itemId} empty={<Empty title="No stock found" />} columns={[
            { header: 'Item', cell: (r) => <><span className="font-semibold text-ink">{r.itemName}</span><span className="block text-xs text-muted">{r.sku}</span></> },
            { header: 'Category', cell: (r) => <Badge>{r.categoryName}</Badge> },
            { header: 'Available', num: true, cell: (r) => <><b className={r.isLow ? 'text-damaged' : 'text-good'}>{fmtQty(r.available)}</b> {r.unitName}{r.isLow && <span className="block text-xs text-damaged">Low, minimum {fmtQty(r.minimumStock)}</span>}{r.reserved > 0 && <span className="block text-xs text-transit">+ {fmtQty(r.reserved)} reserved for approval</span>}</> },
            { header: 'Damaged', num: true, cell: (r) => (r.damaged > 0 ? <span className="font-semibold text-damaged">{fmtQty(r.damaged)}</span> : '-') },
            { header: 'Value (৳)', num: true, cell: (r) => fmtMoney(r.value) },
            { header: '', className: 'no-print w-px', cell: (r) => <Button size="sm" variant="outline" icon={<Info className="size-3.5" />} onClick={() => setDetail(r)}>Details</Button> },
          ]} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage} />
        </>}</Loaded>
      </Card>
      {detail && <ItemDetail storeId={storeId} storeName={storeName} item={detail} onClose={() => setDetail(null)} />}
    </>
  )
}

/** Batches of one item: current purchase first, previous purchases below, each at its own price. */
function ItemDetail({ storeId, storeName, item, onClose }: { storeId: number; storeName: string; item: StockItem; onClose: () => void }) {
  const [includeEmpty, setIncludeEmpty] = useState(false)
  const query = useGet<{ item: StockItem; currentPurchase: Lot[]; previousPurchases: Lot[] }>(`/stores/${storeId}/stock/items/${item.itemId}`, { includeEmpty })
  return (
    <Dialog open wide dismissable onClose={onClose} title={item.itemName} description={`${item.sku}, ${storeName}`}>
      <Loaded query={query}>{(d) => (
        <div className="space-y-6">
          <div className="grid grid-cols-2 gap-px overflow-hidden rounded-xl border border-line bg-line max-sm:*:last:col-span-2 sm:grid-cols-3">
            {[['Available', `${fmtQty(d.item.available)} ${d.item.unitName}`, 'text-good'], ['Damaged', fmtQty(d.item.damaged), d.item.damaged > 0 ? 'text-damaged' : 'text-ink'], ['Value', `৳ ${fmtMoney(d.item.value)}`, 'text-ink']].map(([l, v, c]) => (
              <div key={l} className="bg-white px-4 py-3"><p className="text-xs text-muted">{l}</p><p className={cn('text-lg font-bold', c)}>{v}</p></div>
            ))}
          </div>
          <Lots title="Current purchase" lots={d.currentPurchase} unit={d.item.unitName} />
          <Lots title="Previous purchases" lots={d.previousPurchases} unit={d.item.unitName} />
          <div className="flex flex-wrap items-center justify-between gap-3">
            <Checkbox label="Show finished batches" checked={includeEmpty} onChange={(e) => setIncludeEmpty(e.target.checked)} />
            <Link className="font-semibold text-brand hover:underline" to={`${R.LEDGER}?store=${storeId}&item=${item.itemId}`}>Open item ledger</Link>
          </div>
        </div>
      )}</Loaded>
    </Dialog>
  )
}

function Lots({ title, lots, unit }: { title: string; lots: Lot[]; unit: string }) {
  return (
    <section>
      <h3 className="mb-2 font-bold text-ink">{title}</h3>
      {lots.length === 0 ? <p className="text-muted">None in this store.</p> : (
        <ul className="space-y-2">
          {lots.map((l) => (
            <li key={l.lotId} className="grid grid-cols-[auto_minmax(0,1fr)] items-center gap-x-4 gap-y-2 rounded-xl border border-line px-4 py-3 sm:grid-cols-[auto_minmax(0,1fr)_auto]">
              <span className="rounded-lg bg-brand-soft px-3 py-2 text-center"><span className="block text-xs text-brand-dark">Price</span><b className="text-brand-dark">৳ {fmtPrice(l.unitCost)}</b></span>
              <span className="min-w-0">
                <span className="block font-semibold break-words text-ink">{l.lotNo}</span>
                <span className="block text-xs text-muted">{fmtDate(l.receivedDate)}{l.supplierName && `, ${l.supplierName}`}{!l.purchaseReferenceNo && ', opening stock'}</span>
                {l.batchNo && <span className="block text-xs">Batch {l.batchNo}{l.expiryDate && `, expires ${fmtDate(l.expiryDate)}`}</span>}
              </span>
              <span className="num max-sm:col-span-2"><b className="text-base text-good">{fmtQty(l.available)}</b> {unit}
                {l.damaged > 0 && <span className="block text-xs font-semibold text-damaged">{fmtQty(l.damaged)} damaged</span>}
                <span className="block text-xs text-muted">৳ {fmtMoney(l.value)}</span></span>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

/** "From Supplier X" for stock coming in, "To Mirpur" for stock going out. */
/** Each entry moves stock between this store and someone else: in from them, or out to them. */
const otherSide = (r: LedgerRow) => r.party ?? (r.movementType === 'DamageWrittenOff' ? 'Written off' : r.movementType === 'DamageRepaired' ? 'Damaged stock' : null)
const fromTo = (r: LedgerRow, store: string): [string | null, string | null] => (r.quantity > 0 ? [otherSide(r), store] : [store, otherSide(r)])

const movementTypes = ['Opening', 'PurchaseIn', 'IssueOut', 'DistributionOut', 'ReceiptIn', 'DamagedIn', 'ShortageReturned', 'ShortageDelivered', 'DamageRepaired', 'DamageWrittenOff', 'ReturnIn', 'ReturnOut']

export function LedgerPage() {
  const [params, setParams] = useSearchParams()
  const stores = useMyStores()
  const { items, stores: all } = useLookups()
  const storeId = Number(params.get('store')) || stores[0]?.id
  const [page, setPage] = useState(1)
  const [movementType, setMovementType] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const itemId = params.get('item') ?? ''
  const set = (key: string, value: string) => { const next = new URLSearchParams(params); if (value) next.set(key, value); else next.delete(key); setParams(next); setPage(1) }
  // The end date is inclusive for the user and exclusive for the API.
  const dayAfter = (date: string) => { const d = new Date(`${date}T00:00:00`); d.setDate(d.getDate() + 1); return d.toISOString() }
  const filters = { itemId, movementType, from: from && new Date(`${from}T00:00:00`).toISOString(), to: to && dayAfter(to) }
  const [pageSize, setPageSize] = usePageSize('ledger', 100, LEDGER_PAGE_SIZES)
  const query = useGet<Paged<LedgerRow>>(storeId ? `/stores/${storeId}/ledger` : null, { ...filters, pageNumber: page, pageSize })
  const current = stores.find((s) => s.id === storeId)
  const storeName = current ? storeLabel(all, current) : ''
  const exportAll = useAction(async () => {
    const rows: LedgerRow[] = []
    for (let n = 1, total = 1; n <= total; n++) {
      const part = await api.get<Paged<LedgerRow>>(`/stores/${storeId}/ledger`, clean({ ...filters, pageNumber: n, pageSize: 200 }))
      rows.push(...part.items)
      total = part.totalPages
    }
    await exportExcel('stock-ledger', [
      { header: 'SL', value: (r) => rows.indexOf(r) + 1, width: 7 }, { header: 'Time', value: (r) => fmtDateTime(r.postedAt), width: 20 }, { header: 'SKU', value: (r) => r.sku }, { header: 'Item', value: (r) => r.itemName, width: 30 },
      { header: 'Batch', value: (r) => r.lotNo, width: 24 }, { header: 'Movement', value: (r) => humanize(r.movementType) }, { header: 'From', value: (r) => fromTo(r, storeName)[0], width: 26 }, { header: 'To', value: (r) => fromTo(r, storeName)[1], width: 26 }, { header: 'Remarks', value: (r) => r.remarks, width: 30 }, { header: 'Condition', value: (r) => r.condition },
      { header: 'Quantity', value: (r) => r.quantity }, { header: 'Stock balance', value: (r) => r.itemBalanceAfter }, { header: 'Batch balance', value: (r) => r.lotBalanceAfter }, { header: 'Document', value: (r) => r.documentNo, width: 20 },
      { header: 'By', value: (r) => r.postedByName },
    ], rows)
  })

  return (
    <>
      <PageHeader title="Stock ledger" description="Every movement in a store, newest first. From and To show where the stock came from and where it went. Stock balance is the item's total in the store after each entry, all batches together. Entries cannot be changed or deleted."
        actions={<><PrintButton /><Button variant="outline" icon={<FileSpreadsheet className="size-4" />} disabled={!storeId} loading={exportAll.isPending} onClick={() => exportAll.mutate(undefined)}>Excel</Button></>} />
      <PrintHeader title="Stock ledger" subtitle={storeName} />
      <Card flush title={
        <div className="filters no-print flex flex-wrap gap-2 font-normal">
          <Select aria-label="Store" className="filter-wide w-44" value={storeId ?? ''} onChange={(e) => set('store', e.target.value)}>{stores.map((s) => <option key={s.id} value={s.id}>{storeLabel(all, s)}{s.type === 'Project' ? ' (project)' : ''}</option>)}</Select>
          <div className="filter-wide w-64 text-sm"><Picker label="Item" placeholder="All items" clearable value={itemId ? Number(itemId) : null} onChange={(v) => set('item', v ? String(v) : '')}
            options={items.map((i) => ({ value: i.id, label: i.name, hint: i.sku }))} /></div>
          <Select aria-label="Movement" className="filter-wide w-44" value={movementType} onChange={(e) => { setMovementType(e.target.value); setPage(1) }}><option value="">All movements</option>{movementTypes.map((m) => <option key={m} value={m}>{humanize(m)}</option>)}</Select>
          <Input aria-label="From date" type="date" className="w-40" value={from} onChange={(e) => { setFrom(e.target.value); setPage(1) }} />
          <Input aria-label="To date" type="date" className="w-40" value={to} onChange={(e) => { setTo(e.target.value); setPage(1) }} />
        </div>}>
        {!storeId ? <Empty title="No store to show" /> : <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => r.id} empty={<Empty title="No movements found" />} columns={[
            // Counted on across pages: row 1 of page 2 at 100 a page is 101.
            { header: 'SL', num: true, className: 'w-px pr-1 pl-3 text-center', cell: (r) => <span className="text-muted">{(page - 1) * pageSize + data.items.indexOf(r) + 1}</span> },
            { header: 'Time', cell: (r) => <span className="whitespace-nowrap">{fmtDateTime(r.postedAt)}</span> },
            { header: 'Item', cell: (r) => <><span className="font-semibold text-ink">{r.itemName}</span><span className="block text-xs text-muted">{r.lotNo}</span></> },
            { header: 'Movement', cell: (r) => <><Badge tone={r.condition === 'Damaged' ? 'damaged' : r.quantity > 0 ? 'good' : 'transit'}>{humanize(r.movementType)}</Badge></> },
            { header: 'From', cell: (r) => { const v = fromTo(r, storeName)[0]; return !v ? <span className="text-muted">-</span> : <span className={v === storeName ? 'text-muted' : 'font-semibold text-ink'}>{v}</span> } },
            { header: 'To', cell: (r) => { const v = fromTo(r, storeName)[1]; return !v ? <span className="text-muted">-</span> : <span className={v === storeName ? 'text-muted' : 'font-semibold text-ink'}>{v}</span> } },
            { header: 'Remarks', cell: (r) => r.remarks ? <span className="block max-w-56 text-[13px] break-words">{r.remarks}</span> : <span className="text-muted">-</span> },
            { header: 'Document', cell: (r) => r.documentKind && r.documentId
              ? <Link to={`${documentRoutes[r.documentKind]}/${r.documentId}`} className="whitespace-nowrap font-semibold text-brand hover:underline">{r.documentNo}</Link>
              : <span className="whitespace-nowrap">{r.documentNo}</span> },
            { header: 'Quantity', num: true, cell: (r) => <b className={r.quantity > 0 ? 'text-good' : 'text-damaged'}>{r.quantity > 0 ? '+' : '-'}{fmtQty(Math.abs(r.quantity))}</b> },
            { header: 'Stock balance', num: true, cell: (r) => <><b className="text-ink">{fmtQty(r.itemBalanceAfter)}</b>{r.condition !== 'Good' && <span className="block text-xs text-muted">{r.condition.toLowerCase()}</span>}</> },
            { header: 'Batch balance', num: true, cell: (r) => <span className="text-muted">{fmtQty(r.lotBalanceAfter)}</span> },
            { header: 'By', cell: (r) => r.postedByName ?? '-' },
          ]} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage}
            pageSize={pageSize} onPageSize={(n) => { setPageSize(n); setPage(1) }} sizes={LEDGER_PAGE_SIZES} />
        </>}</Loaded>}
      </Card>
    </>
  )
}
