import { useRef, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { Download, Eye, Pencil, Send, Trash2, Upload } from 'lucide-react'
import { toast } from 'sonner'
import { ApprovalSteps, DecisionBar, HistoryCard } from '@/components/common/Approval'
import { PrintButton, PrintHeader, Signatures } from '@/components/common/Print'
import { Button, IconButton, LinkButton } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/dialog'
import { Card, Facts, Loaded, PageHeader, StatusBadge, Table } from '@/components/ui/display'
import { useFilePreview } from '../components/FilePreview'
import { ACCEPT, FileIcon, MAX_FILES, acceptFiles, fileSize } from '../components/Attachments'
import { useAction, useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api, type ApiError } from '@/shared/api/client'
import { downloadFile } from '@/shared/lib/export'
import { fmtDate, fmtDateTime, fmtMoney, fmtPrice, fmtQty } from '@/shared/lib/utils'
import type { Purchase } from '../types'
import { purchaseRoute } from './PurchasesPage'


export function PurchaseDetailPage() {
  const { id } = useParams()
  const query = useGet<Purchase>(`/purchases/${id}`)
  return <Loaded query={query}>{(p) => <Detail purchase={p} />}</Loaded>
}

function Detail({ purchase: p }: { purchase: Purchase }) {
  const { user, can } = usePermissions()
  const navigate = useNavigate()
  const file = useRef<HTMLInputElement>(null)
  const [asking, setAsking] = useState<'submit' | 'delete' | null>(null)
  const url = `/purchases/${p.id}`
  const { open, preview } = useFilePreview()
  const view = (d: { id: number; fileName: string }) => open({ name: d.fileName, url: `${url}/invoices/${d.id}` })
  const base = purchaseRoute(p)
  const editable = p.status === 'Draft' || p.status === 'Returned' || p.status === 'Dispatched'
  const dispatchedEdit = p.status === 'Dispatched' && (can('PURCHASE', 'UPDATE') || !!user?.isSuperAdmin)
  const editEnabled = (p.status === 'Draft' || p.status === 'Returned' || dispatchedEdit) && p.remainingEdits > 0
  const submit = useAction((remarks: string) => api.post(`${url}/submit`, { remarks }), { success: 'Submitted for approval', onDone: () => setAsking(null) })
  const dispatch = useAction(() => api.post(`${url}/dispatch`), { success: 'Purchase dispatched' })
  const receive = useAction(() => api.post(`${url}/receive`), { success: 'Purchase received' })
  const remove = useAction(() => api.delete(url), { success: 'Purchase deleted', onDone: () => navigate(base, { replace: true }) })
  const removeFile = useAction((docId: number) => api.delete(`${url}/invoices/${docId}`), { success: 'File removed' })
  const upload = useAction(async (chosen: File[]) => {
    for (const f of chosen) {
      const form = new FormData()
      form.append('file', f)
      await api.post(`${url}/invoices`, form, { timeout: 120000 })
    }
  }, { success: 'Attached' })

  const choose = (chosen: File[]) => {
    if (file.current) file.current.value = ''
    const ok = acceptFiles(chosen, MAX_FILES - p.documents.length)
    if (ok.length) upload.mutate(ok)
  }
  const canUpload = editable && can('PURCHASE', 'UPDATE')

  return (
    <>
      <PageHeader back={base} title={<span className="flex flex-wrap items-center gap-3">{p.referenceNo}<StatusBadge status={p.status} /></span>}
        actions={<>
          <PrintButton />
          {p.status === 'Approved' && can('PURCHASE', 'UPDATE') && <Button variant="outline" loading={dispatch.isPending} onClick={() => dispatch.mutate(undefined)}>Dispatch</Button>}
          {p.status === 'Dispatched' && !!user?.isSuperAdmin && <Button loading={receive.isPending} onClick={() => receive.mutate(undefined)}>Receive</Button>}
          {editable && can('PURCHASE', 'DELETE') && p.approvalSteps.length === 0 && <Button variant="danger" icon={<Trash2 className="size-4" />} onClick={() => setAsking('delete')}>Delete</Button>}
          {editEnabled && can('PURCHASE', 'UPDATE') && <LinkButton variant="outline" to={`${base}/${p.id}/edit`} icon={<Pencil className="size-4" />}>Edit</LinkButton>}
          {editable && can('PURCHASE', 'SUBMIT') && <Button icon={<Send className="size-4" />} onClick={() => setAsking('submit')}>Submit</Button>}
          {p.status === 'Submitted' && <DecisionBar baseUrl="/purchases" id={p.id} version={p.version} />}
        </>} />
      <PrintHeader title={p.projectStoreId ? 'Project purchase' : 'Purchase'} subtitle={p.referenceNo} />
      <div className="space-y-5">
        {p.approvalSteps.length > 0 && <div className="no-print"><ApprovalSteps steps={p.approvalSteps} /></div>}
        <Card>
          <Facts items={[['Supplier', p.supplierName], ['Bought for', p.projectName ? `Project: ${p.projectName}` : 'Main store'], ['Invoice number', p.supplierInvoiceNo], ['Purchase date', fmtDate(p.purchaseDate)],
            ['Approved', p.approvedAt ? fmtDateTime(p.approvedAt) : ''], ...(p.remarks ? [['Remarks', p.remarks] as [string, string]] : [])]} />
        </Card>
        <Card title="Items" flush>
          <Table rows={p.items} rowKey={(r) => r.id} columns={[
            { header: 'Item', cell: (r) => <>
              <span className="font-semibold text-ink">{r.itemName}</span><span className="block text-xs text-muted">{r.sku}, {r.categoryName}</span>
              {r.batchNo && <span className="block text-xs">Batch {r.batchNo}{r.expiryDate && `, expires ${fmtDate(r.expiryDate)}`}</span>}
              {r.serialNumbers.length > 0 && <span className="block max-w-md text-xs break-words">Serials: {r.serialNumbers.join(', ')}</span>}
            </> },
            { header: 'Supplier', cell: (r) => <span className={r.supplierId ? 'font-semibold text-ink' : 'text-muted'}>{r.supplierName}</span> },
            { header: 'Remarks', cell: (r) => <span className="whitespace-pre-wrap">{r.remarks || '-'}</span> },
            { header: 'Quantity', num: true, cell: (r) => <>{fmtQty(r.quantity)} {r.unitName}{r.unitName !== r.baseUnitName && <span className="block text-xs text-muted">{fmtQty(r.baseQuantity)} {r.baseUnitName}</span>}</> },
            { header: 'Unit price', num: true, cell: (r) => fmtPrice(r.unitPrice) },
            { header: 'Total (৳)', num: true, cell: (r) => fmtMoney(r.lineTotal) },
          ]} footer={<tr><td className="px-4 py-3" colSpan={5}>Total</td><td className="num px-4 py-3">{fmtMoney(p.totalAmount)}</td></tr>} />
        </Card>
        <Signatures labels={['Prepared by', 'Checked by', 'Approved by']} />
        <div className="no-print grid items-start gap-5 lg:grid-cols-2">
          <Card title={`Attachments (${p.documents.length})`} actions={canUpload && p.documents.length < MAX_FILES && <>
            <input ref={file} type="file" multiple accept={ACCEPT} className="hidden" aria-label="Attach files" onChange={(e) => choose([...(e.target.files ?? [])])} />
            <Button size="sm" variant="outline" icon={<Upload className="size-3.5" />} loading={upload.isPending} onClick={() => file.current?.click()}>Add files</Button>
          </>}>
            {p.documents.length === 0 ? <p className="text-muted">No file attached.</p> : (
              <ul className="space-y-2">
                {p.documents.map((d) => (
                  <li key={d.id} className="flex items-center gap-3 rounded-lg border border-line px-3 py-2">
                    <FileIcon name={d.fileName} />
                    <span className="min-w-0 flex-1"><button type="button" className="block max-w-full truncate text-left font-medium text-ink hover:text-brand hover:underline" onClick={() => view(d)}>{d.fileName}</button><span className="text-xs text-muted">{fileSize(d.size)}, {fmtDate(d.uploadedAt)}</span></span>
                    <IconButton label={`View ${d.fileName}`} onClick={() => view(d)}><Eye className="size-4" /></IconButton>
                    <IconButton label={`Download ${d.fileName}`} onClick={() => downloadFile(`${url}/invoices/${d.id}`, d.fileName).catch((e: ApiError) => toast.error(e.message))}><Download className="size-4" /></IconButton>
                    {canUpload && <IconButton label={`Remove ${d.fileName}`} onClick={() => removeFile.mutate(d.id)}><Trash2 className="size-4" /></IconButton>}
                  </li>
                ))}
              </ul>
            )}
          </Card>
          <HistoryCard url={`${url}/history`} />
        </div>
        <Card title="Purchase edit history">
          <PurchaseEditHistory purchaseId={p.id} />
          <p className="mt-3 text-xs text-muted">Edits used: {p.editCount} / {p.editLimit} · Remaining: {p.remainingEdits}</p>
        </Card>
      </div>
      {preview}
      <ConfirmDialog open={asking === 'submit'} onClose={() => setAsking(null)} title="Submit for approval" confirmLabel="Submit" remarks="optional" loading={submit.isPending}
        message={<>It cannot be edited while it is with the approvers.{p.documents.length === 0 && <b className="mt-2 block text-transit">No invoice is attached.</b>}</>} onConfirm={submit.mutate} />
      <ConfirmDialog open={asking === 'delete'} onClose={() => setAsking(null)} danger title="Delete draft" confirmLabel="Delete" loading={remove.isPending}
        message={<>Delete <b>{p.referenceNo}</b> and its files?</>} onConfirm={() => remove.mutate(undefined)} />
    </>
  )
}

interface PurchaseEditHistoryEntry {
  fieldName: string; previousValue: string | null; updatedValue: string | null; editedByName: string; editedAt: string
}

function PurchaseEditHistory({ purchaseId }: { purchaseId: number }) {
  const query = useGet<PurchaseEditHistoryEntry[]>(`/purchases/${purchaseId}/edit-history`)
  return <Loaded query={query}>{(entries) => entries.length === 0 ? (
    <p className="text-muted">No purchase field edits recorded.</p>
  ) : (
    <div className="overflow-x-auto">
      <table className="w-full text-sm">
        <thead><tr className="text-left text-muted">{['Field', 'Previous value', 'Updated value', 'Edited by', 'Date & time'].map((h) => <th key={h} className="px-3 py-2">{h}</th>)}</tr></thead>
        <tbody>{entries.map((e, i) => (
          <tr key={`${e.editedAt}-${i}`} className="border-t border-line">
            <td className="px-3 py-2 font-medium">{e.fieldName}</td><td className="px-3 py-2">{e.previousValue ?? '—'}</td><td className="px-3 py-2">{e.updatedValue ?? '—'}</td><td className="px-3 py-2">{e.editedByName}</td><td className="whitespace-nowrap px-3 py-2">{fmtDateTime(e.editedAt)}</td>
          </tr>
        ))}</tbody>
      </table>
    </div>
  )}</Loaded>
}
