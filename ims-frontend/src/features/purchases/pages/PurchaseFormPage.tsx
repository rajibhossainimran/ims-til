import { useState } from 'react'
import { toast } from 'sonner'
import { Controller, useFieldArray, useForm } from 'react-hook-form'
import { useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { Eye, Plus, Trash2 } from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'
import { useFilePreview } from '../components/FilePreview'
import { Button, IconButton, LinkButton } from '@/components/ui/button'
import { Card, CategoryBadge, Loaded, PageHeader } from '@/components/ui/display'
import { FileDrop, FileIcon, MAX_FILES, PendingFiles, acceptFiles, fileSize } from '../components/Attachments'
import { Field, Input, Picker, Select, Textarea } from '@/components/ui/form'
import { useAction, useGet, useLookups, type Lookups } from '@/hooks/useApi'
import { api, type ApiError } from '@/shared/api/client'
import { fmtMoney, fmtQty, round3, today } from '@/shared/lib/utils'
import type { Purchase } from '../types'
import { DuplicateWarning } from '@/components/common/DuplicateWarning'
import type { Paged } from '@/shared/types'
import type { PurchaseRow } from '../types'

interface Line { itemId: number | null; unitId: number | null; supplierId: number | null; quantity: string; unitPrice: string; batchNo: string; expiryDate: string; remarks: string; serials: string }
interface PurchaseForm { supplierId: number | null; projectStoreId: number | null; supplierInvoiceNo: string; purchaseDate: string; remarks: string; items: Line[] }

const emptyLine: Line = { itemId: null, unitId: null, supplierId: null, quantity: '', unitPrice: '', batchNo: '', expiryDate: '', remarks: '', serials: '' }
const splitSerials = (text: string) => text.split(/[\n,]+/).map((s) => s.trim()).filter(Boolean)

export function PurchaseFormPage({ project = false }: { project?: boolean }) {
  const { id } = useParams()
  const query = useGet<Purchase>(id ? `/purchases/${id}` : null)
  const lookups = useLookups()
  if (!id) return <PurchaseForm lookups={lookups} project={project} />
  return <Loaded query={query}>{(purchase) => <PurchaseForm key={purchase.id} purchase={purchase} lookups={lookups} project={!!purchase.projectStoreId} />}</Loaded>
}

function PurchaseForm({ purchase, lookups, project }: { purchase?: Purchase; lookups: Lookups; project: boolean }) {
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const base = project ? R.PROJECT_PURCHASES : R.PURCHASES
  const purchaseRows = useGet<Paged<PurchaseRow>>('/purchases', { pageNumber: 1, pageSize: 200 }).data?.items ?? []
  // The version that was opened; a background refresh must not hide someone else's change.
  const [version] = useState(purchase?.version)
  const { register, control, handleSubmit, watch, setValue, formState: { errors } } = useForm<PurchaseForm>({
    defaultValues: purchase
      ? { supplierId: purchase.supplierId, projectStoreId: purchase.projectStoreId, supplierInvoiceNo: purchase.supplierInvoiceNo ?? '', purchaseDate: purchase.purchaseDate, remarks: purchase.remarks ?? '',
          items: purchase.items.map((i) => ({ itemId: i.itemId, unitId: i.unitId, supplierId: i.supplierId, quantity: String(i.quantity), unitPrice: String(i.unitPrice), batchNo: i.batchNo ?? '', expiryDate: i.expiryDate ?? '', remarks: i.remarks ?? '', serials: i.serialNumbers.join('\n') })) }
      : { supplierId: null, projectStoreId: project ? Number(params.get('project')) || null : null, supplierInvoiceNo: '', purchaseDate: today(), remarks: '', items: [{ ...emptyLine }] },
  })
  const lines = useFieldArray({ control, name: 'items' })
  const projects = lookups.stores.filter((s) => s.type === 'Project')
  const [files, setFiles] = useState<File[]>([])
  const { open, preview } = useFilePreview()
  const attached = purchase?.documents ?? []
  const room = MAX_FILES - attached.length - files.length
  const items = watch('items')
  // A line without its own supplier is bought from the purchase's supplier.
  const headerSupplier = lookups.suppliers.find((s) => s.id === watch('supplierId'))?.name
  const total = items.reduce((sum, l) => sum + (Number(l.quantity) || 0) * (Number(l.unitPrice) || 0), 0)

  const save = useAction(async (v: PurchaseForm) => {
    const body = {
      ...v, version, projectStoreId: project ? v.projectStoreId : null,
      items: v.items.map((l) => ({
        itemId: l.itemId, unitId: l.unitId, supplierId: l.supplierId, quantity: Number(l.quantity), unitPrice: Number(l.unitPrice),
        batchNo: l.batchNo || null, expiryDate: l.expiryDate || null, remarks: l.remarks || null, serialNumbers: splitSerials(l.serials),
      })),
    }
    const id = purchase ? await api.put(`/purchases/${purchase.id}`, body).then(() => purchase.id) : await api.post<number>('/purchases', body)
    // The purchase is saved; a file that fails is reported and can be added again on the purchase page.
    const failed: string[] = []
    for (const f of files) {
      const form = new FormData()
      form.append('file', f)
      await api.post(`/purchases/${id}/invoices`, form, { timeout: 120000 }).catch((e: ApiError) => failed.push(`${f.name}: ${e.message}`))
    }
    if (failed.length) toast.error(`The purchase is saved, but ${failed.length} ${failed.length === 1 ? 'file was' : 'files were'} not attached. ${failed.join(' ')}`, { duration: 15000 })
    return id
  }, { success: 'Purchase saved', onDone: (id) => navigate(`${base}/${id}`) })

  return (
    <form onSubmit={handleSubmit((v) => save.mutate(v))}>
      <PageHeader title={purchase ? `Edit ${purchase.referenceNo}` : project ? 'New project purchase' : 'New purchase'} back={purchase ? `${base}/${purchase.id}` : base} pinActions
        actions={<>
          <LinkButton variant="outline" to={purchase ? `${base}/${purchase.id}` : base}>Cancel</LinkButton>
          <Button type="submit" loading={save.isPending}>Save draft</Button>
        </>} />
      <Card className="mb-5">
        <div className="grid gap-4 md:grid-cols-3">
          <Field group label="Supplier" hint={headerSupplier ? undefined : 'Optional. Leave empty to choose a supplier on each line.'}>
            <Controller control={control} name="supplierId" render={({ field }) => (
              <Picker label="Supplier" clearable value={field.value} onChange={field.onChange} options={lookups.suppliers.map((s) => ({ value: s.id, label: s.name }))} />
            )} />
          </Field>
          <Field label="Supplier invoice number"><Input maxLength={100} {...register('supplierInvoiceNo')} />
            <DuplicateWarning value={watch('supplierInvoiceNo') ?? ''} candidates={purchaseRows.filter((p) => p.id !== purchase?.id).map((p) => p.supplierInvoiceNo ?? '')} />
          </Field>
          <Field label="Purchase date" required error={errors.purchaseDate?.message}><Input type="date" max={today()} {...register('purchaseDate', { required: 'Date is required' })} /></Field>
          {project && (
            <Field group label="Project" required error={errors.projectStoreId?.message} hint={projects.length === 0 ? 'No project yet. Create one on the Projects page.' : 'The stock is added to this project, not to the main store.'} className="md:col-span-3">
              <Controller control={control} name="projectStoreId" rules={{ required: 'Choose the project' }} render={({ field }) => (
                <Picker label="Project" value={field.value} onChange={field.onChange}
                  options={projects.map((s) => ({ value: s.id, label: s.name, hint: s.code }))} />
              )} />
            </Field>
          )}
          <Field label="Remarks" className="md:col-span-3"><Textarea rows={2} maxLength={1000} {...register('remarks')} /></Field>
        </div>
      </Card>

      <Card title="Items" flush>
        <div className="divide-y divide-line">
          {lines.fields.map((f, i) => {
            const line = items[i] ?? emptyLine
            const item = lookups.items.find((x) => x.id === line.itemId)
            const unit = item?.units.find((u) => u.id === line.unitId)
            const base = item?.units[0]
            const serialCount = splitSerials(line.serials).length
            const baseQuantity = round3((Number(line.quantity) || 0) * (unit?.factor ?? 1))
            const error = errors.items?.[i]
            return (
              <div key={f.id} className="grid grid-cols-2 gap-3 px-4 py-4 sm:px-5 md:grid-cols-[1fr_1fr_1fr_1fr_1fr_auto_auto] xl:grid-cols-[minmax(0,1.3fr)_minmax(0,1fr)_110px_120px_130px_150px_auto_auto]">
                <Field group label="Item" required error={error?.itemId?.message} className="col-span-2 min-w-0 md:col-span-4 xl:col-span-1">
                  <Controller control={control} name={`items.${i}.itemId`} rules={{ required: 'Choose an item' }} render={({ field }) => (
                    <Picker label={`Item ${i + 1}`} placeholder="Search name or SKU" value={field.value}
                      options={lookups.items.map((x) => ({ value: x.id, label: x.name, hint: x.sku }))}
                      onChange={(v) => { field.onChange(v); setValue(`items.${i}.unitId`, lookups.items.find((x) => x.id === v)?.units[0].id ?? null) }} />
                  )} />
                  {item && <span className="mt-1.5 block"><CategoryBadge name={item.categoryName} /></span>}
                </Field>
                <Field group label="Supplier" required={!headerSupplier} error={error?.supplierId?.message} className="col-span-2 min-w-0 md:col-span-3 xl:col-span-1">
                  <Controller control={control} name={`items.${i}.supplierId`}
                    rules={{ validate: (v, form) => v != null || form.supplierId != null || 'Choose the supplier' }} render={({ field }) => (
                    <Picker label={`Supplier of line ${i + 1}`} clearable value={field.value} onChange={field.onChange}
                      placeholder={headerSupplier ? `Same: ${headerSupplier}` : 'Choose supplier'}
                      options={lookups.suppliers.map((s) => ({ value: s.id, label: s.name }))} />
                  )} />
                </Field>
                <Field label="Unit">
                  <Select value={line.unitId ?? ''} disabled={!item} onChange={(e) => setValue(`items.${i}.unitId`, Number(e.target.value))}>
                    {item?.units.map((u) => <option key={u.id} value={u.id}>{u.name}</option>)}
                  </Select>
                </Field>
                <Field label="Quantity" required error={error?.quantity?.message} hint={unit && unit.factor !== 1 && baseQuantity > 0 ? `${fmtQty(baseQuantity)} ${base?.name}` : undefined}>
                  <Input type="number" inputMode="decimal" min={0} step={unit?.allowsDecimal ? 'any' : 1} className="text-right" {...register(`items.${i}.quantity`, { validate: (v) => Number(v) > 0 || 'Enter a quantity' })} />
                </Field>
                <Field label="Unit price" required error={error?.unitPrice?.message}>
                  <Input type="number" inputMode="decimal" min={0} step="any" className="text-right" {...register(`items.${i}.unitPrice`, { validate: (v) => (v !== '' && Number(v) >= 0) || 'Enter a price' })} />
                </Field>
                <Field label="Remarks"><Textarea rows={1} maxLength={1000} {...register(`items.${i}.remarks`)} /></Field>
                <div className="text-right max-md:flex max-md:items-center max-md:gap-2"><span className="mb-1.5 block text-[13px] font-semibold text-ink max-md:mb-0">Total</span><span className="num block md:pt-2.5 font-semibold text-ink">{fmtMoney((Number(line.quantity) || 0) * (Number(line.unitPrice) || 0))}</span></div>
                <div className="flex items-start justify-end max-md:items-center md:pt-7"><IconButton label={`Remove line ${i + 1}`} disabled={lines.fields.length === 1} onClick={() => lines.remove(i)}><Trash2 className="size-4" /></IconButton></div>
                {item && item.trackingMode !== 'None' && (
                  <div className="grid gap-3 rounded-lg bg-canvas p-3 col-span-2 md:col-span-7 md:grid-cols-2 xl:col-span-8">
                    {item.trackingMode === 'Batch' && <Field label="Batch number" required error={error?.batchNo?.message}><Input maxLength={100} {...register(`items.${i}.batchNo`, { required: 'Batch number is required' })} /></Field>}
                    {item.hasExpiry && <Field label="Expiry date" required error={error?.expiryDate?.message}><Input type="date" {...register(`items.${i}.expiryDate`, { required: 'Expiry date is required' })} /></Field>}
                    {item.trackingMode === 'Serial' && (
                      <Field label="Serial numbers" required className="md:col-span-2" hint={`${serialCount} of ${fmtQty(baseQuantity)} entered. One per line, or separated by commas.`} error={error?.serials?.message}>
                        <Textarea rows={4} {...register(`items.${i}.serials`, { validate: (v, form) => {
                          const row = form.items[i]
                          const factor = item.units.find((u) => u.id === row.unitId)?.factor ?? 1
                          return splitSerials(v).length === Number(row.quantity) * factor || 'Enter one serial number for every piece'
                        } })} />
                      </Field>
                    )}
                  </div>
                )}
              </div>
            )
          })}
        </div>
        <div className="border-t border-line px-4 py-3 sm:px-5">
          <Button size="sm" variant="outline" icon={<Plus className="size-3.5" />} onClick={() => lines.append({ ...emptyLine })}>Add item</Button>
        </div>
        <div className="flex items-center justify-between border-t-2 border-line px-4 py-4 sm:px-5">
          <span className="text-muted">{lines.fields.length} {lines.fields.length === 1 ? 'line' : 'lines'}</span>
          <span className="text-lg font-bold text-ink">৳ {fmtMoney(total)}</span>
        </div>
      </Card>

      <Card className="mt-5" title="Attachments" actions={<span className="text-[13px] text-muted">{attached.length + files.length} of {MAX_FILES}</span>}>
        {attached.length > 0 && (
          <ul className="mb-3 space-y-2">
            {attached.map((d) => (
              <li key={d.id} className="flex items-center gap-3 rounded-lg bg-canvas px-3 py-2">
                <FileIcon name={d.fileName} />
                <span className="min-w-0 flex-1"><button type="button" className="block max-w-full truncate text-left font-medium text-ink hover:text-brand hover:underline" onClick={() => open({ name: d.fileName, url: `/purchases/${purchase!.id}/invoices/${d.id}` })}>{d.fileName}</button><span className="text-xs text-muted">{fileSize(d.size)}, already attached</span></span>
                <IconButton label={`View ${d.fileName}`} onClick={() => open({ name: d.fileName, url: `/purchases/${purchase!.id}/invoices/${d.id}` })}><Eye className="size-4" /></IconButton>
              </li>
            ))}
          </ul>
        )}
        <FileDrop disabled={room <= 0 || save.isPending} onFiles={(chosen) => setFiles([...files, ...acceptFiles(chosen, room)])} />
        <PendingFiles files={files} onView={(f) => open({ name: f.name, file: f })} onRemove={(i) => setFiles(files.filter((_, n) => n !== i))} />
        {preview}
      </Card>
    </form>
  )
}
