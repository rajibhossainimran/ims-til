import { useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Check, Eye } from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'
import { Button } from '@/components/ui/button'
import { Card, Empty, Loaded, PageHeader, Table, Tabs, type Column } from '@/components/ui/display'
import { purchaseColumns } from '@/features/purchases/pages/PurchasesPage'
import type { PurchaseRow } from '@/features/purchases/types'
import type { Kind } from '@/features/transfers/config'
import { transferColumns } from '@/features/transfers/pages/TransfersPage'
import type { TransferRow } from '@/features/transfers/types'
import { useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { PurchasePanel } from '../components/PurchasePanel'
import { TransferPanel } from '../components/TransferPanel'

type Open = { kind: 'purchase' | Kind; id: number; approving: boolean }

/** Documents whose current step belongs to one of the user's roles. */
export function ApprovalsPage() {
  const { can } = usePermissions()
  const [params, setParams] = useSearchParams()
  const [open, setOpen] = useState<Open | null>(null)
  const purchases = useGet<PurchaseRow[]>(can('PURCHASE') ? '/purchases/pending-approval' : null)
  const issues = useGet<TransferRow[]>(can('STOCK_ISSUE') ? '/stock-issues/pending-approval' : null)
  const distributions = useGet<TransferRow[]>(can('DISTRIBUTION') ? '/distributions/pending-approval' : null)
  const tabs = [
    can('PURCHASE') && { value: 'purchases', label: 'Purchases', count: purchases.data?.length },
    can('STOCK_ISSUE') && { value: 'stock-issues', label: 'Stock issues', count: issues.data?.length },
    can('DISTRIBUTION') && { value: 'distributions', label: 'Distributions', count: distributions.data?.length },
  ].filter((t) => t !== false)
  const tab = tabs.find((t) => t.value === params.get('tab'))?.value ?? tabs[0]?.value
  const empty = <Empty title="Nothing is waiting for you" />

  // Both open the details; Approve says so and leads to the decision at the bottom.
  const actions = <T extends { id: number }>(kind: Open['kind']): Column<T> => ({
    header: '', className: 'w-px whitespace-nowrap text-right', cell: (r) => (
      <div className="flex justify-end gap-2">
        <Button size="sm" variant="outline" icon={<Eye className="size-3.5" />} onClick={() => setOpen({ kind, id: r.id, approving: false })}>View</Button>
        <Button size="sm" variant="success" icon={<Check className="size-3.5" />} onClick={() => setOpen({ kind, id: r.id, approving: true })}>Approve</Button>
      </div>
    ),
  })

  return (
    <>
      <PageHeader title="My approvals" description="View or approve a document. Its details open first, and the decision is made at the bottom." />
      <Tabs value={tab} onChange={(t) => setParams({ tab: t })} tabs={tabs} />
      <Card flush>
        {tab === 'purchases' && <Loaded query={purchases}>{(rows) => <Table rows={rows} rowKey={(r) => r.id} columns={[...purchaseColumns, actions<PurchaseRow>('purchase')]} empty={empty} />}</Loaded>}
        {tab === 'stock-issues' && <Loaded query={issues}>{(rows) => <Table rows={rows} rowKey={(r) => r.id} columns={[...transferColumns((r) => `${R.STOCK_ISSUES}/${r.id}`), actions<TransferRow>('issue')]} empty={empty} />}</Loaded>}
        {tab === 'distributions' && <Loaded query={distributions}>{(rows) => <Table rows={rows} rowKey={(r) => r.id} columns={[...transferColumns((r) => `${R.DISTRIBUTIONS}/${r.id}`), actions<TransferRow>('distribution')]} empty={empty} />}</Loaded>}
      </Card>
      {open?.kind === 'purchase' && <PurchasePanel key={open.id} id={open.id} approving={open.approving} onClose={() => setOpen(null)} />}
      {open && open.kind !== 'purchase' && <TransferPanel key={open.id} kind={open.kind} id={open.id} approving={open.approving} onClose={() => setOpen(null)} />}
    </>
  )
}
