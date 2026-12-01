import { useSearchParams } from 'react-router-dom'
import { APP_ROUTES as R } from '@/app/config/constants'
import { Card, Empty, Loaded, PageHeader, Table, Tabs } from '@/components/ui/display'
import { purchaseColumns } from '@/features/purchases/pages/PurchasesPage'
import type { PurchaseRow } from '@/features/purchases/types'
import { transferColumns } from '@/features/transfers/pages/TransfersPage'
import type { TransferRow } from '@/features/transfers/types'
import { useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'

/** Documents whose current step belongs to one of the user's roles. */
export function ApprovalsPage() {
  const { can } = usePermissions()
  const [params, setParams] = useSearchParams()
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

  return (
    <>
      <PageHeader title="My approvals" description="Open a document to approve, return or reject it." />
      <Tabs value={tab} onChange={(t) => setParams({ tab: t })} tabs={tabs} />
      <Card flush>
        {tab === 'purchases' && <Loaded query={purchases}>{(rows) => <Table rows={rows} rowKey={(r) => r.id} columns={purchaseColumns} empty={empty} />}</Loaded>}
        {tab === 'stock-issues' && <Loaded query={issues}>{(rows) => <Table rows={rows} rowKey={(r) => r.id} columns={transferColumns((r) => `${R.STOCK_ISSUES}/${r.id}`)} empty={empty} />}</Loaded>}
        {tab === 'distributions' && <Loaded query={distributions}>{(rows) => <Table rows={rows} rowKey={(r) => r.id} columns={transferColumns((r) => `${R.DISTRIBUTIONS}/${r.id}`)} empty={empty} />}</Loaded>}
      </Card>
    </>
  )
}
