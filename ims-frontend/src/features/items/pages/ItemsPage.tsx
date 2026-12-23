import { useEffect, useState } from 'react'
import { useFieldArray, useForm } from 'react-hook-form'
import { FileSpreadsheet, Pencil, Plus, Trash2 } from 'lucide-react'
import { Button, IconButton } from '@/components/ui/button'
import { ConfirmDialog, Dialog } from '@/components/ui/dialog'
import { ActiveBadge, Badge, Card, CategoryBadge, Empty, Loaded, PageHeader, Pagination, Table } from '@/components/ui/display'
import { Checkbox, Field, Input, SearchInput, Select, Textarea } from '@/components/ui/form'
import { useAction, useDebounced, useGet, useLookups } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { exportExcel } from '@/shared/lib/export'
import { fmtQty } from '@/shared/lib/utils'
import type { Paged, TrackingMode } from '@/shared/types'
import { DuplicateWarning } from '@/components/common/DuplicateWarning'

interface Item {
  id: number; sku: string; name: string; description: string | null
  categoryId: number; categoryName: string; requiresDistributionApproval: boolean
  baseUnitId: number; baseUnitName: string; minimumStock: number
  trackingMode: TrackingMode; hasExpiry: boolean; isActive: boolean
  alternateUnits: { unitId: number; unitName: string; factor: number }[]
}

export function ItemsPage() {
  const { can } = usePermissions()
  const { categories } = useLookups()
  const [search, setSearch] = useState('')
  const [categoryId, setCategoryId] = useState('')
  const [page, setPage] = useState(1)
  const filters = { search: useDebounced(search), categoryId }
  const query = useGet<Paged<Item>>('/items', { ...filters, pageNumber: page })
  const namesQuery = useGet<Paged<Item>>('/items', { pageNumber: 1, pageSize: 200 })
  const [editing, setEditing] = useState<Item | 'new' | null>(null)
  const [deleting, setDeleting] = useState<Item | null>(null)
  const remove = useAction((item: Item) => api.delete(`/items/${item.id}`), { success: 'Item deleted', onDone: () => setDeleting(null) })
  const exportAll = useAction(async () => {
    const rows: Item[] = []
    for (let n = 1, total = 1; n <= total; n++) {
      const part = await api.get<Paged<Item>>('/items', { ...filters, categoryId: categoryId || undefined, pageNumber: n, pageSize: 200 })
      rows.push(...part.items)
      total = part.totalPages
    }
    await exportExcel('items', [
      { header: 'SKU', value: (r) => r.sku }, { header: 'Name', value: (r) => r.name, width: 32 }, { header: 'Category', value: (r) => r.categoryName },
      { header: 'Unit', value: (r) => r.baseUnitName }, { header: 'Minimum stock', value: (r) => r.minimumStock },
      { header: 'Tracking', value: (r) => r.trackingMode }, { header: 'Status', value: (r) => (r.isActive ? 'Active' : 'Inactive') },
    ], rows)
  })

  return (
    <>
      <PageHeader title="Items" description="Everything that can be purchased, stored and issued."
        actions={<>
          <Button variant="outline" icon={<FileSpreadsheet className="size-4" />} loading={exportAll.isPending} onClick={() => exportAll.mutate(undefined)}>Excel</Button>
          {can('ITEM', 'CREATE') && <Button icon={<Plus className="size-4" />} onClick={() => setEditing('new')}>New item</Button>}
        </>} />
      <Card flush title={
        <div className="filters flex flex-wrap gap-2 font-normal">
          <SearchInput value={search} onChange={(v) => { setSearch(v); setPage(1) }} placeholder="Search name or SKU" />
          <Select aria-label="Category" className="filter-wide w-44" value={categoryId} onChange={(e) => { setCategoryId(e.target.value); setPage(1) }}>
            <option value="">All categories</option>{categories.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </Select>
        </div>}>
        <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => r.id} empty={<Empty title="No items found" />} columns={[
            { header: 'Item', cell: (r) => <><span className="font-semibold text-ink">{r.name}</span><span className="block text-xs text-muted">{r.sku}</span></> },
            { header: 'Category', cell: (r) => <CategoryBadge name={r.categoryName} approval={r.requiresDistributionApproval} /> },
            { header: 'Unit', cell: (r) => <>{r.baseUnitName}{r.alternateUnits.map((u) => <span key={u.unitId} className="block text-xs text-muted">1 {u.unitName} = {fmtQty(u.factor)} {r.baseUnitName}</span>)}</> },
            { header: 'Minimum stock', num: true, cell: (r) => (r.minimumStock > 0 ? fmtQty(r.minimumStock) : '-') },
            { header: 'Tracking', cell: (r) => (r.trackingMode === 'None' ? '-' : <Badge tone="brand">{r.trackingMode}{r.hasExpiry && ' + expiry'}</Badge>) },
            { header: 'Status', cell: (r) => <ActiveBadge active={r.isActive} /> },
            { header: '', className: 'w-px whitespace-nowrap', cell: (r) => <>
              {can('ITEM', 'UPDATE') && <IconButton label={`Edit ${r.name}`} onClick={() => setEditing(r)}><Pencil className="size-4" /></IconButton>}
              {can('ITEM', 'DELETE') && <IconButton label={`Delete ${r.name}`} onClick={() => setDeleting(r)}><Trash2 className="size-4" /></IconButton>}
            </> },
          ]} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage} />
        </>}</Loaded>
      </Card>
      {editing && <ItemDialog item={editing === 'new' ? null : editing} items={namesQuery.data?.items ?? []} onClose={() => setEditing(null)} />}
      <ConfirmDialog open={!!deleting} onClose={() => setDeleting(null)} danger title="Delete item" confirmLabel="Delete" loading={remove.isPending}
        message={<>Delete <b>{deleting?.name}</b>? An item with purchases or stock cannot be deleted; make it inactive instead.</>}
        onConfirm={() => deleting && remove.mutate(deleting)} />
    </>
  )
}

interface ItemForm {
  sku: string; name: string; description: string; categoryId: string; baseUnitId: string; minimumStock: number
  trackingMode: TrackingMode; hasExpiry: boolean; isActive: boolean
  alternateUnits: { unitId: string; factor: number }[]
}

function ItemDialog({ item, items, onClose }: { item: Item | null; items: Item[]; onClose: () => void }) {
  const { can } = usePermissions()
  const { categories, units } = useLookups()
  const { register, handleSubmit, control, watch, setValue, formState: { errors } } = useForm<ItemForm>({
    defaultValues: item
      ? { ...item, description: item.description ?? '', categoryId: String(item.categoryId), baseUnitId: String(item.baseUnitId),
          alternateUnits: item.alternateUnits.map((u) => ({ unitId: String(u.unitId), factor: u.factor })) }
      : { sku: '', name: '', description: '', categoryId: '', baseUnitId: '', minimumStock: 0, trackingMode: 'None', hasExpiry: false, isActive: true, alternateUnits: [] },
  })
  const alternates = useFieldArray({ control, name: 'alternateUnits' })
  const tracking = watch('trackingMode')
  useEffect(() => { if (tracking !== 'Batch') setValue('hasExpiry', false) }, [tracking, setValue])

  const save = useAction((v: ItemForm) => {
    const body = { ...v, categoryId: Number(v.categoryId), baseUnitId: Number(v.baseUnitId), minimumStock: Number(v.minimumStock) || 0,
      alternateUnits: v.alternateUnits.map((u) => ({ unitId: Number(u.unitId), factor: Number(u.factor) })) }
    return item ? api.put(`/items/${item.id}`, body) : api.post('/items', body)
  }, { success: 'Item saved', onDone: onClose })

  // The item's own category or unit may be inactive by now; it must still be selectable here.
  const withCurrent = (list: { id: number; name: string }[], id?: number, name?: string) =>
    id && name && !list.some((x) => x.id === id) ? [...list, { id, name }] : list
  const unitOptions = withCurrent(units, item?.baseUnitId, item?.baseUnitName)
  const lockCategory = !!item && !can('ITEM', 'CHANGE_CATEGORY')

  return (
    <Dialog open onClose={onClose} wide title={item ? `Edit ${item.name}` : 'New item'}
      footer={<><Button variant="outline" onClick={onClose}>Cancel</Button><Button type="submit" form="item-form" loading={save.isPending}>Save</Button></>}>
      <form id="item-form" className="grid gap-4 sm:grid-cols-2" onSubmit={handleSubmit((v) => save.mutate(v))}>
        <Field label="Name" required error={errors.name?.message} className="sm:col-span-2"><Input maxLength={200} {...register('name', { required: 'Name is required' })} />
          <DuplicateWarning value={watch('name') ?? ''} candidates={items.filter((i) => i.id !== item?.id).map((i) => i.name)} />
        </Field>
        <Field label="SKU" hint={item ? 'Cannot be changed' : 'Leave empty to generate one'}><Input maxLength={50} readOnly={!!item} className={item ? 'bg-canvas text-muted' : ''} {...register('sku')} /></Field>
        <Field label="Category" required error={errors.categoryId?.message} hint={lockCategory ? 'Your role cannot change the category' : undefined}>
          <Select className={lockCategory ? 'pointer-events-none bg-canvas' : ''} tabIndex={lockCategory ? -1 : undefined} {...register('categoryId', { required: 'Category is required' })}>
            <option value="">Select</option>{withCurrent(categories, item?.categoryId, item?.categoryName).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </Select>
        </Field>
        <Field label="Base unit" required hint="Stock is kept in this unit" error={errors.baseUnitId?.message}>
          <Select {...register('baseUnitId', { required: 'Unit is required' })}><option value="">Select</option>{unitOptions.map((u) => <option key={u.id} value={u.id}>{u.name}</option>)}</Select>
        </Field>
        <Field label="Minimum stock" hint="Main store warning level, 0 for none"><Input type="number" min={0} step="any" {...register('minimumStock')} /></Field>
        <Field label="Tracking"><Select {...register('trackingMode')}><option value="None">None</option><option value="Batch">Batch number</option><option value="Serial">Serial number per piece</option></Select></Field>
        <div className="flex items-end pb-2"><Checkbox label="Has expiry date" hint="Needs batch tracking" disabled={tracking !== 'Batch'} {...register('hasExpiry')} /></div>
        <div className="sm:col-span-2">
          <div className="mb-2 flex items-center justify-between">
            <span className="text-[13px] font-semibold text-ink">Other units it can be bought in</span>
            <Button size="sm" variant="outline" icon={<Plus className="size-3.5" />} onClick={() => alternates.append({ unitId: '', factor: 1 })}>Add unit</Button>
          </div>
          {alternates.fields.map((f, i) => (
            <div key={f.id} className="mb-2 flex items-center gap-2 max-sm:flex-wrap">
              <span className="text-muted">1</span>
              <Select aria-label="Unit" required className="min-w-0 flex-1" {...register(`alternateUnits.${i}.unitId`)}><option value="">Unit</option>{units.map((u) => <option key={u.id} value={u.id}>{u.name}</option>)}</Select>
              <span className="text-muted">=</span>
              <Input aria-label="Quantity in base unit" type="number" min={0.001} step="any" required className="min-w-0 flex-1" {...register(`alternateUnits.${i}.factor`)} />
              <span className="whitespace-nowrap text-muted">{units.find((u) => String(u.id) === watch('baseUnitId'))?.name ?? 'base'}</span>
              <IconButton label="Remove unit" onClick={() => alternates.remove(i)}><Trash2 className="size-4" /></IconButton>
            </div>
          ))}
        </div>
        <Field label="Description" className="sm:col-span-2"><Textarea maxLength={1000} {...register('description')} /></Field>
        <div className="sm:col-span-2"><Checkbox label="Active" {...register('isActive')} /></div>
      </form>
    </Dialog>
  )
}
