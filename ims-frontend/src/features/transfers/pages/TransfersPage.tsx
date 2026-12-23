import { useState } from 'react'
import { Link } from 'react-router-dom'
import { Plus } from 'lucide-react'
import { LinkButton } from '@/components/ui/button'
import { Badge, Card, Empty, Loaded, PageHeader, Pagination, StatusBadge, Table, type Column } from '@/components/ui/display'
import { Input, SearchInput, Select } from '@/components/ui/form'
import { issuableStores, storeLabel, useDebounced, useGet, useLookups } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { fmtDate, humanize } from '@/shared/lib/utils'
import type { Paged } from '@/shared/types'
import { kindOf, type Kind } from '../config'
import { viewColumn } from '@/components/common/ViewColumn'
import { TransferPanel } from '@/features/approvals/components/TransferPanel'
import { usePageSize } from '@/hooks/usePageSize'
import { receiverOf, transferStatuses, type TransferRow } from '../types'

export const transferColumns = (linkTo: (row: TransferRow) => string, includeRemarks = false): Column<TransferRow>[] => [
  { header: 'Voucher', cell: (r) => <Link to={linkTo(r)} className="font-semibold text-brand hover:underline">{r.voucherNo}</Link> },
  { header: 'From', cell: (r) => r.fromStoreName },
  { header: 'To', cell: (r) => <span className="font-medium text-ink">{receiverOf(r)}</span> },
  { header: 'Lines', num: true, cell: (r) => r.lineCount },
  { header: 'Created', cell: (r) => <span className="whitespace-nowrap">{fmtDate(r.createdAt)}</span> },
  ...(includeRemarks ? [{ header: 'Remarks', cell: (r) => <span className="block max-w-56 truncate" title={r.remarks ?? ''}>{r.remarks || '-'}</span> } as Column<TransferRow>] : []),
  { header: 'Status', cell: (r) => <span className="flex flex-wrap items-center gap-1.5"><StatusBadge status={r.status} />{r.pendingLines > 0 && <Badge tone="transit">{r.pendingLines} waiting approval</Badge>}</span> },
]

export function TransfersPage({ kind, project = false }: { kind: Kind; project?: boolean }) {
  const k = kindOf(kind, project)
  const { can } = usePermissions()
  const { stores } = useLookups()
  const subs = project ? stores.filter((s) => s.type === 'Project') : issuableStores(stores)
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState('')
  const [storeId, setStoreId] = useState('')
  const [dates, setDates] = useState({ from: '', to: '' })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = usePageSize(project ? 'project-distributions' : kind === 'issue' ? 'stock-issues' : 'distributions')
  const [viewing, setViewing] = useState<number | null>(null)
  const query = useGet<Paged<TransferRow>>(k.api, {
    search: useDebounced(search), status, ...dates, project: kind === 'distribution' ? project : undefined, pageNumber: page, pageSize, [kind === 'issue' ? 'toStoreId' : 'fromStoreId']: storeId,
  })

  return (
    <>
      <PageHeader title={k.plural} description={k.description}
        actions={can(k.module, 'CREATE') && <LinkButton to={`${k.route}/new`} icon={<Plus className="size-4" />}>New {k.title.toLowerCase()}</LinkButton>} />
      <Card flush title={
        <div className="filters flex flex-wrap gap-2 font-normal">
          <SearchInput value={search} onChange={(v) => { setSearch(v); setPage(1) }} placeholder="Voucher number" />
          <Select aria-label="Status" className="w-44" value={status} onChange={(e) => { setStatus(e.target.value); setPage(1) }}>
            <option value="">All statuses</option>{transferStatuses.map((s) => <option key={s} value={s}>{humanize(s)}</option>)}
          </Select>
          <Select aria-label={project ? 'Project' : 'Sub-store'} className="w-44" value={storeId} onChange={(e) => { setStoreId(e.target.value); setPage(1) }}>
            <option value="">{project ? 'All projects' : kind === 'issue' ? 'All sub-stores' : 'All sub-stores'}</option>{subs.map((s) => <option key={s.id} value={s.id}>{storeLabel(stores, s)}</option>)}
          </Select>
          <Input aria-label="From date" title="Created from" type="date" className="w-40" value={dates.from} max={dates.to || undefined} onChange={(e) => { setDates({ ...dates, from: e.target.value }); setPage(1) }} />
          <Input aria-label="To date" title="Created up to" type="date" className="w-40" value={dates.to} min={dates.from || undefined} onChange={(e) => { setDates({ ...dates, to: e.target.value }); setPage(1) }} />
        </div>}>
        <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => r.id} empty={<Empty title="No vouchers found" />} columns={[...transferColumns((r) => `${k.route}/${r.id}`, kind === 'issue'), viewColumn<TransferRow>((r) => setViewing(r.id))]} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage}
            pageSize={pageSize} onPageSize={(n) => { setPageSize(n); setPage(1) }} />
        </>}</Loaded>
      </Card>
      {viewing !== null && <TransferPanel key={viewing} kind={kind} project={project} id={viewing} onClose={() => setViewing(null)} />}
    </>
  )
}
