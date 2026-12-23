import { useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { CheckCheck, PackageCheck } from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'
import { PrintButton } from '@/components/common/Print'
import { Button } from '@/components/ui/button'
import { Card, Empty, FlowBar, Loaded, PageHeader, Pagination, StatusBadge, Table, Tabs } from '@/components/ui/display'
import { Field, Input, Select, Textarea } from '@/components/ui/form'
import { TransferView } from '@/features/transfers/components/TransferView'
import { EditDispatchedDialog } from '@/features/transfers/components/EditDispatchedDialog'
import { transferColumns } from '@/features/transfers/pages/TransfersPage'
import type { Transfer, TransferItem, TransferRow } from '@/features/transfers/types'
import { useAction, useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { fmtQty, round3 } from '@/shared/lib/utils'
import type { Paged } from '@/shared/types'

export function ReceivingPage() {
  const [tab, setTab] = useState<'pending' | 'done'>('pending')
  const [page, setPage] = useState(1)
  const query = useGet<Paged<TransferRow>>('/receiving', { pending: tab === 'pending', pageNumber: page })
  return (
    <>
      <PageHeader title="Receiving" description="Deliveries to you, your department or your stores. Confirm how much really arrived." />
      <Tabs value={tab} onChange={(t) => { setTab(t); setPage(1) }} tabs={[{ value: 'pending', label: 'To confirm' }, { value: 'done', label: 'Received' }]} />
      <Card flush>
        <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => r.id} columns={transferColumns((r) => `${R.RECEIVING}/${r.id}`)}
            empty={<Empty title={tab === 'pending' ? 'Nothing to confirm' : 'No completed deliveries'} />} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage} />
        </>}</Loaded>
      </Card>
    </>
  )
}

export function ReceiveDetailPage() {
  const { id } = useParams()
  const query = useGet<Transfer>(`/receiving/${id}`)
  return <Loaded query={query}>{(t) => <ReceiveDetail key={t.version} transfer={t} />}</Loaded>
}

type Outcome = '' | 'good' | 'damaged' | 'short'
interface Entry { good: string; damaged: string; short: string; remarks: string; serials: Record<string, Outcome> }
const emptyEntry: Entry = { good: '', damaged: '', short: '', remarks: '', serials: {} }

function ReceiveDetail({ transfer: t }: { transfer: Transfer }) {
  const { can, user } = usePermissions()
  const navigate = useNavigate()
  const open = t.status === 'Dispatched' || t.status === 'PartiallyReceived'
  const remainingEdits = t.remainingEdits ?? 3
  const pending = t.items.filter((i) => i.inTransit > 0)
  const waiting = t.items.filter((i) => i.approval === 'Pending')
  const [entries, setEntries] = useState<Record<number, Entry>>({})
  const [remarks, setRemarks] = useState('')
  const [editDispatched, setEditDispatched] = useState(false)

  const entryOf = (i: TransferItem) => entries[i.id] ?? emptyEntry
  const patch = (i: TransferItem, p: Partial<Entry>) => setEntries((old) => ({ ...old, [i.id]: { ...(old[i.id] ?? emptyEntry), ...p } }))
  const pendingSerials = (i: TransferItem) => {
    const done = new Set(t.receipts.flatMap((r) => r.items.filter((x) => x.transferItemId === i.id).flatMap((x) => [...x.goodSerials, ...x.damagedSerials, ...x.shortSerials])))
    return i.serialNumbers.filter((s) => !done.has(s))
  }
  const serialsOf = (i: TransferItem, outcome: Outcome) => pendingSerials(i).filter((s) => entryOf(i).serials[s] === outcome)
  const amounts = (i: TransferItem) => {
    if (i.serialNumbers.length > 0) return { good: serialsOf(i, 'good').length, damaged: serialsOf(i, 'damaged').length, short: serialsOf(i, 'short').length }
    const e = entryOf(i)
    return { good: Number(e.good) || 0, damaged: Number(e.damaged) || 0, short: Number(e.short) || 0 }
  }
  const sum = (i: TransferItem) => { const a = amounts(i); return round3(a.good + a.damaged + a.short) }
  // Sent 100, confirmed 90: the receiver must say where the other 10 are.
  const left = (i: TransferItem) => Math.max(0, round3(i.inTransit - sum(i)))
  const asksRemarks = (i: TransferItem) => { const a = amounts(i); return a.damaged + a.short > 0 || (sum(i) > 0 && left(i) > 0) }
  const needsRemarks = (i: TransferItem) => asksRemarks(i) && !entryOf(i).remarks.trim()
  const filled = pending.filter((i) => sum(i) > 0)
  const untouched = filled.length > 0 ? pending.filter((i) => sum(i) === 0) : []
  const needsReceiptRemarks = untouched.length > 0 && !remarks.trim()
  const invalid = filled.length === 0 || filled.some((i) => sum(i) > i.inTransit || needsRemarks(i)) || needsReceiptRemarks

  const allGood = () => setEntries(Object.fromEntries(pending.map((i) => [i.id, { ...emptyEntry, good: String(i.inTransit), serials: Object.fromEntries(pendingSerials(i).map((s) => [s, 'good' as Outcome])) }])))
  const confirm = useAction(() => api.post(`/receiving/${t.id}/confirm`, {
    version: t.version, remarks,
    items: filled.map((i) => ({
      transferItemId: i.id, remarks: entryOf(i).remarks,
      goodQuantity: amounts(i).good, damagedQuantity: amounts(i).damaged, shortQuantity: amounts(i).short,
      goodSerials: serialsOf(i, 'good'), damagedSerials: serialsOf(i, 'damaged'), shortSerials: serialsOf(i, 'short'),
    })),
  }), { success: 'Receipt saved', onDone: () => navigate(R.RECEIVING) })

  return (
    <>
      <PageHeader back={R.RECEIVING} title={<span className="flex flex-wrap items-center gap-3">{t.voucherNo}<StatusBadge status={t.status} /></span>} actions={<>
        {user?.isSuperAdmin && open && remainingEdits > 0 && <Button variant="outline" onClick={() => setEditDispatched(true)}>Edit dispatched quantities ({remainingEdits} left)</Button>}
        <PrintButton label="Print voucher" />
      </>} />
      <div className="space-y-5">
        {waiting.length > 0 && <p className="no-print rounded-lg bg-transit-soft px-4 py-3 font-medium text-transit">{waiting.map((i) => i.itemName).join(', ')}: still waiting for approval, so {waiting.length === 1 ? 'it is' : 'they are'} not on the way yet. You can receive the rest now.</p>}
        {open && pending.length > 0 && can('RECEIVING', 'RECEIVE') && (
          <Card className="no-print" title="Confirm what arrived" actions={<Button size="sm" variant="outline" icon={<CheckCheck className="size-4" />} onClick={allGood}>Everything arrived good</Button>} flush>
            <div className="divide-y divide-line">
              {pending.map((i) => {
                const e = entryOf(i)
                const a = amounts(i)
                const over = sum(i) > i.inTransit
                return (
                  <div key={i.id} className="grid gap-4 px-4 py-4 sm:px-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.4fr)]">
                    <div>
                      <p className="font-semibold text-ink">{i.itemName}</p>
                      <p className="text-xs text-muted">{i.lotNo}</p>
                      <p className="mt-1 mb-2">Sent <b>{fmtQty(i.quantity)}</b> {i.unitName}, to confirm <b className="text-transit">{fmtQty(i.inTransit)}</b></p>
                      <FlowBar good={i.goodQuantity + a.good} damaged={i.damagedQuantity + a.damaged} short={i.shortQuantity + a.short} transit={Math.max(0, round3(i.inTransit - sum(i)))} />
                    </div>
                    <div className="space-y-3">
                      {i.serialNumbers.length > 0 ? (
                        <div className="grid gap-2 sm:grid-cols-2">
                          {pendingSerials(i).map((s) => (
                            <label key={s} className="flex items-center justify-between gap-2 rounded-lg border border-line py-1 pr-1 pl-3">
                              <span className="truncate font-semibold text-ink">{s}</span>
                              <Select className="!h-8 !w-32" value={e.serials[s] ?? ''} onChange={(ev) => patch(i, { serials: { ...e.serials, [s]: ev.target.value as Outcome } })}>
                                <option value="">Not yet</option><option value="good">Good</option><option value="damaged">Damaged</option><option value="short">Short</option>
                              </Select>
                            </label>
                          ))}
                        </div>
                      ) : (
                        <div className="grid grid-cols-3 gap-2 sm:gap-3">
                          {(['good', 'damaged', 'short'] as const).map((key) => (
                            <Field key={key} label={key === 'good' ? 'Good' : key === 'damaged' ? 'Damaged' : 'Short'}>
                              <Input type="number" inputMode="decimal" min={0} step="any" className="text-right" value={e[key]} onChange={(ev) => patch(i, { [key]: ev.target.value })} />
                            </Field>
                          ))}
                        </div>
                      )}
                      {over && <p role="alert" className="text-xs font-semibold text-damaged">Only {fmtQty(i.inTransit)} is still to be confirmed.</p>}
                      {asksRemarks(i) && (
                        <Field label={a.damaged + a.short > 0 ? 'What happened' : `Where are the remaining ${fmtQty(left(i))}?`} required
                          error={needsRemarks(i) ? (a.damaged + a.short > 0 ? 'Write what was short or damaged' : `${fmtQty(i.inTransit)} sent, ${fmtQty(sum(i))} confirmed: write where the remaining ${fmtQty(left(i))} is`) : undefined}>
                          <Input maxLength={1000} value={e.remarks} placeholder={a.damaged + a.short > 0 ? 'For example: 10 received, 12 were sent' : 'For example: 10 still with the carrier, coming tomorrow'} onChange={(ev) => patch(i, { remarks: ev.target.value })} />
                        </Field>
                      )}
                    </div>
                  </div>
                )
              })}
            </div>
            <div className="flex flex-wrap items-end gap-4 border-t border-line px-4 py-4 max-sm:*:w-full sm:px-5">
              <Field label="Receipt remarks" className="min-w-60 flex-1" required={untouched.length > 0}
                error={needsReceiptRemarks ? `${untouched.map((i) => i.itemName).join(', ')} not confirmed: write where ${untouched.length === 1 ? 'it is' : 'they are'}` : undefined}>
                <Textarea rows={1} maxLength={1000} value={remarks} onChange={(e) => setRemarks(e.target.value)} />
              </Field>
              <Button variant="success" icon={<PackageCheck className="size-4" />} disabled={invalid} loading={confirm.isPending} onClick={() => confirm.mutate(undefined)}>Confirm receipt</Button>
            </div>
            <p className="px-5 pb-4 text-xs text-muted">Whatever you leave empty stays in transit, so you can confirm a delivery in parts, but you must write where the rest is. {t.dispatchedByName === (user?.fullName ?? user?.username) && 'The person who dispatched a voucher cannot confirm it.'}</p>
          </Card>
        )}
        <TransferView transfer={t} />
      </div>
      <EditDispatchedDialog open={editDispatched} onClose={() => setEditDispatched(false)} transfer={t} url="/receiving" />
    </>
  )
}
