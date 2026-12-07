import { useMemo, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { ExternalLink, Plus, Trash2, X } from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'
import { viewColumn } from '@/components/common/ViewColumn'
import { Button, IconButton, LinkButton } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Badge, Card, CategoryBadge, Empty, Facts, Loaded, PageHeader, Pagination, Table } from '@/components/ui/display'
import { Field, Input, Picker, SearchInput, Select, Textarea } from '@/components/ui/form'
import type { AvailableLot } from '@/features/transfers/types'
import { storeLabel, useAction, useDebounced, useGet, useLookups } from '@/hooks/useApi'
import { usePageSize } from '@/hooks/usePageSize'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { cn, fmtDate, fmtDateTime, fmtMoney, fmtPrice, fmtQty } from '@/shared/lib/utils'
import type { Paged } from '@/shared/types'
import { sourceLabels, sourcesFor, type ReturnRow, type ReturnSource, type StockReturn } from '../types'

const API = '/stock-returns'

// ============= LIST =============
export function ReturnsPage() {
  const { can } = usePermissions()
  const { stores } = useLookups()
  const [search, setSearch] = useState('')
  const [storeId, setStoreId] = useState('')
  const [source, setSource] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = usePageSize('stock-returns')
  const [viewing, setViewing] = useState<number | null>(null)
  const query = useGet<Paged<ReturnRow>>(API, { search: useDebounced(search), storeId, source, pageNumber: page, pageSize })

  return (
    <>
      <PageHeader title="Returns" description="Goods taken back into a store: into the Main Store from a sub-store or a person, into a sub-store from a person or from outside. Stock changes the moment a return is saved."
        actions={can('STOCK_RETURN', 'CREATE') && <LinkButton to={`${R.RETURNS}/new`} icon={<Plus className="size-4" />}>New return</LinkButton>} />
      <Card flush title={
        <div className="filters flex flex-wrap gap-2 font-normal">
          <SearchInput value={search} onChange={(v) => { setSearch(v); setPage(1) }} placeholder="Number, name or remarks" />
          <Select aria-label="Store" className="w-44" value={storeId} onChange={(e) => { setStoreId(e.target.value); setPage(1) }}>
            <option value="">All stores</option>{stores.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
          </Select>
          <Select aria-label="Returned by" className="w-44" value={source} onChange={(e) => { setSource(e.target.value); setPage(1) }}>
            <option value="">Everyone</option>{(Object.keys(sourceLabels) as ReturnSource[]).map((s) => <option key={s} value={s}>{sourceLabels[s]}</option>)}
          </Select>
        </div>}>
        <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => r.id} empty={<Empty title="No returns yet" />} columns={[
            { header: 'Return', cell: (r) => <Link to={`${R.RETURNS}/${r.id}`} className="font-semibold text-brand hover:underline">{r.returnNo}</Link> },
            { header: 'Date', cell: (r) => <span className="whitespace-nowrap">{fmtDateTime(r.createdAt)}</span> },
            { header: 'Returned by', cell: (r) => <><span className="font-medium text-ink">{r.sourceText}</span><span className="block text-xs text-muted">{sourceLabels[r.source]}</span></> },
            { header: 'Into', cell: (r) => r.storeName },
            { header: 'Lines', num: true, cell: (r) => r.lineCount },
            { header: 'Value', num: true, cell: (r) => <span className="whitespace-nowrap">৳ {fmtMoney(r.value)}</span> },
            { header: 'Remarks', cell: (r) => <span className="line-clamp-2 max-w-64 text-[13px]">{r.remarks}</span> },
            viewColumn<ReturnRow>((r) => setViewing(r.id)),
          ]} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage}
            pageSize={pageSize} onPageSize={(n) => { setPageSize(n); setPage(1) }} />
        </>}</Loaded>
      </Card>
      {viewing !== null && <ReturnPanel key={viewing} id={viewing} onClose={() => setViewing(null)} />}
    </>
  )
}

// ============= ONE RETURN =============
function ReturnBody({ r }: { r: StockReturn }) {
  return (
    <div className="space-y-6">
      <Facts items={[['Returned by', <>{r.sourceText} <span className="text-muted">({sourceLabels[r.source].toLowerCase()})</span></>], ['Into', r.storeName],
        ['Received on', fmtDateTime(r.createdAt)], ['Received by', r.createdByName ?? '-'], ['Value', `৳ ${fmtMoney(r.value)}`], ['Remarks', r.remarks]]} />
      <section>
        <h3 className="mb-2 font-bold text-ink">Items ({r.items.length})</h3>
        <ul className="divide-y divide-line rounded-xl border border-line">
          {r.items.map((i) => (
            <li key={i.id} className="grid grid-cols-[minmax(0,1fr)_auto] gap-x-4 px-4 py-3">
              <span className="min-w-0">
                <span className="flex flex-wrap items-center gap-2"><b className="text-ink">{i.itemName}</b><CategoryBadge name={i.categoryName} />
                  <Badge tone={i.condition === 'Good' ? 'good' : 'damaged'}>{i.condition}</Badge></span>
                <span className="block text-xs text-muted">{i.sku}, batch {i.lotNo}</span>
                {i.serialNumbers.length > 0 && <span className="block text-xs break-words">Serials: {i.serialNumbers.join(', ')}</span>}
                {i.remarks && <span className="block text-xs text-muted">{i.remarks}</span>}
              </span>
              <span className="num">
                <b className="text-ink">{fmtQty(i.quantity)} {i.unitName}</b>
                <span className="block text-xs text-muted">× {fmtPrice(i.unitCost)} = ৳ {fmtMoney(i.quantity * i.unitCost)}</span>
              </span>
            </li>
          ))}
          <li className="flex justify-between px-4 py-3 font-bold text-ink"><span>Total</span><span className="num">৳ {fmtMoney(r.value)}</span></li>
        </ul>
      </section>
    </div>
  )
}

export function ReturnPanel({ id, onClose }: { id: number; onClose: () => void }) {
  const query = useGet<StockReturn>(`${API}/${id}`)
  const r = query.data
  return (
    <Dialog open wide dismissable onClose={onClose} title={r?.returnNo ?? 'Return'} description={r ? `${r.sourceText} to ${r.storeName}` : undefined}>
      <Loaded query={query}>{(r) => <div className="space-y-4">
        <div className="flex justify-end"><LinkButton variant="ghost" size="sm" to={`${R.RETURNS}/${r.id}`} icon={<ExternalLink className="size-4" />}>Open full page</LinkButton></div>
        <ReturnBody r={r} />
      </div>}</Loaded>
    </Dialog>
  )
}

export function ReturnDetailPage() {
  const { id } = useParams()
  const query = useGet<StockReturn>(`${API}/${id}`)
  return (
    <Loaded query={query}>{(r) => <>
      <PageHeader title={r.returnNo} description={`${r.sourceText} to ${r.storeName}`} back={R.RETURNS} />
      <Card><ReturnBody r={r} /></Card>
    </>}</Loaded>
  )
}

// ============= NEW RETURN =============
interface Line {
  key: string; itemId: number; itemName: string; categoryName: string; unitName: string; allowsDecimal: boolean; serialTracked: boolean
  /** Absent for a return from outside, which makes a new batch at unitCost. */
  lotId?: number; lotNo?: string; unitCost: string
  /** Most that can come back: the sub-store's stock, for a return from a sub-store. */
  max?: number
  good: string; damaged: string
  serials: Record<string, 'Good' | 'Damaged'>
}

const qty = (l: Line, condition: 'Good' | 'Damaged') =>
  l.serialTracked ? Object.values(l.serials).filter((c) => c === condition).length : Number(condition === 'Good' ? l.good : l.damaged) || 0

export function ReturnFormPage() {
  const navigate = useNavigate()
  const { user, can } = usePermissions()
  const { stores, users, departments, items } = useLookups()
  // A sub-store divided into zones is only a group, so goods come back into one of its zones instead.
  const mine = stores.filter((s) => (s.type === 'Main' ? can('MAIN_STORE') : s.type === 'Project' ? can('PROJECT')
    : !stores.some((z) => z.parentStoreId === s.id) && (user?.isSuperAdmin || user?.storeIds.includes(s.id))))
  const [storeId, setStoreId] = useState<number | null>(null)
  const store = mine.find((s) => s.id === (storeId ?? (mine.length === 1 ? mine[0].id : null)))
  const [source, setSource] = useState<ReturnSource | null>(null)
  const allowed = store ? sourcesFor(store.type) : []
  const src = source && allowed.includes(source) ? source : allowed[0] ?? null
  const [sourceId, setSourceId] = useState<number | null>(null)
  const [sourceName, setSourceName] = useState('')
  const [remarks, setRemarks] = useState('')
  const [lines, setLines] = useState<Line[]>([])
  const [itemId, setItemId] = useState<number | null>(null)

  const reset = () => { setLines([]); setItemId(null); setSourceId(null) }
  const external = src === 'External'
  const fromStore = src === 'SubStore' ? sourceId : null
  // A sub-store or project takes back only what it gave this person or department, up to what they still hold.
  const fromHolder = !!store && store.type !== 'Main' && (src === 'User' || src === 'Department')
  const capped = src === 'SubStore' || fromHolder
  const lotsQuery = useGet<AvailableLot[]>(store && src && !external && (!capped || sourceId) ? `${API}/lots` : null, {
    sourceStoreId: fromStore, storeId: fromHolder ? store.id : null,
    sourceUserId: fromHolder && src === 'User' ? sourceId : null, sourceDepartmentId: fromHolder && src === 'Department' ? sourceId : null,
  })
  const lots = useMemo(() => lotsQuery.data ?? [], [lotsQuery.data])
  const itemOptions = useMemo(() => external
    ? items.map((i) => ({ value: i.id, label: i.name, hint: i.sku }))
    : [...new Map(lots.map((l) => [l.itemId, { value: l.itemId, label: l.itemName, hint: l.sku }])).values()], [external, items, lots])

  const setLine = (key: string, patch: Partial<Line> | null, make?: () => Line) => setLines((old) => {
    if (!patch) return old.filter((l) => l.key !== key)
    return old.some((l) => l.key === key) ? old.map((l) => (l.key === key ? { ...l, ...patch } : l)) : make ? [...old, { ...make(), ...patch }] : old
  })
  const lineOfLot = (lot: AvailableLot): Line => ({
    key: `lot-${lot.lotId}`, itemId: lot.itemId, itemName: lot.itemName, categoryName: lot.categoryName, unitName: lot.unitName, allowsDecimal: lot.allowsDecimal,
    serialTracked: lot.isSerialTracked, lotId: lot.lotId, lotNo: lot.lotNo, unitCost: String(lot.unitCost), max: capped ? lot.available : undefined, good: '', damaged: '', serials: {},
  })
  const newBatch = (id: number): Line => {
    const i = items.find((x) => x.id === id)!
    return { key: `item-${id}`, itemId: id, itemName: i.name, categoryName: i.categoryName, unitName: i.units[0]?.name ?? '', allowsDecimal: !!i.units[0]?.allowsDecimal,
      serialTracked: i.trackingMode === 'Serial', unitCost: '', good: '', damaged: '', serials: {} }
  }

  const chosen = lines.filter((l) => qty(l, 'Good') + qty(l, 'Damaged') > 0)
  const problem = (l: Line) => {
    const total = qty(l, 'Good') + qty(l, 'Damaged')
    if (l.max !== undefined && total > l.max) return src === 'SubStore' ? `Only ${fmtQty(l.max)} in the sub-store` : `Only ${fmtQty(l.max)} still with them`
    if (!l.allowsDecimal && (qty(l, 'Good') % 1 !== 0 || qty(l, 'Damaged') % 1 !== 0)) return 'Whole numbers only'
    if (!l.lotId && (l.unitCost === '' || Number(l.unitCost) < 0)) return 'Enter the price'
    return null
  }
  const sourceMissing = external ? !sourceName.trim() : !sourceId
  const invalid = !store || !src || sourceMissing || !remarks.trim() || chosen.length === 0 || chosen.some((l) => problem(l))
  const value = chosen.reduce((sum, l) => sum + (qty(l, 'Good') + qty(l, 'Damaged')) * (Number(l.unitCost) || 0), 0)

  const save = useAction(() => api.post<number>(API, {
    storeId: store!.id, source: src, remarks,
    sourceStoreId: src === 'SubStore' ? sourceId : null, sourceUserId: src === 'User' ? sourceId : null,
    sourceDepartmentId: src === 'Department' ? sourceId : null, sourceName: external ? sourceName : null,
    items: chosen.flatMap((l) => (['Good', 'Damaged'] as const).filter((c) => qty(l, c) > 0).map((condition) => ({
      lotId: l.lotId ?? null, itemId: l.lotId ? null : l.itemId, unitCost: l.lotId ? null : Number(l.unitCost),
      quantity: qty(l, condition), condition, serialNumbers: Object.keys(l.serials).filter((s) => l.serials[s] === condition),
    }))),
  }), { success: 'Return saved and stock updated', onDone: (id) => navigate(`${R.RETURNS}/${id}`) })

  const sourceOptions = src === 'SubStore' ? stores.filter((s) => s.type === 'Sub' && s.id !== store?.id).map((s) => ({ value: s.id, label: storeLabel(stores, s) }))
    : src === 'User' ? users.filter((u) => store?.type !== 'Project' || store.memberIds.includes(u.id)).map((u) => ({ value: u.id, label: u.name, hint: u.departmentName ?? undefined }))
      : departments.map((d) => ({ value: d.id, label: d.name }))

  return (
    <>
      <PageHeader title="New return" back={R.RETURNS} pinActions
        description="Saving posts the stock at once and cannot be undone, so check the lines first."
        actions={<>
          <LinkButton variant="outline" to={R.RETURNS}>Cancel</LinkButton>
          <Button disabled={invalid} loading={save.isPending} onClick={() => save.mutate(undefined)}>Save return</Button>
        </>} />
      <Card className="mb-5">
        <div className="grid gap-4 md:grid-cols-3">
          <Field group label="Into store" required>
            <Picker label="Into store" value={store?.id ?? null} onChange={(v) => { setStoreId(v); setSource(null); reset() }}
              options={mine.map((s) => ({ value: s.id, label: storeLabel(stores, s), hint: s.type === 'Main' ? 'Main store' : s.type === 'Project' ? 'Project' : s.code }))} />
          </Field>
          <Field group label="Returned by" required>
            <div className="flex gap-2">
              <Select aria-label="Returned by" className="w-36 shrink-0" disabled={!store} value={src ?? ''} onChange={(e) => { setSource(e.target.value as ReturnSource); reset() }}>
                {allowed.map((s) => <option key={s} value={s}>{sourceLabels[s]}</option>)}
              </Select>
              <div className="min-w-0 flex-1">
                {external
                  ? <Input aria-label="Name of the outside party" placeholder="Name, office or company" maxLength={200} value={sourceName} onChange={(e) => setSourceName(e.target.value)} />
                  : <Picker label="Returned by" placeholder={src ? `Choose the ${sourceLabels[src].toLowerCase()}` : 'Choose the store first'} disabled={!src} value={sourceId}
                    onChange={(v) => { if (capped) { setLines([]); setItemId(null) } setSourceId(v) }} options={sourceOptions} />}
              </div>
            </div>
          </Field>
          <Field label="Remarks" required hint="Why the goods came back"><Textarea rows={1} maxLength={1000} value={remarks} onChange={(e) => setRemarks(e.target.value)} /></Field>
        </div>
      </Card>

      <div className="grid items-start gap-5 xl:grid-cols-2">
        <Card title="1. Choose the item and batch">
          {!store || !src ? <Empty title="Choose the store first" />
            : src === 'SubStore' && !fromStore ? <Empty title="Choose the sub-store the goods came from" />
              : fromHolder && !sourceId ? <Empty title={`Choose the ${sourceLabels[src].toLowerCase()} first`}>The batches {storeLabel(stores, store)} gave them are listed.</Empty>
              : external ? <>
                <Picker label="Item" placeholder="Search an item" value={itemId} clearable options={itemOptions}
                  onChange={(v) => { setItemId(v); if (v) setLine(`item-${v}`, {}, () => newBatch(v)) }} />
                <p className="mt-4 text-muted">Goods from outside go into a new batch at the price you enter.</p>
                {itemId && lines.find((l) => l.key === `item-${itemId}`) && <ul className="mt-4"><LineCard line={lines.find((l) => l.key === `item-${itemId}`)!} free onChange={(p) => setLine(`item-${itemId}`, p)} /></ul>}
              </> : <Loaded query={lotsQuery}>{() => itemOptions.length === 0 ? <Empty title={src === 'SubStore' ? 'This sub-store has no stock' : fromHolder ? 'Nothing given to them is left to return' : 'No items yet'}>{fromHolder && <>Goods {storeLabel(stores, store)} did not give them can come back as <b>{sourceLabels.External}</b>.</>}</Empty> : <>
                <Picker label="Item" placeholder="Search an item" value={itemId} onChange={setItemId} options={itemOptions} clearable />
                <p className="mt-4 text-muted">{!itemId ? 'Choose an item to see its batches.' : src === 'SubStore' ? 'The batches the sub-store holds.' : fromHolder ? 'The batches given to them from this store, with how much is still with them.' : 'Choose the batch the goods were given from; its price is used.'}</p>
                <ul className="mt-4 space-y-3">
                  {lots.filter((l) => l.itemId === itemId).map((l) => {
                    const line = lines.find((x) => x.key === `lot-${l.lotId}`) ?? lineOfLot(l)
                    return <LineCard key={l.lotId} line={line} lot={l} free={src !== 'SubStore'} onChange={(p) => setLine(line.key, p, () => lineOfLot(l))} />
                  })}
                </ul>
              </>}</Loaded>}
        </Card>

        <Card title="2. Return lines" flush>
          {chosen.length === 0 ? <Empty title="Nothing chosen yet" /> : (
            <ul className="divide-y divide-line">
              {chosen.map((l) => {
                const error = problem(l)
                return (
                  <li key={l.key} className="flex items-center gap-3 px-4 py-3 max-sm:flex-wrap max-sm:gap-y-1 sm:px-5">
                    <button type="button" className="min-w-0 flex-1 text-left max-sm:basis-full" onClick={() => setItemId(l.itemId)}>
                      <span className="block font-semibold text-ink">{l.itemName}</span>
                      <span className="block truncate text-xs text-muted">{l.lotNo ?? 'New batch'}, ৳ {fmtPrice(Number(l.unitCost) || 0)}</span>
                      {Object.keys(l.serials).length > 0 && <span className="block text-xs break-words">Serials: {Object.keys(l.serials).join(', ')}</span>}
                      {error && <span className="block text-xs font-semibold text-damaged">{error}</span>}
                    </button>
                    <span className="num ml-auto text-right">
                      {qty(l, 'Good') > 0 && <b className="block text-good">{fmtQty(qty(l, 'Good'))} {l.unitName} good</b>}
                      {qty(l, 'Damaged') > 0 && <b className="block text-damaged">{fmtQty(qty(l, 'Damaged'))} {l.unitName} damaged</b>}
                    </span>
                    <IconButton label={`Remove ${l.itemName}`} onClick={() => setLine(l.key, null)}><Trash2 className="size-4" /></IconButton>
                  </li>
                )
              })}
            </ul>
          )}
          <div className="flex justify-between border-t-2 border-line px-5 py-3 font-bold text-ink"><span>{chosen.length} {chosen.length === 1 ? 'line' : 'lines'}</span><span>৳ {fmtMoney(value)}</span></div>
        </Card>
      </div>
    </>
  )
}

/** One batch (or a new batch from outside): good and damaged quantities, or the pieces by serial number. */
function LineCard({ line, lot, free, onChange }: { line: Line; lot?: AvailableLot; free: boolean; onChange: (patch: Partial<Line> | null) => void }) {
  const [typed, setTyped] = useState('')
  const selected = qty(line, 'Good') + qty(line, 'Damaged') > 0
  // A click cycles a piece: not returned, good, damaged.
  const cycle = (serial: string) => {
    const serials = { ...line.serials }
    if (!serials[serial]) serials[serial] = 'Good'
    else if (serials[serial] === 'Good') serials[serial] = 'Damaged'
    else delete serials[serial]
    onChange({ serials })
  }
  const add = () => {
    const serial = typed.trim().toUpperCase()
    if (serial && !line.serials[serial]) onChange({ serials: { ...line.serials, [serial]: 'Good' } })
    setTyped('')
  }
  const pieces = [...new Set([...(lot?.serials ?? []), ...Object.keys(line.serials)])]
  return (
    <li className={cn('rounded-xl border p-4', selected ? 'border-brand ring-2 ring-brand/15' : 'border-line')}>
      <div className="flex flex-wrap items-center gap-4">
        {lot ? <span className="rounded-lg bg-brand-soft px-3 py-2 text-center"><span className="block text-xs text-brand-dark">Price</span><b className="text-brand-dark">৳ {fmtPrice(lot.unitCost)}</b></span>
          : <Field label="Price of one" className="w-32"><Input type="number" inputMode="decimal" min={0} step="any" placeholder="৳" value={line.unitCost} onChange={(e) => onChange({ unitCost: e.target.value })} /></Field>}
        <span className="min-w-32 flex-1">
          <span className="block font-semibold break-words text-ink">{lot?.lotNo ?? `New batch of ${line.itemName}`}</span>
          {lot && <span className="block text-xs text-muted">Received {fmtDate(lot.receivedDate)}</span>}
          {line.max !== undefined && <span className="block text-xs font-semibold text-good">{fmtQty(line.max)} {line.unitName} {free ? 'still with them' : 'in the sub-store'}</span>}
        </span>
        {!line.serialTracked && (
          <div className="flex w-full flex-wrap items-center gap-2 sm:w-auto">
            {(['good', 'damaged'] as const).map((c) => (
              <label key={c} className="flex items-center gap-1.5">
                <span className={cn('text-xs font-semibold', c === 'good' ? 'text-good' : 'text-damaged')}>{c === 'good' ? 'Good' : 'Damaged'}</span>
                <Input aria-label={`${c} quantity, ${lot?.lotNo ?? line.itemName}`} type="number" inputMode="decimal" min={0} step={line.allowsDecimal ? 'any' : 1} className="w-24 text-right"
                  value={line[c]} onChange={(e) => onChange({ [c]: e.target.value })} />
              </label>
            ))}
            <span className="text-muted">{line.unitName}</span>
          </div>
        )}
      </div>
      {line.serialTracked && (
        <fieldset className="mt-3">
          <legend className="mb-1.5 text-xs text-muted">Click a piece once for good, twice for damaged, a third time to leave it out.</legend>
          {pieces.length === 0 && <p className="mb-2 text-xs text-muted">{free ? 'No pieces of this batch are out. Type the serial numbers below.' : 'No pieces.'}</p>}
          <div className="flex max-h-44 flex-wrap gap-1.5 overflow-y-auto">
            {pieces.map((s) => (
              <button key={s} type="button" aria-pressed={!!line.serials[s]} onClick={() => cycle(s)}
                className={cn('rounded-md border px-2 py-1 text-xs font-semibold', line.serials[s] === 'Good' ? 'border-good bg-good text-white' : line.serials[s] === 'Damaged' ? 'border-damaged bg-damaged text-white' : 'border-line text-ink hover:border-brand')}>
                {s}{line.serials[s] === 'Damaged' && ' (damaged)'}
              </button>
            ))}
          </div>
          {free && (
            <div className="mt-2 flex gap-2">
              <Input aria-label="Serial number" placeholder="Type a serial number" className="max-w-56" value={typed} onChange={(e) => setTyped(e.target.value)}
                onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); add() } }} />
              <Button variant="outline" size="sm" disabled={!typed.trim()} onClick={add}>Add</Button>
            </div>
          )}
        </fieldset>
      )}
      {selected && <button type="button" className="mt-2 inline-flex items-center gap-1 text-xs font-semibold text-muted hover:text-damaged" onClick={() => onChange(null)}><X className="size-3.5" />Clear</button>}
    </li>
  )
}
