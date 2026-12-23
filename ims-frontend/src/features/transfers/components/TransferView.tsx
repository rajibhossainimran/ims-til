import { Card, Facts, FlowBar, Table, type Column } from '@/components/ui/display'
import { PrintHeader, Signatures } from '@/components/common/Print'
import { fmtDateTime, fmtMoney, fmtPrice, fmtQty } from '@/shared/lib/utils'
import { receiverOf, type Transfer, type TransferItem } from '../types'
import { LineApprovalBadge } from './LineDecision'

/** The voucher itself: printed as is, and shown to sender and receiver. */
export function TransferView({ transfer: t, showPrices }: { transfer: Transfer; showPrices?: boolean }) {
  const dispatched = !!t.dispatchedAt
  const editHistory = t.editHistory ?? []
  const columns: Column<TransferItem>[] = [
    { header: 'Item', cell: (r) => <>
      <span className="font-semibold text-ink">{r.itemName}</span><span className="block text-xs text-muted">{r.sku}, {r.categoryName}</span>
      {r.approval !== 'NotRequired' && <span className="no-print mt-1 block"><LineApprovalBadge approval={r.approval} /></span>}
      {r.serialNumbers.length > 0 && <span className="block max-w-md text-xs break-words">Serials: {r.serialNumbers.join(', ')}</span>}
    </> },
    { header: 'Batch', cell: (r) => r.lotNo },
    { header: 'Quantity', num: true, cell: (r) => <b>{fmtQty(r.quantity)} {r.unitName}</b> },
    ...(showPrices ? [
      { header: 'Price', num: true, cell: (r) => fmtPrice(r.unitCost) } as Column<TransferItem>,
      { header: 'Value (৳)', num: true, cell: (r) => fmtMoney(r.quantity * r.unitCost) } as Column<TransferItem>,
    ] : []),
    ...(dispatched ? [{ header: 'Delivery', cell: (r) => r.approval === 'Pending' ? <span className="text-xs font-semibold text-transit">Reserved, waiting for approval</span> : r.approval === 'Rejected' ? <span className="text-xs font-semibold text-damaged">Not sent</span> : <FlowBar good={r.goodQuantity} damaged={r.damagedQuantity} short={r.shortQuantity} transit={r.inTransit} /> } as Column<TransferItem>] : []),
  ]
  const total = t.items.reduce((sum, i) => sum + i.quantity * i.unitCost, 0)
  return (
    <>
      <PrintHeader title={t.type === 'StockIssue' ? 'Issue voucher' : 'Distribution voucher'} subtitle={t.voucherNo} />
      <Card>
        <Facts items={[
          ['From', t.fromStoreName], ['To', receiverOf(t)], ['Prepared by', t.createdByName], ['Prepared on', fmtDateTime(t.createdAt)],
          ...(t.approverName ? [['Approver', t.approverName] as [string, string]] : []),
          ...(dispatched ? [['Dispatched by', t.dispatchedByName] as [string, string | null]] : []),
          ...(t.remarks ? [['Remarks', t.remarks] as [string, string]] : []),
        ]} />
      </Card>
      <Card title="Items" flush>
        <Table rows={t.items} rowKey={(r) => r.id} columns={columns}
          footer={showPrices && <tr><td className="px-4 py-3" colSpan={4}>Total</td><td className="num px-4 py-3">{fmtMoney(total)}</td>{dispatched && <td />}</tr>} />
      </Card>
      {t.receipts.length > 0 && (
        <Card title="Receipts">
          <ul className="space-y-4">
            {t.receipts.map((r) => (
              <li key={r.id} className="keep">
                <p className="font-semibold text-ink">{r.receiptNo} <span className="font-normal text-muted">{r.receivedByName}, {fmtDateTime(r.receivedAt)}</span></p>
                {r.remarks && <p>{r.remarks}</p>}
                <ul className="mt-1 space-y-1 border-l-2 border-line pl-3">
                  {r.items.map((i) => (
                    <li key={i.id}>
                      {i.itemName}: {[[i.goodQuantity, 'good', 'text-good'], [i.damagedQuantity, 'damaged', 'text-damaged'], [i.shortQuantity, 'short', 'text-short']]
                        .filter(([q]) => Number(q) > 0).map(([q, label, c], n) => <span key={label}>{n > 0 && ', '}<b className={String(c)}>{fmtQty(Number(q))} {label}</b></span>)}
                      {i.remarks && <span className="text-muted"> ({i.remarks})</span>}
                    </li>
                  ))}
                </ul>
              </li>
            ))}
          </ul>
        </Card>
      )}
      {editHistory.length > 0 && <Card title="Quantity edit log">
        <ul className="space-y-2">
          {editHistory.map((e, index) => <li key={`${e.editedAt}-${index}`} className="flex flex-wrap justify-between gap-x-4 gap-y-1 border-b border-line pb-2 last:border-0 last:pb-0">
            <span><b className="text-ink">{e.itemName}</b>: {fmtQty(e.oldQuantity)} → {fmtQty(e.newQuantity)}</span>
            <span className="text-xs text-muted">{e.editedByName ?? 'User'}, {fmtDateTime(e.editedAt)}</span>
          </li>)}
        </ul>
      </Card>}
      <Signatures labels={['Prepared by', 'Approved by', 'Dispatched by', 'Received by']} />
    </>
  )
}
