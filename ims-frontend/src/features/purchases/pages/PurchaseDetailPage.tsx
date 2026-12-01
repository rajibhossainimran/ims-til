import { useRef, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { Download, FileText, Pencil, Send, Trash2, Upload } from 'lucide-react'
import { toast } from 'sonner'
import { APP_ROUTES as R } from '@/app/config/constants'
import { ApprovalSteps, DecisionBar, HistoryCard } from '@/components/common/Approval'
import { PrintButton, PrintHeader, Signatures } from '@/components/common/Print'
import { Button, IconButton, LinkButton } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/dialog'
import { Card, Facts, Loaded, PageHeader, StatusBadge, Table } from '@/components/ui/display'
import { useAction, useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api, type ApiError } from '@/shared/api/client'
import { downloadFile } from '@/shared/lib/export'
import { fmtDate, fmtDateTime, fmtMoney, fmtPrice, fmtQty } from '@/shared/lib/utils'
import type { Purchase } from '../types'

const MAX_BYTES = 10 * 1024 * 1024

export function PurchaseDetailPage() {
  const { id } = useParams()
  const query = useGet<Purchase>(`/purchases/${id}`)
  return <Loaded query={query}>{(p) => <Detail purchase={p} />}</Loaded>
}

function Detail({ purchase: p }: { purchase: Purchase }) {
  const { can } = usePermissions()
  const navigate = useNavigate()
  const file = useRef<HTMLInputElement>(null)
  const [asking, setAsking] = useState<'submit' | 'delete' | null>(null)
  const url = `/purchases/${p.id}`
  const editable = p.status === 'Draft' || p.status === 'Returned'
  const submit = useAction((remarks: string) => api.post(`${url}/submit`, { remarks }), { success: 'Submitted for approval', onDone: () => setAsking(null) })
  const remove = useAction(() => api.delete(url), { success: 'Purchase deleted', onDone: () => navigate(R.PURCHASES, { replace: true }) })
  const removeFile = useAction((docId: number) => api.delete(`${url}/invoices/${docId}`), { success: 'File removed' })
  const upload = useAction((f: File) => {
    const form = new FormData()
    form.append('file', f)
    return api.post(`${url}/invoices`, form, { timeout: 120000 })
  }, { success: 'Invoice uploaded' })

  const choose = (f?: File) => {
    if (file.current) file.current.value = ''
    if (!f) return
    if (f.size > MAX_BYTES) toast.error('The file is larger than 10 MB.')
    else upload.mutate(f)
  }
  const canUpload = editable && can('PURCHASE', 'UPDATE')

  return (
    <>
      <PageHeader back={R.PURCHASES} title={<span className="flex flex-wrap items-center gap-3">{p.referenceNo}<StatusBadge status={p.status} /></span>}
        actions={<>
          <PrintButton />
          {editable && can('PURCHASE', 'DELETE') && p.approvalSteps.length === 0 && <Button variant="danger" icon={<Trash2 className="size-4" />} onClick={() => setAsking('delete')}>Delete</Button>}
          {editable && can('PURCHASE', 'UPDATE') && <LinkButton variant="outline" to={`${R.PURCHASES}/${p.id}/edit`} icon={<Pencil className="size-4" />}>Edit</LinkButton>}
          {editable && can('PURCHASE', 'SUBMIT') && <Button icon={<Send className="size-4" />} onClick={() => setAsking('submit')}>Submit</Button>}
          {p.status === 'Submitted' && <DecisionBar baseUrl="/purchases" id={p.id} version={p.version} />}
        </>} />
      <PrintHeader title="Purchase" subtitle={p.referenceNo} />
      <div className="space-y-5">
        {p.approvalSteps.length > 0 && <div className="no-print"><ApprovalSteps steps={p.approvalSteps} /></div>}
        <Card>
          <Facts items={[['Supplier', p.supplierName], ['Invoice number', p.supplierInvoiceNo], ['Purchase date', fmtDate(p.purchaseDate)],
            ['Approved', p.approvedAt ? fmtDateTime(p.approvedAt) : ''], ...(p.remarks ? [['Remarks', p.remarks] as [string, string]] : [])]} />
        </Card>
        <Card title="Items" flush>
          <Table rows={p.items} rowKey={(r) => r.id} columns={[
            { header: 'Item', cell: (r) => <>
              <span className="font-semibold text-ink">{r.itemName}</span><span className="block text-xs text-muted">{r.sku}, {r.categoryName}</span>
              {r.batchNo && <span className="block text-xs">Batch {r.batchNo}{r.expiryDate && `, expires ${fmtDate(r.expiryDate)}`}</span>}
              {r.serialNumbers.length > 0 && <span className="block max-w-md text-xs break-words">Serials: {r.serialNumbers.join(', ')}</span>}
            </> },
            { header: 'Quantity', num: true, cell: (r) => <>{fmtQty(r.quantity)} {r.unitName}{r.unitName !== r.baseUnitName && <span className="block text-xs text-muted">{fmtQty(r.baseQuantity)} {r.baseUnitName}</span>}</> },
            { header: 'Unit price', num: true, cell: (r) => fmtPrice(r.unitPrice) },
            { header: 'Total (৳)', num: true, cell: (r) => fmtMoney(r.lineTotal) },
          ]} footer={<tr><td className="px-4 py-3" colSpan={3}>Total</td><td className="num px-4 py-3">{fmtMoney(p.totalAmount)}</td></tr>} />
        </Card>
        <Signatures labels={['Prepared by', 'Checked by', 'Approved by']} />
        <div className="no-print grid items-start gap-5 lg:grid-cols-2">
          <Card title="Invoice PDF" actions={canUpload && <>
            <input ref={file} type="file" accept="application/pdf,.pdf" className="hidden" aria-label="Invoice PDF" onChange={(e) => choose(e.target.files?.[0])} />
            <Button size="sm" variant="outline" icon={<Upload className="size-3.5" />} loading={upload.isPending} onClick={() => file.current?.click()}>Upload PDF</Button>
          </>}>
            {p.documents.length === 0 ? <p className="text-muted">No invoice uploaded.</p> : (
              <ul className="space-y-2">
                {p.documents.map((d) => (
                  <li key={d.id} className="flex items-center gap-3 rounded-lg border border-line px-3 py-2">
                    <FileText className="size-5 shrink-0 text-damaged" />
                    <span className="min-w-0 flex-1"><span className="block truncate font-medium text-ink">{d.fileName}</span><span className="text-xs text-muted">{Math.ceil(d.size / 1024)} KB, {fmtDate(d.uploadedAt)}</span></span>
                    <IconButton label={`Download ${d.fileName}`} onClick={() => downloadFile(`${url}/invoices/${d.id}`, d.fileName).catch((e: ApiError) => toast.error(e.message))}><Download className="size-4" /></IconButton>
                    {canUpload && <IconButton label={`Remove ${d.fileName}`} onClick={() => removeFile.mutate(d.id)}><Trash2 className="size-4" /></IconButton>}
                  </li>
                ))}
              </ul>
            )}
          </Card>
          <HistoryCard url={`${url}/history`} />
        </div>
      </div>
      <ConfirmDialog open={asking === 'submit'} onClose={() => setAsking(null)} title="Submit for approval" confirmLabel="Submit" remarks="optional" loading={submit.isPending}
        message={<>It cannot be edited while it is with the approvers.{p.documents.length === 0 && <b className="mt-2 block text-transit">No invoice PDF is attached.</b>}</>} onConfirm={submit.mutate} />
      <ConfirmDialog open={asking === 'delete'} onClose={() => setAsking(null)} danger title="Delete draft" confirmLabel="Delete" loading={remove.isPending}
        message={<>Delete <b>{p.referenceNo}</b> and its files?</>} onConfirm={() => remove.mutate(undefined)} />
    </>
  )
}
