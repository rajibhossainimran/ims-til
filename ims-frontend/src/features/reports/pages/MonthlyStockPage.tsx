import { useState } from 'react'
import { FileSpreadsheet } from 'lucide-react'
import { PrintButton, PrintHeader, Signatures } from '@/components/common/Print'
import { Button } from '@/components/ui/button'
import { Card, Empty, Loaded, PageHeader } from '@/components/ui/display'
import { Checkbox, Input } from '@/components/ui/form'
import { useAction, useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { exportExcel, type ExportColumn } from '@/shared/lib/export'
import { cn, fmtMoney, fmtQty, today } from '@/shared/lib/utils'
import type { Named } from '@/shared/types'

interface Row {
  itemId: number; sku: string; itemName: string; categoryName: string; unitName: string
  previous: number; previousValue: number; purchased: number; purchasedValue: number
  issued: Record<string, number>; issuedTotal: number; issuedValue: number; other: number; closing: number; closingValue: number
}
interface Report { year: number; month: number; stores: Named[]; rows: Row[] }

export function MonthlyStockPage() {
  const [month, setMonth] = useState(today().slice(0, 7))
  const [movedOnly, setMovedOnly] = useState(false)
  const [year, number] = month.split('-').map(Number)
  const query = useGet<Report>(month ? '/reports/monthly-stock' : null, { year, month: number })
  const label = month ? new Date(`${month}-01T00:00:00`).toLocaleDateString('en-GB', { month: 'long', year: 'numeric' }) : ''

  return (
    <>
      <PageHeader title="Monthly stock" description="Main store: previous stock, purchases, issues to each sub-store, and closing stock." />
      <PrintHeader title="মাসিক মজুদ গণনা" subtitle={label} />
      <Loaded query={query}>{(data) => (
        <Sheet data={data} month={month} rows={data.rows.filter((r) => !movedOnly || r.previous || r.purchased || r.issuedTotal || r.other)}
          filters={<>
            <Input aria-label="Month" type="month" max={today().slice(0, 7)} className="filter-wide w-44" value={month} onChange={(e) => e.target.value && setMonth(e.target.value)} />
            <span className="filter-wide"><Checkbox label="Only items with stock or movement" checked={movedOnly} onChange={(e) => setMovedOnly(e.target.checked)} /></span>
          </>} />
      )}</Loaded>
    </>
  )
}

function Sheet({ data, rows, month, filters }: { data: Report; rows: Row[]; month: string; filters: React.ReactNode }) {
  const { can } = usePermissions()
  const total = (pick: (r: Row) => number) => rows.reduce((sum, r) => sum + pick(r), 0)
  const hasOther = rows.some((r) => r.other !== 0)
  const exporting = useAction(() => {
    const columns: ExportColumn<Row>[] = [
      { header: 'SKU', value: (r) => r.sku }, { header: 'Item', value: (r) => r.itemName, width: 32 }, { header: 'Category', value: (r) => r.categoryName }, { header: 'Unit', value: (r) => r.unitName, width: 8 },
      { header: 'Previous', value: (r) => r.previous }, { header: 'Previous value', value: (r) => r.previousValue },
      { header: 'Purchased', value: (r) => r.purchased }, { header: 'Purchased value', value: (r) => r.purchasedValue },
      ...data.stores.map((s) => ({ header: s.name, value: (r: Row) => r.issued[s.id] ?? 0 })),
      { header: 'Total issued', value: (r) => r.issuedTotal }, { header: 'Issued value', value: (r) => r.issuedValue },
      { header: 'Other', value: (r) => r.other }, { header: 'Closing', value: (r) => r.closing }, { header: 'Closing value', value: (r) => r.closingValue },
    ]
    return exportExcel(`monthly-stock-${month}`, columns, rows)
  })
  const q = (value: number) => (value === 0 ? <span className="text-muted/60">0</span> : fmtQty(value))
  const th = 'border border-line px-2.5 py-2 font-semibold'
  const td = 'border border-line px-2.5 py-1.5'

  return (
    <Card flush title={<div className="filters no-print flex flex-wrap items-center gap-4 text-sm font-normal">{filters}</div>}
      actions={<><PrintButton />{can('REPORTS', 'EXPORT') && <Button variant="outline" icon={<FileSpreadsheet className="size-4" />} loading={exporting.isPending} onClick={() => exporting.mutate(undefined)}>Excel</Button>}</>}>
      <style>{'@media print { @page { size: A4 landscape } }'}</style>
      {rows.length === 0 ? <Empty title="No items for this month" /> : (
        <div className="scroll-x overflow-x-auto">
          <table className="w-full border-collapse text-[13px] print:text-[10px]">
            <thead className="bg-canvas text-ink">
              <tr>
                <th className={th} rowSpan={2}>Ser.</th><th className={cn(th, 'sticky left-0 z-[1] bg-canvas text-left print:static')} rowSpan={2}>Item</th><th className={th} rowSpan={2}>UoM</th>
                <th className={th} colSpan={2}>Previous in store</th><th className={th} rowSpan={2}>Purchased</th>
                <th className={th} colSpan={data.stores.length + 2}>Issued</th>
                {hasOther && <th className={th} rowSpan={2}>Other</th>}<th className={th} colSpan={2}>Closing</th>
              </tr>
              <tr>
                <th className={th}>Qty</th><th className={th}>Value</th>
                {data.stores.map((s) => <th key={s.id} className={th}>{s.name}</th>)}<th className={th}>Total</th><th className={th}>Value</th>
                <th className={th}>Qty</th><th className={th}>Value</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r, i) => (
                <tr key={r.itemId} className="hover:bg-brand-soft/30">
                  <td className={cn(td, 'text-center')}>{i + 1}</td>
                  <td className={cn(td, 'sticky left-0 bg-white min-w-36 print:static print:min-w-0')}><span className="font-semibold text-ink">{r.itemName}</span> <span className="text-xs text-muted print:hidden">{r.categoryName}</span></td>
                  <td className={td}>{r.unitName}</td>
                  <td className={cn(td, 'num')}>{q(r.previous)}</td><td className={cn(td, 'num')}>{fmtMoney(r.previousValue)}</td>
                  <td className={cn(td, 'num')}>{q(r.purchased)}</td>
                  {data.stores.map((s) => <td key={s.id} className={cn(td, 'num')}>{q(r.issued[s.id] ?? 0)}</td>)}
                  <td className={cn(td, 'num font-semibold')}>{q(r.issuedTotal)}</td><td className={cn(td, 'num')}>{fmtMoney(r.issuedValue)}</td>
                  {hasOther && <td className={cn(td, 'num')}>{q(r.other)}</td>}
                  <td className={cn(td, 'num font-bold text-ink')}>{q(r.closing)}</td><td className={cn(td, 'num')}>{fmtMoney(r.closingValue)}</td>
                </tr>
              ))}
            </tbody>
            <tfoot className="bg-canvas font-bold text-ink">
              <tr>
                <td className={td} colSpan={4}>Total value (৳)</td><td className={cn(td, 'num')}>{fmtMoney(total((r) => r.previousValue))}</td>
                <td className={cn(td, 'num')}>{fmtMoney(total((r) => r.purchasedValue))}</td>
                <td className={td} colSpan={data.stores.length + 1} /><td className={cn(td, 'num')}>{fmtMoney(total((r) => r.issuedValue))}</td>
                {hasOther && <td className={td} />}<td className={td} /><td className={cn(td, 'num')}>{fmtMoney(total((r) => r.closingValue))}</td>
              </tr>
            </tfoot>
          </table>
        </div>
      )}
      {hasOther && <p className="px-5 py-3 text-xs text-muted">Other: shortages returned to the main store and repaired stock.</p>}
      <Signatures labels={['সভাপতি', 'সদস্য', 'সদস্য']} />
    </Card>
  )
}
