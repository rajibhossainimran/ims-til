import { useState } from 'react'
import { Link } from 'react-router-dom'
import { Plus } from 'lucide-react'
import { LinkButton } from '@/components/ui/button'
import { Card, Empty, Loaded, PageHeader, Pagination, StatusBadge, Table, type Column } from '@/components/ui/display'
import { SearchInput, Select } from '@/components/ui/form'
import { useDebounced, useGet, useLookups } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { fmtDate, fmtDateTime, humanize } from '@/shared/lib/utils'
import type { Paged } from '@/shared/types'
import { kinds, type Kind } from '../config'
import { receiverOf, transferStatuses, type TransferRow } from '../types'

export const transferColumns = (linkTo: (row: TransferRow) => string): Column<TransferRow>[] => [
  { header: 'Voucher', cell: (r) => <Link to={linkTo(r)} className="font-semibold text-brand hover:underline">{r.voucherNo}</Link> },
  { header: 'From', cell: (r) => r.fromStoreName },
  { header: 'To', cell: (r) => <span className="font-medium text-ink">{receiverOf(r)}</span> },
  { header: 'Lines', num: true, cell: (r) => r.lineCount },
  { header: 'Created', cell: (r) => <span className="whitespace-nowrap">{fmtDate(r.createdAt)}</span> },
  { header: 'Dispatched', cell: (r) => <span className="whitespace-nowrap">{fmtDateTime(r.dispatchedAt)}</span> },
  { header: 'Status', cell: (r) => <StatusBadge status={r.status} /> },
]

export function TransfersPage({ kind }: { kind: Kind }) {
  const k = kinds[kind]
  const { can } = usePermissions()
  const subs = useLookups().stores.filter((s) => s.type === 'Sub')
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState('')
  const [storeId, setStoreId] = useState('')
  const [page, setPage] = useState(1)
  const query = useGet<Paged<TransferRow>>(k.api, {
    search: useDebounced(search), status, pageNumber: page, [kind === 'issue' ? 'toStoreId' : 'fromStoreId']: storeId,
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
          <Select aria-label="Sub-store" className="w-44" value={storeId} onChange={(e) => { setStoreId(e.target.value); setPage(1) }}>
            <option value="">All sub-stores</option>{subs.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
          </Select>
        </div>}>
        <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => r.id} empty={<Empty title="No vouchers found" />} columns={transferColumns((r) => `${k.route}/${r.id}`)} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage} />
        </>}</Loaded>
      </Card>
    </>
  )
}
