import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { FileSpreadsheet, Plus } from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'
import { Button, LinkButton } from '@/components/ui/button'
import { Badge, Card, Empty, Loaded, PageHeader, Pagination, StatusBadge, Table, type Column } from '@/components/ui/display'
import { Input, SearchInput, Select } from '@/components/ui/form'
import { useAction, useDebounced, useGet, useLookups } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { exportExcel } from '@/shared/lib/export'
import { clean, fmtDate, fmtMoney, humanize } from '@/shared/lib/utils'
import type { Paged } from '@/shared/types'
import { viewColumn } from '@/components/common/ViewColumn'
import { PurchasePanel } from '@/features/approvals/components/PurchasePanel'
import { usePageSize } from '@/hooks/usePageSize'
import { purchaseStatuses, type PurchaseRow } from '../types'

/** A project purchase opens on the Project purchase page. */
export const purchaseRoute = (p: { projectStoreId: number | null }) => (p.projectStoreId ? R.PROJECT_PURCHASES : R.PURCHASES)

export const purchaseColumns: Column<PurchaseRow>[] = [
  { header: 'Reference', cell: (r) => <Link to={`${purchaseRoute(r)}/${r.id}`} className="font-semibold text-brand hover:underline">{r.referenceNo}</Link> },
  { header: 'Date', cell: (r) => <span className="whitespace-nowrap">{fmtDate(r.purchaseDate)}</span> },
  { header: 'Supplier', cell: (r) => <><span className="font-medium text-ink">{r.supplierName}</span>{r.supplierInvoiceNo && <span className="block text-xs text-muted">Invoice {r.supplierInvoiceNo}</span>}{r.projectName && <span className="mt-0.5 block"><Badge tone="brand">Project: {r.projectName}</Badge></span>}</> },
  { header: 'Lines', num: true, cell: (r) => r.itemCount },
  { header: 'Amount (৳)', num: true, cell: (r) => fmtMoney(r.totalAmount) },
  { header: 'Status', cell: (r) => <StatusBadge status={r.status} /> },
]

export function PurchasesPage({ project = false }: { project?: boolean }) {
  const { can } = usePermissions()
  const { suppliers, stores } = useLookups()
  const projects = stores.filter((s) => s.type === 'Project')
  const base = project ? R.PROJECT_PURCHASES : R.PURCHASES
  const [params] = useSearchParams()
  const [search, setSearch] = useState('')
  const [filters, setFilters] = useState({ status: params.get('status') ?? '', supplierId: '', projectStoreId: params.get('projectStoreId') ?? '', from: '', to: '' })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = usePageSize(project ? 'project-purchases' : 'purchases')
  const [viewing, setViewing] = useState<number | null>(null)
  const all = { ...filters, project, search: useDebounced(search) }
  const query = useGet<Paged<PurchaseRow>>('/purchases', { ...all, pageNumber: page, pageSize })
  const set = (patch: Partial<typeof filters>) => { setFilters({ ...filters, ...patch }); setPage(1) }
  const exportAll = useAction(async () => {
    const rows: PurchaseRow[] = []
    for (let n = 1, total = 1; n <= total; n++) {
      const part = await api.get<Paged<PurchaseRow>>('/purchases', clean({ ...all, pageNumber: n, pageSize: 200 }))
      rows.push(...part.items)
      total = part.totalPages
    }
    await exportExcel(project ? 'project-purchases' : 'purchases', [
      { header: 'Reference', value: (r) => r.referenceNo }, { header: 'Date', value: (r) => r.purchaseDate }, { header: 'Supplier', value: (r) => r.supplierName, width: 28 }, { header: 'Bought for', value: (r) => r.projectName ?? 'Main store', width: 22 },
      { header: 'Invoice no.', value: (r) => r.supplierInvoiceNo }, { header: 'Lines', value: (r) => r.itemCount },
      { header: 'Amount', value: (r) => r.totalAmount }, { header: 'Status', value: (r) => humanize(r.status) },
    ], rows)
  })

  return (
    <>
      <PageHeader title={project ? 'Project purchases' : 'Purchases'}
        description={project ? 'Purchases for a project. After dispatch and receipt, stock is added to the project, not to the main store.' : 'Enter a purchase, submit it, and stock is added after approval, dispatch, and receipt.'}
        actions={<>
          <Button variant="outline" icon={<FileSpreadsheet className="size-4" />} loading={exportAll.isPending} onClick={() => exportAll.mutate(undefined)}>Excel</Button>
          {can('PURCHASE', 'CREATE') && <LinkButton to={`${base}/new`} icon={<Plus className="size-4" />}>{project ? 'New project purchase' : 'New purchase'}</LinkButton>}
        </>} />
      <Card flush title={
        <div className="filters flex flex-wrap gap-2 font-normal">
          <SearchInput value={search} onChange={(v) => { setSearch(v); setPage(1) }} placeholder="Reference, supplier or invoice" />
          <Select aria-label="Status" className="w-40" value={filters.status} onChange={(e) => set({ status: e.target.value })}>
            <option value="">All statuses</option>{purchaseStatuses.map((s) => <option key={s}>{s}</option>)}
          </Select>
          <Select aria-label="Supplier" className="w-44" value={filters.supplierId} onChange={(e) => set({ supplierId: e.target.value })}>
            <option value="">All suppliers</option>{suppliers.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
          </Select>
          {project && <Select aria-label="Project" className="w-44" value={filters.projectStoreId} onChange={(e) => set({ projectStoreId: e.target.value })}>
            <option value="">All projects</option>{projects.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
          </Select>}
          <Input aria-label="From date" type="date" className="w-40" value={filters.from} onChange={(e) => set({ from: e.target.value })} />
          <Input aria-label="To date" type="date" className="w-40" value={filters.to} onChange={(e) => set({ to: e.target.value })} />
        </div>}>
        <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => r.id} empty={<Empty title="No purchases found" />} columns={[...purchaseColumns, viewColumn<PurchaseRow>((r) => setViewing(r.id))]} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage}
            pageSize={pageSize} onPageSize={(n) => { setPageSize(n); setPage(1) }} />
        </>}</Loaded>
      </Card>
      {viewing !== null && <PurchasePanel key={viewing} id={viewing} onClose={() => setViewing(null)} />}
    </>
  )
}
