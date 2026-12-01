import { useState } from 'react'
import { Wrench } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Badge, Card, Empty, Loaded, PageHeader, Pagination, Table, Tabs } from '@/components/ui/display'
import { Field, Input, Select, Textarea } from '@/components/ui/form'
import { useAction, useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { cn, fmtDateTime, fmtMoney, fmtQty } from '@/shared/lib/utils'
import type { Paged } from '@/shared/types'

interface Shortage {
  receiptItemId: number; voucherNo: string; receiptNo: string; fromStoreName: string; toStoreName: string | null; itemName: string; lotNo: string
  dispatchedQuantity: number; shortQuantity: number; openQuantity: number; shortSerials: string[]; remarks: string | null
  reportedAt: string; reportedByName: string | null
  resolutions: { action: ShortageAction; quantity: number; serialNumbers: string[]; remarks: string; resolvedAt: string; resolvedByName: string | null }[]
}
type ShortageAction = 'ReturnedToSender' | 'DeliveredLater' | 'WrittenOff'
const shortageLabels: Record<ShortageAction, string> = { ReturnedToSender: 'Returned to sender', DeliveredLater: 'Delivered later', WrittenOff: 'Written off' }

interface Damaged {
  storeId: number; storeName: string; itemId: number; sku: string; itemName: string; unitName: string; lotId: number; lotNo: string
  quantity: number; value: number; serials: string[]
}

export function ShortagesPage() {
  const { can } = usePermissions()
  const [tab, setTab] = useState<'open' | 'all'>('open')
  const [page, setPage] = useState(1)
  const [resolving, setResolving] = useState<Shortage | null>(null)
  const query = useGet<Paged<Shortage>>('/shortages', { openOnly: tab === 'open', pageNumber: page })
  return (
    <>
      <PageHeader title="Shortages" description="Goods that were sent but did not arrive. Decide what happened to each missing quantity." />
      <Tabs value={tab} onChange={(t) => { setTab(t); setPage(1) }} tabs={[{ value: 'open', label: 'Open' }, { value: 'all', label: 'All' }]} />
      <Card flush>
        <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => r.receiptItemId} empty={<Empty title={tab === 'open' ? 'No open shortages' : 'No shortages reported'} />} columns={[
            { header: 'Item', cell: (r) => <><span className="font-semibold text-ink">{r.itemName}</span><span className="block text-xs text-muted">{r.lotNo}</span></> },
            { header: 'Voucher', cell: (r) => <>{r.voucherNo}<span className="block text-xs text-muted">{r.fromStoreName} to {r.toStoreName ?? 'receiver'}</span></> },
            { header: 'Sent', num: true, cell: (r) => fmtQty(r.dispatchedQuantity) },
            { header: 'Short', num: true, cell: (r) => <b className="text-short">{fmtQty(r.shortQuantity)}</b> },
            { header: 'Open', num: true, cell: (r) => (r.openQuantity > 0 ? <Badge tone="short">{fmtQty(r.openQuantity)}</Badge> : <Badge tone="good">Settled</Badge>) },
            { header: 'Report', cell: (r) => <>
              <span className="block max-w-64">{r.remarks}</span><span className="text-xs text-muted">{r.reportedByName}, {fmtDateTime(r.reportedAt)}</span>
              {r.resolutions.map((x, i) => <span key={i} className="block max-w-72 text-xs"><b>{fmtQty(x.quantity)} {shortageLabels[x.action].toLowerCase()}</b>: {x.remarks} ({x.resolvedByName})</span>)}
            </> },
            { header: '', className: 'w-px', cell: (r) => r.openQuantity > 0 && can('SHORTAGE', 'RESOLVE') && <Button size="sm" variant="outline" onClick={() => setResolving(r)}>Resolve</Button> },
          ]} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage} />
        </>}</Loaded>
      </Card>
      {resolving && (
        <ResolveDialog title={`Resolve shortage of ${resolving.itemName}`} max={resolving.openQuantity} onClose={() => setResolving(null)}
          serials={resolving.shortSerials.filter((s) => !resolving.resolutions.some((x) => x.serialNumbers.includes(s)))}
          options={[
            { value: 'ReturnedToSender', label: shortageLabels.ReturnedToSender, hint: `Adds it back to ${resolving.fromStoreName}.` },
            { value: 'DeliveredLater', label: shortageLabels.DeliveredLater, hint: resolving.toStoreName ? `Adds it to ${resolving.toStoreName}.` : 'The receiver has it now.' },
            { value: 'WrittenOff', label: shortageLabels.WrittenOff, hint: 'It is lost. No stock is added.' },
          ]}
          submit={(body) => api.post(`/shortages/${resolving.receiptItemId}/resolve`, body)} />
      )}
    </>
  )
}

export function DamagedStockPage() {
  const { can } = usePermissions()
  const [page, setPage] = useState(1)
  const [resolving, setResolving] = useState<Damaged | null>(null)
  const query = useGet<Paged<Damaged>>('/damaged-stock', { pageNumber: page, pageSize: 50 })
  return (
    <>
      <PageHeader title="Damaged stock" description="Kept apart from good stock and cannot be issued until it is repaired." />
      <Card flush>
        <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => `${r.storeId}-${r.lotId}`} empty={<Empty title="No damaged stock" />} columns={[
            { header: 'Item', cell: (r) => <><span className="font-semibold text-ink">{r.itemName}</span><span className="block text-xs text-muted">{r.sku}</span></> },
            { header: 'Store', cell: (r) => r.storeName },
            { header: 'Batch', cell: (r) => <>{r.lotNo}{r.serials.length > 0 && <span className="block text-xs text-muted">{r.serials.join(', ')}</span>}</> },
            { header: 'Quantity', num: true, cell: (r) => <><b className="text-damaged">{fmtQty(r.quantity)}</b> {r.unitName}</> },
            { header: 'Value (৳)', num: true, cell: (r) => fmtMoney(r.value) },
            { header: '', className: 'w-px', cell: (r) => can('DAMAGED_STOCK', 'RESOLVE') && <Button size="sm" variant="outline" icon={<Wrench className="size-3.5" />} onClick={() => setResolving(r)}>Resolve</Button> },
          ]} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage} />
        </>}</Loaded>
      </Card>
      {resolving && (
        <ResolveDialog title={`Resolve damaged ${resolving.itemName}`} max={resolving.quantity} serials={resolving.serials} onClose={() => setResolving(null)}
          options={[
            { value: 'Repaired', label: 'Repaired', hint: `Moves it to the good stock of ${resolving.storeName}.` },
            { value: 'WrittenOff', label: 'Written off', hint: 'Removes it from stock.' },
          ]}
          submit={(body) => api.post('/damaged-stock/resolve', { ...body, storeId: resolving.storeId, lotId: resolving.lotId })} />
      )}
    </>
  )
}

function ResolveDialog({ title, max, serials, options, submit, onClose }: {
  title: string; max: number; serials: string[]; options: { value: string; label: string; hint: string }[]
  submit: (body: { action: string; quantity: number; serialNumbers: string[]; remarks: string }) => Promise<unknown>; onClose: () => void
}) {
  const [action, setAction] = useState('')
  const [quantity, setQuantity] = useState(String(max))
  const [chosen, setChosen] = useState<string[]>([])
  const [remarks, setRemarks] = useState('')
  const isSerial = serials.length > 0
  const amount = isSerial ? chosen.length : Number(quantity)
  const save = useAction(() => submit({ action, quantity: amount, serialNumbers: chosen, remarks: remarks.trim() }), { success: 'Saved', onDone: onClose })
  return (
    <Dialog open onClose={onClose} title={title} description={`${fmtQty(max)} to settle. You can settle it in parts.`}
      footer={<><Button variant="outline" onClick={onClose}>Cancel</Button>
        <Button disabled={!action || !remarks.trim() || !(amount > 0) || amount > max} loading={save.isPending} onClick={() => save.mutate(undefined)}>Save</Button></>}>
      <div className="space-y-4">
        <Field label="What happened" required hint={options.find((o) => o.value === action)?.hint}>
          <Select value={action} onChange={(e) => setAction(e.target.value)}><option value="">Select</option>{options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select>
        </Field>
        {isSerial ? (
          <Field group label={`Serial numbers (${chosen.length} chosen)`} required>
            <div className="flex flex-wrap gap-1.5">
              {serials.map((s) => (
                <button key={s} type="button" aria-pressed={chosen.includes(s)} onClick={() => setChosen(chosen.includes(s) ? chosen.filter((x) => x !== s) : [...chosen, s])}
                  className={cn('rounded-md border px-2 py-1 text-xs font-semibold', chosen.includes(s) ? 'border-brand bg-brand text-white' : 'border-line text-ink')}>{s}</button>
              ))}
            </div>
          </Field>
        ) : (
          <Field label="Quantity" required error={amount > max ? `At most ${fmtQty(max)}` : undefined}><Input type="number" min={0} max={max} step="any" value={quantity} onChange={(e) => setQuantity(e.target.value)} /></Field>
        )}
        <Field label="Remarks" required><Textarea maxLength={1000} value={remarks} onChange={(e) => setRemarks(e.target.value)} /></Field>
      </div>
    </Dialog>
  )
}
