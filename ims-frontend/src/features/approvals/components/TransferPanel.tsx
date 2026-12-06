import { ExternalLink } from 'lucide-react'
import { ApprovalSteps, DecisionBar } from '@/components/common/Approval'
import { LinkButton } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { CategoryBadge, Facts, Loaded, StatusBadge } from '@/components/ui/display'
import { LineApprovalBadge, LineDecisionBar } from '@/features/transfers/components/LineDecision'
import { kindOf, type Kind } from '@/features/transfers/config'
import { receiverOf, type Transfer } from '@/features/transfers/types'
import { useGet } from '@/hooks/useApi'
import { fmtDateTime, fmtMoney, fmtPrice, fmtQty } from '@/shared/lib/utils'
import { ApproveNotice } from './PurchasePanel'

/** A stock issue or distribution voucher, with the decision buttons. */
export function TransferPanel({ kind, project, id, approving, onClose }: { kind: Kind; project?: boolean; id: number; approving?: boolean; onClose: () => void }) {
  const k = kindOf(kind, project)
  const query = useGet<Transfer>(`${k.api}/${id}`)
  const t = query.data
  const total = t?.items.reduce((sum, i) => sum + i.quantity * i.unitCost, 0) ?? 0
  return (
    <Dialog open wide dismissable onClose={onClose} title={t ? `${approving ? 'Approve ' : ''}${t.voucherNo}` : k.title} description={t ? `${t.fromStoreName} to ${receiverOf(t)}` : undefined}
      footer={t && <div className="flex flex-wrap justify-end gap-2 empty:hidden max-sm:w-full max-sm:*:flex-1">{t.status === 'Submitted' && <DecisionBar baseUrl={k.api} id={t.id} version={t.version} onDone={onClose} />}<LineDecisionBar transfer={t} onDone={onClose} /></div>}>
      <Loaded query={query}>{(t) => (
        <div className="space-y-6">
          {approving && (t.status === 'Submitted' || t.items.some((i) => i.approval === 'Pending')) && <ApproveNotice />}
          <div className="flex flex-wrap items-center justify-between gap-3">
            <StatusBadge status={t.status} />
            <LinkButton variant="ghost" size="sm" to={`${k.route}/${t.id}`} icon={<ExternalLink className="size-4" />}>Open full page</LinkButton>
          </div>
          {t.approvalSteps.length > 0 && <ApprovalSteps steps={t.approvalSteps} />}
          <Facts items={[['From', t.fromStoreName], ['To', receiverOf(t)], ['Prepared by', t.createdByName], ['Prepared on', fmtDateTime(t.createdAt)], ...(t.approverName ? [['Approver', t.approverName] as [string, string]] : []),
            ['Value', `৳ ${fmtMoney(total)}`], ...(t.remarks ? [['Remarks', t.remarks] as [string, string]] : [])]} />
          <section>
            <h3 className="mb-2 font-bold text-ink">Items ({t.items.length})</h3>
            <ul className="divide-y divide-line rounded-xl border border-line">
              {t.items.map((i) => (
                <li key={i.id} className="grid grid-cols-[minmax(0,1fr)_auto] gap-x-4 px-4 py-3">
                  <span className="min-w-0">
                    <span className="flex flex-wrap items-center gap-2"><b className="text-ink">{i.itemName}</b><CategoryBadge name={i.categoryName} /></span>
                    <span className="block text-xs text-muted">{i.sku}, batch {i.lotNo}</span>
                    {i.approval !== 'NotRequired' && <span className="mt-1 block"><LineApprovalBadge approval={i.approval} /></span>}
                    {i.serialNumbers.length > 0 && <span className="block text-xs break-words">Serials: {i.serialNumbers.join(', ')}</span>}
                  </span>
                  <span className="num">
                    <b className="text-ink">{fmtQty(i.quantity)} {i.unitName}</b>
                    <span className="block text-xs text-muted">× {fmtPrice(i.unitCost)} = ৳ {fmtMoney(i.quantity * i.unitCost)}</span>
                  </span>
                </li>
              ))}
              <li className="flex justify-between px-4 py-3 font-bold text-ink"><span>Total</span><span className="num">৳ {fmtMoney(total)}</span></li>
            </ul>
          </section>
        </div>
      )}</Loaded>
    </Dialog>
  )
}
