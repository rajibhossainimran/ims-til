import { useState } from 'react'
import { Check, Hourglass, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/dialog'
import { Badge } from '@/components/ui/display'
import { useAction } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { fmtQty } from '@/shared/lib/utils'
import type { LineApproval, Transfer } from '../types'

/** Badge for a stock issue line that needed approval. */
export function LineApprovalBadge({ approval }: { approval: LineApproval }) {
  if (approval === 'Pending') return <Badge tone="transit"><Hourglass className="size-3" />Waiting for approval</Badge>
  if (approval === 'Approved') return <Badge tone="good"><Check className="size-3" />Approved</Badge>
  if (approval === 'Rejected') return <Badge tone="damaged"><X className="size-3" />Rejected</Badge>
  return null
}

export const waitingLines = (t: Transfer) => t.items.filter((i) => i.approval === 'Pending')

/** Approve or reject the Active lines of a stock issue. Shown to the chosen approver (and a super admin). */
export function LineDecisionBar({ transfer: t, onDone }: { transfer: Transfer; onDone?: () => void }) {
  const { user } = usePermissions()
  const [action, setAction] = useState<'approve' | 'reject' | null>(null)
  const decide = useAction((remarks: string) => api.post(`/stock-issues/${t.id}/lines/${action}`, { version: t.version, remarks }),
    { success: action === 'approve' ? 'Approved; the lines are on their way' : 'Rejected; the stock is back in the main store', onDone: () => { setAction(null); onDone?.() } })
  const waiting = waitingLines(t)
  const prepared = user?.id === t.dispatchedById || user?.id === t.createdById
  if (t.type !== 'StockIssue' || waiting.length === 0 || !user || prepared || (user.id !== t.approverId && !user.isSuperAdmin)) return null
  const list = <ul className="mt-2 list-disc pl-5">{waiting.map((i) => <li key={i.id}>{i.itemName}: <b>{fmtQty(i.quantity)} {i.unitName}</b></li>)}</ul>
  return (
    <>
      <Button variant="success" icon={<Check className="size-4" />} onClick={() => setAction('approve')}>Approve {waiting.length} {waiting.length === 1 ? 'line' : 'lines'}</Button>
      <Button variant="danger" icon={<X className="size-4" />} onClick={() => setAction('reject')}>Reject</Button>
      <ConfirmDialog key={action} open={action !== null} onClose={() => setAction(null)} onConfirm={decide.mutate} loading={decide.isPending}
        danger={action === 'reject'} remarks={action === 'approve' ? 'optional' : 'required'}
        title={action === 'approve' ? 'Approve the waiting lines' : 'Reject the waiting lines'} confirmLabel={action === 'approve' ? 'Approve' : 'Reject'}
        message={action === 'approve'
          ? <>These leave the main store now and go to <b>{t.toStoreName}</b>:{list}</>
          : <>These go back to the main store's stock and are not sent:{list}</>} />
    </>
  )
}
