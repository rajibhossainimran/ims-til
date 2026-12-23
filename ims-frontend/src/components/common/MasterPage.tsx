import { useEffect, useState } from 'react'
import { useForm } from 'react-hook-form'
import { Pencil, Plus, Trash2 } from 'lucide-react'
import { Button, IconButton } from '@/components/ui/button'
import { ConfirmDialog, Dialog } from '@/components/ui/dialog'
import { Card, Empty, Loaded, PageHeader, Table, type Column } from '@/components/ui/display'
import { Checkbox, Field, Input, SearchInput, Select, Textarea } from '@/components/ui/form'
import { useAction, useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import type { Named } from '@/shared/types'
import { DuplicateWarning } from './DuplicateWarning'

export interface MasterField {
  name: string
  label: string
  type?: 'text' | 'email' | 'textarea' | 'checkbox' | 'select'
  required?: boolean
  maxLength?: number
  hint?: string
  options?: Named[]
  /** Codes are printed on documents, so they are fixed after creation. */
  createOnly?: boolean
  full?: boolean
}

interface Row {
  id: number
  name: string
  isActive: boolean
}

interface Props<T extends Row> {
  title: string
  description: string
  singular: string
  url: string
  module: string
  columns: Column<T>[]
  fields: MasterField[]
  defaults?: Record<string, unknown>
  deletable?: boolean
  statusSelect?: boolean
  duplicateFields?: string[]
}

/** List, create, edit and delete for a simple master table. */
export function MasterPage<T extends Row>({ title, description, singular, url, module, columns, fields, defaults, deletable, statusSelect, duplicateFields }: Props<T>) {
  const { can } = usePermissions()
  const query = useGet<T[]>(url)
  const [search, setSearch] = useState('')
  const [editing, setEditing] = useState<T | 'new' | null>(null)
  const [deleting, setDeleting] = useState<T | null>(null)
  const remove = useAction((row: T) => api.delete(`${url}/${row.id}`), { success: `${singular} deleted`, onDone: () => setDeleting(null) })

  const actions: Column<T> = {
    header: '', className: 'w-px text-right whitespace-nowrap',
    cell: (row) => <>
      {can(module, 'UPDATE') && <IconButton label={`Edit ${row.name}`} onClick={() => setEditing(row)}><Pencil className="size-4" /></IconButton>}
      {deletable && can(module, 'DELETE') && <IconButton label={`Delete ${row.name}`} onClick={() => setDeleting(row)}><Trash2 className="size-4" /></IconButton>}
    </>,
  }

  return (
    <>
      <PageHeader title={title} description={description}
        actions={can(module, 'CREATE') && <Button icon={<Plus className="size-4" />} onClick={() => setEditing('new')}>New {singular.toLowerCase()}</Button>} />
      <Card flush title={<SearchInput value={search} onChange={setSearch} />}>
        <Loaded query={query}>{(rows) => (
          <Table columns={[...columns, actions]} rowKey={(r) => r.id}
            rows={rows.filter((r) => JSON.stringify(r).toLowerCase().includes(search.trim().toLowerCase()))}
            empty={<Empty title={search ? 'No match' : `No ${title.toLowerCase()} yet`} />} />
        )}</Loaded>
      </Card>
      <FormDialog key={editing === 'new' ? 'new' : editing?.id} row={editing} onClose={() => setEditing(null)} existingRows={query.data ?? []} {...{ singular, url, fields, defaults, statusSelect, duplicateFields }} />
      <ConfirmDialog open={!!deleting} onClose={() => setDeleting(null)} danger title={`Delete ${singular.toLowerCase()}`} confirmLabel="Delete"
        message={<>Delete <b>{deleting?.name}</b>? If it is already in use, make it inactive instead.</>}
        loading={remove.isPending} onConfirm={() => deleting && remove.mutate(deleting)} />
    </>
  )
}

function FormDialog<T extends Row>({ row, onClose, singular, url, fields, defaults, statusSelect, duplicateFields, existingRows }:
  { row: T | 'new' | null; onClose: () => void; existingRows: T[] } & Pick<Props<T>, 'singular' | 'url' | 'fields' | 'defaults' | 'statusSelect' | 'duplicateFields'>) {
  const isNew = row === 'new'
  const { register, handleSubmit, reset, watch, formState: { errors } } = useForm<Record<string, unknown>>()
  useEffect(() => {
    if (row) reset(isNew ? { isActive: true, ...defaults } : ({ ...row } as unknown as Record<string, unknown>))
  }, [row, isNew, defaults, reset])

  const save = useAction((values: Record<string, unknown>) => {
    const body = { ...values }
    for (const f of fields) if (f.type === 'select') body[f.name] = body[f.name] ? Number(body[f.name]) : null
    return isNew ? api.post(url, body) : api.put(`${url}/${(row as T).id}`, body)
  }, { success: `${singular} saved`, onDone: onClose })

  return (
    <Dialog open={!!row} onClose={onClose} title={isNew ? `New ${singular.toLowerCase()}` : `Edit ${singular.toLowerCase()}`}
      footer={<>
        <Button variant="outline" onClick={onClose}>Cancel</Button>
        <Button type="submit" form="master-form" loading={save.isPending}>Save</Button>
      </>}>
      <form id="master-form" className="grid gap-4 sm:grid-cols-2" onSubmit={handleSubmit((v) => save.mutate(v))}>
        {fields.map((f) => {
          if (f.type === 'checkbox') return <div key={f.name} className="sm:col-span-2"><Checkbox label={f.label} hint={f.hint} {...register(f.name)} /></div>
          const props = register(f.name, { required: f.required && `${f.label} is required` })
          const disabled = f.createOnly && !isNew
          return (
            <Field key={f.name} label={f.label} required={f.required} hint={disabled ? 'Cannot be changed' : f.hint}
              error={errors[f.name]?.message as string | undefined} className={f.full || f.type === 'textarea' ? 'sm:col-span-2' : undefined}>
              {f.type === 'textarea' ? <Textarea maxLength={f.maxLength ?? 500} {...props} />
                : f.type === 'select' ? <Select {...props}><option value="">None</option>{f.options?.map((o) => <option key={o.id} value={o.id}>{o.name}</option>)}</Select>
                : <Input type={f.type ?? 'text'} maxLength={f.maxLength ?? 200} readOnly={disabled} className={disabled ? 'bg-canvas text-muted' : ''} {...props} />}
              {duplicateFields?.includes(f.name) && <DuplicateWarning value={String(watch(f.name) ?? '')}
                candidates={existingRows.filter((r) => r.id !== (row && row !== 'new' ? row.id : undefined)).map((r) => String((r as unknown as Record<string, unknown>)[f.name] ?? ''))} />}
            </Field>
          )
        })}
        {statusSelect
          ? <Field label="Status"><Select {...register('isActive', { setValueAs: (value) => value === 'true' })}><option value="true">Active</option><option value="false">Inactive</option></Select></Field>
          : <div className="sm:col-span-2"><Checkbox label="Active" hint="Inactive records stay on old documents but cannot be chosen for new ones." {...register('isActive')} /></div>}
      </form>
    </Dialog>
  )
}
