import { useState } from 'react'
import { useParams } from 'react-router-dom'
import { Ban, Pencil, Truck } from 'lucide-react'
import { ApprovalSteps, DecisionBar, HistoryCard } from '@/components/common/Approval'
import { PrintButton } from '@/components/common/Print'
import { Button, LinkButton } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/dialog'
import { Loaded, PageHeader, StatusBadge } from '@/components/ui/display'
import { useAction, useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { LineDecisionBar, waitingLines } from '../components/LineDecision'
import { TransferView } from '../components/TransferView'
import { kindOf, type Kind } from '../config'
import { receiverOf, type Transfer } from '../types'

type Ask = 'submit' | 'dispatch' | 'cancel'

export function TransferDetailPage({ kind, project = false }: { kind: Kind; project?: boolean }) {
  const { id } = useParams()
  const query = useGet<Transfer>(`${kindOf(kind).api}/${id}`)
  return <Loaded query={query}>{(t) => <Detail kind={kind} project={project} transfer={t} />}</Loaded>
}

function Detail({ kind, project, transfer: t }: { kind: Kind; project: boolean; transfer: Transfer }) {
  const k = kindOf(kind, project)
  const { can, user } = usePermissions()
  const [ask, setAsk] = useState<Ask | null>(null)
  const act = useAction(({ action, remarks }: { action: Ask; remarks: string }) => api.post(`${k.api}/${t.id}/${action}`, { version: t.version, remarks }),
    { success: 'Voucher updated', onDone: () => setAsk(null) })

  const atStore = kind === 'issue' || !!user?.isSuperAdmin || !!user?.storeIds.includes(t.fromStoreId)
  const allowed = (action: string) => atStore && can(k.module, action)
  const editable = t.status === 'Draft' || t.status === 'Returned'
  // A stock issue dispatches with its Active lines waiting; only vouchers from before that still go through Submit.
  const ready = t.status === 'Approved' || editable
  const waiting = waitingLines(t)
  const remainingEdits = t.remainingEdits ?? 3
  const canEditDispatched = (t.status === 'Dispatched' || t.status === 'PartiallyReceived') &&
    remainingEdits > 0 && (!!user?.isSuperAdmin || allowed('UPDATE'))

  return (
    <>
      <PageHeader back={k.route} title={<span className="flex flex-wrap items-center gap-3">{t.voucherNo}<StatusBadge status={t.status} /></span>}
        actions={<>
          <PrintButton label="Print voucher" />
          {(editable || t.status === 'Approved') && allowed('DELETE') && <Button variant="danger" icon={<Ban className="size-4" />} onClick={() => setAsk('cancel')}>Cancel voucher</Button>}
          {editable && allowed('UPDATE') && <LinkButton variant="outline" to={`${k.route}/${t.id}/edit`} icon={<Pencil className="size-4" />}>Edit</LinkButton>}
          {canEditDispatched && <LinkButton variant="outline" to={`${k.route}/${t.id}/edit`} icon={<Pencil className="size-4" />}>Edit</LinkButton>}
          {ready && allowed('DISPATCH') && <Button icon={<Truck className="size-4" />} onClick={() => setAsk('dispatch')}>Dispatch</Button>}
          {t.status === 'Submitted' && <DecisionBar baseUrl={k.api} id={t.id} version={t.version} />}
          <LineDecisionBar transfer={t} />
        </>} />
      <div className="space-y-5">
        {editable && t.needsApproval && <p className="no-print rounded-lg bg-transit-soft px-4 py-3 font-medium text-transit">At dispatch the Passive and Admin items leave at once. The Active items wait, reserved in the main store, for {t.approverName ?? 'the approver'}.</p>}
        {waiting.length > 0 && <p className="no-print rounded-lg bg-transit-soft px-4 py-3 font-medium text-transit">{waiting.length} {waiting.length === 1 ? 'line waits' : 'lines wait'} for {t.approverName}'s approval. The other lines can be received now.</p>}
        {t.approvalSteps.length > 0 && <div className="no-print"><ApprovalSteps steps={t.approvalSteps} /></div>}
        <TransferView transfer={t} showPrices />
        {(t.approvalSteps.length > 0 || t.approverId) && <HistoryCard url={`${k.api}/${t.id}/history`} />}
      </div>
      <ConfirmDialog key={ask} open={ask !== null} onClose={() => setAsk(null)} loading={act.isPending} danger={ask === 'cancel'}
        remarks={ask === 'submit' ? 'optional' : undefined}
        title={ask === 'dispatch' ? 'Dispatch goods' : ask === 'submit' ? 'Submit for approval' : 'Cancel voucher'}
        confirmLabel={ask === 'dispatch' ? 'Dispatch' : ask === 'submit' ? 'Submit' : 'Cancel voucher'}
        message={ask === 'dispatch' ? <>Stock leaves <b>{t.fromStoreName}</b> now and stays in transit until <b>{receiverOf(t)}</b> confirms.{t.needsApproval && <> The Active items stay reserved here until <b>{t.approverName}</b> approves.</>} This cannot be undone.</>
          : ask === 'submit' ? 'It cannot be edited while it is with the approvers.' : 'A cancelled voucher cannot be used again. No stock has moved.'}
        onConfirm={(remarks) => ask && act.mutate({ action: ask, remarks })} />
    </>
  )
}
