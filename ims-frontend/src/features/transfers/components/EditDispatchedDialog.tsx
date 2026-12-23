import { useEffect, useState } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Field, Input, Picker, Textarea } from '@/components/ui/form'
import { useLookups, storeLabel } from '@/hooks/useApi'
import { useAction } from '@/hooks/useApi'
import { api } from '@/shared/api/client'
import { fmtQty } from '@/shared/lib/utils'
import type { Transfer } from '../types'

export function EditDispatchedDialog({ open, onClose, transfer, url }: { open: boolean; onClose: () => void; transfer: Transfer; url: string }) {
  const [values, setValues] = useState<Record<number, { quantity: string; serials: string }>>({})
  const { stores } = useLookups()
  const [toStoreId, setToStoreId] = useState<number | null>(transfer.toStoreId)
  const [remarks, setRemarks] = useState(transfer.remarks ?? '')
  const [issueDate, setIssueDate] = useState(transfer.createdAt.slice(0, 10))
  useEffect(() => {
    if (open) {
      setValues(Object.fromEntries(transfer.items.map(i => [i.id, { quantity: String(i.quantity), serials: i.serialNumbers.join(', ') }])))
      setToStoreId(transfer.toStoreId); setRemarks(transfer.remarks ?? ''); setIssueDate(transfer.createdAt.slice(0, 10))
    }
  }, [open, transfer])
  const save = useAction(() => api.post(`${url}/${transfer.id}/edit-dispatched`, {
    version: transfer.version,
    toStoreId, remarks, issueDate: issueDate || null,
    items: transfer.items.map(i => ({ transferItemId: i.id, quantity: Number(values[i.id]?.quantity ?? i.quantity),
      serialNumbers: (values[i.id]?.serials ?? i.serialNumbers.join(', ')).split(',').map(s => s.trim()).filter(Boolean) })),
  }), { success: 'Dispatched quantities updated', onDone: onClose })
  const editLimit = transfer.editLimit ?? 3
  const remainingEdits = transfer.remainingEdits ?? editLimit
  return <Dialog open={open} onClose={onClose} title="Edit voucher"
    footer={<><Button variant="outline" onClick={onClose}>Cancel</Button><Button loading={save.isPending} onClick={() => save.mutate()}>Save changes</Button></>}>
    <div className="space-y-4">
      {transfer.type === 'StockIssue' && <Field group label="To sub-store" required><Picker label="To sub-store" value={toStoreId} onChange={setToStoreId}
        options={stores.filter(s => s.type === 'Sub').map(s => ({ value: s.id, label: storeLabel(stores, s), hint: s.code }))} /></Field>}
      {transfer.type === 'StockIssue' && <Field label="Issue date" required><Input type="date" value={issueDate} onChange={e => setIssueDate(e.target.value)} /></Field>}
      <Field label="Remarks"><Textarea rows={2} maxLength={1000} value={remarks} onChange={e => setRemarks(e.target.value)} /></Field>
      {transfer.items.filter(i => i.approval !== 'Pending' && i.approval !== 'Rejected').map(i => {
        const value = values[i.id] ?? { quantity: String(i.quantity), serials: i.serialNumbers.join(', ') }
        return <div key={i.id} className="grid gap-2 rounded-lg border border-line p-3 sm:grid-cols-2">
          <div><p className="font-semibold text-ink">{i.itemName}</p><p className="text-xs text-muted">{i.lotNo} · currently {fmtQty(i.quantity)} {i.unitName}</p></div>
          <Field label={`New quantity (${i.unitName})`} hint={`Edit limit: ${editLimit} times · ${remainingEdits} remaining`}>
            <Input type="number" min="0.001" step="any" value={value.quantity}
              onChange={e => setValues(old => ({ ...old, [i.id]: { ...value, quantity: e.target.value } }))} />
          </Field>
          {i.serialNumbers.length > 0 && <Field label="Serial numbers" className="sm:col-span-2"><Input value={value.serials}
            onChange={e => setValues(old => ({ ...old, [i.id]: { ...value, serials: e.target.value } }))} /><span className="text-xs text-muted">Separate serial numbers with commas.</span></Field>}
        </div>
      })}
    </div>
  </Dialog>
}
