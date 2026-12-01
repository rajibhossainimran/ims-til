import { useState } from 'react'
import { useParams } from 'react-router-dom'
import { Ban, Pencil, Send, Truck } from 'lucide-react'
import { ApprovalSteps, DecisionBar, HistoryCard } from '@/components/common/Approval'
import { PrintButton } from '@/components/common/Print'
import { Button, LinkButton } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/dialog'
import { Loaded, PageHeader, StatusBadge } from '@/components/ui/display'
import { useAction, useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { TransferView } from '../components/TransferView'
import { kinds, type Kind } from '../config'
import { receiverOf, type Transfer } from '../types'

type Ask = 'submit' | 'dispatch' | 'cancel'

export function TransferDetailPage({ kind }: { kind: Kind }) {
  const { id } = useParams()
  const query = useGet<Transfer>(`${kinds[kind].api}/${id}`)
  return <Loaded query={query}>{(t) => <Detail kind={kind} transfer={t} />}</Loaded>
}

function Detail({ kind, transfer: t }: { kind: Kind; transfer: Transfer }) {
  const k = kinds[kind]
  const { can, user } = usePermissions()
  const [ask, setAsk] = useState<Ask | null>(null)
  const act = useAction(({ action, remarks }: { action: Ask; remarks: string }) => api.post(`${k.api}/${t.id}/${action}`, { version: t.version, remarks }),
    { success: 'Voucher updated', onDone: () => setAsk(null) })

  const atStore = kind === 'issue' || !!user?.isSuperAdmin || !!user?.storeIds.includes(t.fromStoreId)
  const allowed = (action: string) => atStore && can(k.module, action)
  const editable = t.status === 'Draft' || t.status === 'Returned'
  const ready = t.status === 'Approved' || (editable && !t.needsApproval)

  return (
    <>
      <PageHeader back={k.route} title={<span className="flex flex-wrap items-center gap-3">{t.voucherNo}<StatusBadge status={t.status} /></span>}
        actions={<>
          <PrintButton label="Print voucher" />
          {(editable || t.status === 'Approved') && allowed('DELETE') && <Button variant="danger" icon={<Ban className="size-4" />} onClick={() => setAsk('cancel')}>Cancel voucher</Button>}
          {editable && allowed('UPDATE') && <LinkButton variant="outline" to={`${k.route}/${t.id}/edit`} icon={<Pencil className="size-4" />}>Edit</LinkButton>}
          {editable && t.needsApproval && allowed('SUBMIT') && <Button icon={<Send className="size-4" />} onClick={() => setAsk('submit')}>Submit for approval</Button>}
          {ready && allowed('DISPATCH') && <Button icon={<Truck className="size-4" />} onClick={() => setAsk('dispatch')}>Dispatch</Button>}
          {t.status === 'Submitted' && <DecisionBar baseUrl={k.api} id={t.id} version={t.version} />}
        </>} />
      <div className="space-y-5">
        {editable && t.needsApproval && <p className="no-print rounded-lg bg-transit-soft px-4 py-3 font-medium text-transit">This voucher has an item whose category needs approval, so it must be submitted and approved before dispatch.</p>}
        {t.approvalSteps.length > 0 && <div className="no-print"><ApprovalSteps steps={t.approvalSteps} /></div>}
        <TransferView transfer={t} showPrices />
        {t.approvalSteps.length > 0 && <HistoryCard url={`${k.api}/${t.id}/history`} />}
      </div>
      <ConfirmDialog key={ask} open={ask !== null} onClose={() => setAsk(null)} loading={act.isPending} danger={ask === 'cancel'}
        remarks={ask === 'submit' ? 'optional' : undefined}
        title={ask === 'dispatch' ? 'Dispatch goods' : ask === 'submit' ? 'Submit for approval' : 'Cancel voucher'}
        confirmLabel={ask === 'dispatch' ? 'Dispatch' : ask === 'submit' ? 'Submit' : 'Cancel voucher'}
        message={ask === 'dispatch' ? <>Stock leaves <b>{t.fromStoreName}</b> now and stays in transit until <b>{receiverOf(t)}</b> confirms. This cannot be undone.</>
          : ask === 'submit' ? 'It cannot be edited while it is with the approvers.' : 'A cancelled voucher cannot be used again. No stock has moved.'}
        onConfirm={(remarks) => ask && act.mutate({ action: ask, remarks })} />
    </>
  )
}
