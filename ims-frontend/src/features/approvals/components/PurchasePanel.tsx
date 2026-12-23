import { Download, ExternalLink, Eye, Info } from 'lucide-react'
import { toast } from 'sonner'
import { ApprovalSteps, DecisionBar } from '@/components/common/Approval'
import { IconButton, LinkButton } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Facts, Loaded, StatusBadge } from '@/components/ui/display'
import { FileIcon, fileSize } from '@/features/purchases/components/Attachments'
import { useFilePreview } from '@/features/purchases/components/FilePreview'
import type { Purchase } from '@/features/purchases/types'
import { purchaseRoute } from '@/features/purchases/pages/PurchasesPage'
import { useGet } from '@/hooks/useApi'
import type { ApiError } from '@/shared/api/client'
import { downloadFile } from '@/shared/lib/export'
import { fmtDate, fmtMoney, fmtPrice, fmtQty } from '@/shared/lib/utils'

/** Shown when the panel was opened with Approve: the details come first, the decision at the bottom. */
export function ApproveNotice() {
  return (
    <p className="flex gap-2.5 rounded-xl bg-brand-soft px-4 py-3 font-medium text-brand-dark">
      <Info className="mt-px size-[18px] shrink-0" />Check the details, then approve with the button at the bottom.
    </p>
  )
}

/** Everything an approver needs to decide, without leaving the list. */
export function PurchasePanel({ id, approving, onClose }: { id: number; approving?: boolean; onClose: () => void }) {
  const query = useGet<Purchase>(`/purchases/${id}`)
  const { open, preview } = useFilePreview()
  const p = query.data
  return (
    <Dialog open wide dismissable onClose={onClose} title={p ? `${approving ? 'Approve ' : ''}${p.referenceNo}` : 'Purchase'} description={p ? `${p.supplierName}, ${fmtDate(p.purchaseDate)}` : undefined}
      footer={p?.status === 'Submitted' && <div className="flex flex-wrap justify-end gap-2 max-sm:w-full max-sm:*:flex-1"><DecisionBar baseUrl="/purchases" id={p.id} version={p.version} onDone={onClose} /></div>}>
      <Loaded query={query}>{(p) => (
        <div className="space-y-6">
          {approving && p.status === 'Submitted' && <ApproveNotice />}
          <div className="flex flex-wrap items-center justify-between gap-3">
            <StatusBadge status={p.status} />
            <LinkButton variant="ghost" size="sm" to={`${purchaseRoute(p)}/${p.id}`} icon={<ExternalLink className="size-4" />}>Open full page</LinkButton>
          </div>
          {p.approvalSteps.length > 0 && <ApprovalSteps steps={p.approvalSteps} />}
          <Facts items={[['Supplier', p.supplierName], ['Invoice number', p.supplierInvoiceNo], ['Purchase date', fmtDate(p.purchaseDate)],
            ['Total', `৳ ${fmtMoney(p.totalAmount)}`], ...(p.remarks ? [['Remarks', p.remarks] as [string, string]] : [])]} />

          <section>
            <h3 className="mb-2 font-bold text-ink">Items ({p.items.length})</h3>
            <ul className="divide-y divide-line rounded-xl border border-line">
              {p.items.map((i) => (
                <li key={i.id} className="grid grid-cols-[minmax(0,1fr)_auto] gap-x-4 px-4 py-3">
                  <span className="min-w-0">
                    <span className="block font-semibold text-ink">{i.itemName}</span>
                    <span className="block text-xs text-muted">{i.sku}, {i.categoryName}</span>
                    {i.supplierId && <span className="block text-xs font-semibold text-ink">Supplier: {i.supplierName}</span>}
                    {i.batchNo && <span className="block text-xs">Batch {i.batchNo}{i.expiryDate && `, expires ${fmtDate(i.expiryDate)}`}</span>}
                  </span>
                  <span className="num">
                    <b className="text-ink">৳ {fmtMoney(i.lineTotal)}</b>
                    <span className="block text-xs text-muted">{fmtQty(i.quantity)} {i.unitName} × {fmtPrice(i.unitPrice)}</span>
                  </span>
                </li>
              ))}
              <li className="flex justify-between px-4 py-3 font-bold text-ink"><span>Total</span><span className="num">৳ {fmtMoney(p.totalAmount)}</span></li>
            </ul>
          </section>

          <section>
            <h3 className="mb-2 font-bold text-ink">Attachments ({p.documents.length})</h3>
            {p.documents.length === 0 ? <p className="font-medium text-transit">No invoice is attached.</p> : (
              <ul className="space-y-2">
                {p.documents.map((d) => (
                  <li key={d.id} className="flex items-center gap-3 rounded-lg border border-line px-3 py-2">
                    <FileIcon name={d.fileName} />
                    <span className="min-w-0 flex-1"><button type="button" className="block max-w-full truncate text-left font-medium text-ink hover:text-brand hover:underline" onClick={() => open({ name: d.fileName, url: `/purchases/${p.id}/invoices/${d.id}` })}>{d.fileName}</button><span className="text-xs text-muted">{fileSize(d.size)}</span></span>
                    <IconButton label={`View ${d.fileName}`} onClick={() => open({ name: d.fileName, url: `/purchases/${p.id}/invoices/${d.id}` })}><Eye className="size-4" /></IconButton>
                    <IconButton label={`Download ${d.fileName}`} onClick={() => downloadFile(`/purchases/${p.id}/invoices/${d.id}`, d.fileName).catch((e: ApiError) => toast.error(e.message))}><Download className="size-4" /></IconButton>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </div>
      )}</Loaded>
      {preview}
    </Dialog>
  )
}
