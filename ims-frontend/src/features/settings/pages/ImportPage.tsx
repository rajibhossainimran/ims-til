import { useRef, useState, type ReactNode } from 'react'
import { AlertTriangle, CheckCircle2, Download, FileSpreadsheet, Upload } from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'
import { Button, LinkButton } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/dialog'
import { Badge, Card, PageHeader, Table, type Column } from '@/components/ui/display'
import { Checkbox, Field, Input, Select } from '@/components/ui/form'
import { useAction, useLookups } from '@/hooks/useApi'
import { api } from '@/shared/api/client'
import { exportExcel } from '@/shared/lib/export'
import { cn, fmtMoney, fmtPrice, fmtQty, round3, today } from '@/shared/lib/utils'

interface Row {
  line: number; name: string; unit: string; sku: string | null; itemId: number | null; categoryId: number | null
  unitPrice: number; previous: number; purchased: number; deployed: number[]; remaining: number; errors: string[]; warnings: string[]
}
interface Preview {
  title: string; year: number | null; month: number | null; stores: { name: string; storeId: number | null; value: number }[]; rows: Row[]
  errors: string[]; hasOpening: boolean; hasOtherMovements: boolean; mainValue: number; subValue: number; hasErrors: boolean
}
interface Result { itemsAdded: number; storesAdded: number; lotsAdded: number; mainValue: number; subValue: number }

const toForm = (file: File, fields: Record<string, string> = {}) => {
  const form = new FormData()
  form.append('file', file)
  Object.entries(fields).forEach(([k, v]) => form.append(k, v))
  return form
}

const template = () => exportExcel('stock-import-template', [
  { header: 'Item', value: (r) => r, width: 30 }, { header: 'UoM', value: () => 'Pcs' }, { header: 'Category', value: () => 'Passive' },
  { header: 'Purchased', value: () => 10 }, { header: 'Dhaka Cantonment', value: () => 4 }, { header: 'Mirpur', value: () => 2 },
  { header: 'Jolshiri', value: () => 0 }, { header: 'Savar DOHS', value: () => 0 }, { header: 'In Store', value: () => 4 },
  { header: 'Unit Price', value: () => 100 }, { header: 'Previous In Store Item', value: () => 0 },
], ['Example item'])

function Notice({ tone, children }: { tone: 'damaged' | 'transit' | 'good'; children: ReactNode }) {
  const Icon = tone === 'good' ? CheckCircle2 : AlertTriangle
  return (
    <div role={tone === 'damaged' ? 'alert' : undefined} className={cn('flex gap-3 rounded-xl px-4 py-3 font-medium',
      { damaged: 'bg-damaged-soft text-damaged', transit: 'bg-transit-soft text-transit', good: 'bg-good-soft text-good' }[tone])}>
      <Icon className="mt-px size-[18px] shrink-0" /><div className="min-w-0">{children}</div>
    </div>
  )
}

function Figure({ label, value, note }: { label: string; value: string; note?: string }) {
  return <div className="rounded-xl border border-line bg-white px-5 py-4"><p className="text-[13px] text-muted">{label}</p><p className="text-xl font-bold text-ink">{value}</p>{note && <p className="text-[13px] text-muted">{note}</p>}</div>
}

/** Items and opening stock from the monthly audit sheet: read, check, then import. */
export function ImportPage() {
  const input = useRef<HTMLInputElement>(null)
  const [file, setFile] = useState<File | null>(null)
  const [preview, setPreview] = useState<Preview | null>(null)
  const [result, setResult] = useState<Result | null>(null)
  const read = useAction(async (chosen: File) => {
    const data = await api.post<Preview>('/imports/stock/preview', toForm(chosen), { timeout: 120000 })
    setFile(chosen); setPreview(data); setResult(null)
  })

  return (
    <>
      <PageHeader title="Excel import" description="Add items and the opening stock of the main store and the sub-stores from the monthly audit sheet."
        actions={<Button variant="outline" icon={<Download className="size-4" />} onClick={() => template()}>Template</Button>} />
      <div className="space-y-5">
        <Card>
          <input ref={input} type="file" accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" className="hidden" aria-label="Excel file"
            onChange={(e) => { const chosen = e.target.files?.[0]; e.target.value = ''; if (chosen) read.mutate(chosen) }} />
          <div className="flex flex-wrap items-center gap-4">
            <span className="flex size-12 shrink-0 items-center justify-center rounded-xl bg-good-soft text-good"><FileSpreadsheet className="size-6" /></span>
            <div className="min-w-48 flex-1">
              <p className="font-bold break-words text-ink">{file?.name ?? 'Choose an Excel file (.xlsx)'}</p>
              <p className="text-[13px] text-muted">{preview?.title || 'The first sheet is read and checked. Nothing is saved until you import.'}</p>
            </div>
            <Button icon={<Upload className="size-4" />} loading={read.isPending} onClick={() => input.current?.click()}>{file ? 'Choose another file' : 'Choose file'}</Button>
          </div>
        </Card>
        {result && (
          <Notice tone="good">
            Import finished: {result.itemsAdded} items, {result.storesAdded} sub-stores and {result.lotsAdded} batches added.
            {result.lotsAdded > 0 && <> Main store ৳ {fmtMoney(result.mainValue)}, sub-stores ৳ {fmtMoney(result.subValue)}.</>}
            <span className="mt-3 flex flex-wrap gap-2"><LinkButton variant="outline" size="sm" to={R.MAIN_STORE}>Main store</LinkButton><LinkButton variant="outline" size="sm" to={R.SUB_STORES}>Sub-stores</LinkButton></span>
          </Notice>
        )}
        {file && preview && !result && <Check key={`${file.name}${file.lastModified}`} file={file} preview={preview} onDone={setResult} />}
      </div>
    </>
  )
}

function Check({ file, preview: p, onDone }: { file: File; preview: Preview; onDone: (result: Result) => void }) {
  const { categories } = useLookups()
  const [withStock, setWithStock] = useState(!p.hasOpening)
  const [month, setMonth] = useState(p.year && p.month ? `${p.year}-${String(p.month).padStart(2, '0')}` : '')
  const [accepted, setAccepted] = useState(false)
  const [chosen, setChosen] = useState<Record<number, number>>({})
  const [asking, setAsking] = useState(false)
  // Not guessed: the category decides whether the item needs approval.
  const categoryOf = (r: Row) => chosen[r.line] ?? r.categoryId ?? undefined

  const fresh = p.rows.filter((r) => r.itemId === null)
  const undecided = fresh.filter((r) => !categoryOf(r))
  const problems = p.rows.filter((r) => r.errors.length > 0)
  const warnings = p.rows.filter((r) => r.warnings.length > 0)
  const newStores = p.stores.filter((s) => s.storeId === null)
  const needsAccept = withStock && p.hasOtherMovements
  const blocked = p.hasErrors || undecided.length > 0 || (withStock ? !month || (needsAccept && !accepted) : fresh.length === 0)

  const run = useAction(() => {
    const [year, number] = (month || '0-0').split('-')
    return api.post<Result>('/imports/stock', toForm(file, {
      withStock: String(withStock), year, month: String(Number(number)), acceptExistingStock: String(accepted),
      categories: JSON.stringify(Object.fromEntries(fresh.map((r) => [r.line, categoryOf(r)]))),
    }), { timeout: 180000 })
  }, { success: 'Import finished', onDone: onDone })

  const columns: Column<Row>[] = [
    { header: 'Item', cell: (r) => <>
      <span className="font-semibold text-ink">{r.name}</span> {r.itemId === null && <Badge tone="brand">New</Badge>}
      <span className="block text-xs text-muted">{r.sku ? `${r.sku}, ` : ''}{r.unit}</span>
      {r.errors.map((e) => <span key={e} className="block text-xs font-semibold text-damaged">{e}</span>)}
      {r.warnings.map((e) => <span key={e} className="block text-xs font-semibold text-transit">{e}</span>)}
    </> },
    { header: 'Category', cell: (r) => r.itemId === null
      ? <Select aria-label={`Category of ${r.name}`} className="!h-9 w-32" value={categoryOf(r) ?? ''} onChange={(e) => setChosen({ ...chosen, [r.line]: Number(e.target.value) })}>
          <option value="" disabled>Select</option>{categories.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
        </Select>
      : categories.find((c) => c.id === r.categoryId)?.name ?? '-' },
    { header: 'Unit price', num: true, cell: (r) => fmtPrice(r.unitPrice) },
    { header: 'Previous', num: true, cell: (r) => fmtQty(r.previous) },
    { header: 'Purchased', num: true, cell: (r) => fmtQty(r.purchased) },
    ...p.stores.map((s, i): Column<Row> => ({ header: s.name, num: true, cell: (r) => fmtQty(r.deployed[i]) })),
    { header: 'Main store', num: true, cell: (r) => <b>{fmtQty(round3(r.remaining + r.previous))}</b> },
  ]
  // Rows that need attention first.
  const rank = (r: Row) => (r.errors.length ? 0 : r.warnings.length ? 1 : r.itemId === null ? 2 : 3)

  return (
    <>
      {p.errors.map((e) => <Notice key={e} tone="damaged">{e}</Notice>)}
      {problems.length > 0 && <Notice tone="damaged">{problems.length} {problems.length === 1 ? 'row has a problem' : 'rows have problems'}. Correct the Excel file and choose it again.</Notice>}
      {warnings.length > 0 && <Notice tone="transit">{warnings.length} {warnings.length === 1 ? 'row needs' : 'rows need'} a look. They can still be imported.</Notice>}
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
        <Figure label="Items in the file" value={String(p.rows.length)} note={`${fresh.length} new`} />
        <Figure label="Sub-stores" value={String(p.stores.length)} note={newStores.length ? `New: ${newStores.map((s) => s.name).join(', ')}` : 'All exist'} />
        <Figure label="Main store stock" value={`৳ ${fmtMoney(p.mainValue)}`} note="In store + previous" />
        <Figure label="Sub-store stock" value={`৳ ${fmtMoney(p.subValue)}`} note={p.stores.map((s) => `${s.name} ৳ ${fmtMoney(s.value)}`).join(', ')} />
      </div>
      <Card title="What to import">
        <div className="space-y-4">
          <p className="text-muted">New items are added. Items that exist already are not changed.</p>
          {p.hasOpening
            ? <Notice tone="transit">Opening stock was already entered. It can be entered only once, so only new items can be imported.</Notice>
            : <Checkbox label="Also enter the opening stock" hint="In store and previous quantities go to the main store, the site columns to their sub-stores. It cannot be undone." checked={withStock} onChange={(e) => setWithStock(e.target.checked)} />}
          {fresh.length > 0 && (
            <div className="flex flex-wrap items-end gap-3">
              <Field label={`Category of all ${fresh.length} new items`} className="w-64">
                <Select value="" onChange={(e) => setChosen(Object.fromEntries(fresh.map((r) => [r.line, Number(e.target.value)])))}>
                  <option value="" disabled>Set for all</option>{categories.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
                </Select>
              </Field>
              <p className={cn('pb-2.5 font-medium', undecided.length ? 'text-transit' : 'text-good')}>{undecided.length ? `${undecided.length} still need a category, below` : 'Every new item has a category'}</p>
            </div>
          )}
          {withStock && <Field label="Month of the sheet" required className="max-w-56"><Input type="month" max={today().slice(0, 7)} value={month} onChange={(e) => setMonth(e.target.value)} /></Field>}
          {needsAccept && <Checkbox label="Stock has already moved in the system. Add this opening stock on top of it." hint="Goods that are already in the system would be counted twice." checked={accepted} onChange={(e) => setAccepted(e.target.checked)} />}
          <Button icon={<Upload className="size-4" />} disabled={blocked} onClick={() => setAsking(true)}>Import</Button>
          {!withStock && fresh.length === 0 && <p className="text-muted">Every item of this file already exists, so there is nothing to import.</p>}
        </div>
      </Card>
      <Card title={`Rows (${p.rows.length})`} flush><Table rows={[...p.rows].sort((a, b) => rank(a) - rank(b) || a.line - b.line)} rowKey={(r) => r.line} columns={columns} /></Card>
      <ConfirmDialog open={asking} onClose={() => setAsking(false)} title="Import" confirmLabel="Import" loading={run.isPending} onConfirm={() => run.mutate(undefined)}
        message={<>
          {fresh.length} new {fresh.length === 1 ? 'item is' : 'items are'} added.
          {withStock && <> Opening stock: main store <b>৳ {fmtMoney(p.mainValue)}</b>, sub-stores <b>৳ {fmtMoney(p.subValue)}</b>.<b className="mt-2 block text-transit">Opening stock can be entered only once and cannot be undone.</b></>}
        </>} />
    </>
  )
}
