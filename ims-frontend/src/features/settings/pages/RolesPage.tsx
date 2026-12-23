import { useMemo, useState } from 'react'
import { Lock, Pencil, Plus, Trash2 } from 'lucide-react'
import { Button, IconButton } from '@/components/ui/button'
import { ConfirmDialog, Dialog } from '@/components/ui/dialog'
import { Badge, Card, Loaded, PageHeader, Table } from '@/components/ui/display'
import { Loader } from '@/components/ui/loader'
import { Field, Input } from '@/components/ui/form'
import { useAction, useGet } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { humanize } from '@/shared/lib/utils'
import { DuplicateWarning } from '@/components/common/DuplicateWarning'

interface Role { id: number; name: string; description: string | null; isSystemRole: boolean; purchaseEditLimit: number | null; userCount: number; permissionIds: number[] }
interface Permission { id: number; module: string; action: string; code: string }

export function RolesPage() {
  const { can } = usePermissions()
  const query = useGet<Role[]>('/roles')
  const [editing, setEditing] = useState<Role | 'new' | null>(null)
  const [deleting, setDeleting] = useState<Role | null>(null)
  const remove = useAction((role: Role) => api.delete(`/roles/${role.id}`), { success: 'Role deleted', onDone: () => setDeleting(null) })

  return (
    <>
      <PageHeader title="Roles" description="A role is a set of permissions. Who approves what is set on the Approval setup page."
        actions={can('ROLE_MANAGEMENT', 'CREATE') && <Button icon={<Plus className="size-4" />} onClick={() => setEditing('new')}>New role</Button>} />
      <Card flush>
        <Loaded query={query}>{(roles) => (
          <Table rows={roles} rowKey={(r) => r.id} columns={[
            { header: 'Role', cell: (r) => <><span className="font-semibold text-ink">{r.isSystemRole ? humanize(r.name) : r.name}</span>{r.description && <span className="block text-xs text-muted">{r.description}</span>}</> },
            { header: 'Permissions', cell: (r) => (r.isSystemRole ? <Badge tone="good">All</Badge> : r.permissionIds.length) },
            { header: 'Users', num: true, cell: (r) => r.userCount },
            { header: '', className: 'w-px whitespace-nowrap text-right', cell: (r) => r.isSystemRole ? <Lock aria-label="System role" className="mr-2 inline size-4 text-muted" /> : <>
              {can('ROLE_MANAGEMENT', 'UPDATE') && <IconButton label={`Edit ${r.name}`} onClick={() => setEditing(r)}><Pencil className="size-4" /></IconButton>}
              {can('ROLE_MANAGEMENT', 'DELETE') && <IconButton label={`Delete ${r.name}`} onClick={() => setDeleting(r)}><Trash2 className="size-4" /></IconButton>}
            </> },
          ]} />
        )}</Loaded>
      </Card>
      {editing && <RoleDialog role={editing === 'new' ? null : editing} roles={query.data ?? []} onClose={() => setEditing(null)} />}
      <ConfirmDialog open={!!deleting} onClose={() => setDeleting(null)} danger title="Delete role" confirmLabel="Delete" loading={remove.isPending}
        message={<>Delete <b>{deleting?.name}</b>? A role used by users or approvals cannot be deleted.</>} onConfirm={() => deleting && remove.mutate(deleting)} />
    </>
  )
}

function RoleDialog({ role, roles, onClose }: { role: Role | null; roles: Role[]; onClose: () => void }) {
  const { can } = usePermissions()
  const permissions = useGet<Permission[]>('/roles/permissions').data
  const [name, setName] = useState(role?.name ?? '')
  const [description, setDescription] = useState(role?.description ?? '')
  const [purchaseEditLimit, setPurchaseEditLimit] = useState(role?.purchaseEditLimit?.toString() ?? '')
  const [selected, setSelected] = useState(() => new Set(role?.permissionIds))
  const modules = useMemo(() => Map.groupBy(permissions ?? [], (p) => p.module), [permissions])
  const save = useAction(() => {
    const body = { name, description, purchaseEditLimit: purchaseEditLimit === '' ? null : Number(purchaseEditLimit), permissionIds: [...selected] }
    return role ? api.put(`/roles/${role.id}`, body) : api.post('/roles', body)
  }, { success: 'Role saved', onDone: onClose })

  const toggle = (list: Permission[], on: boolean) => setSelected((old) => {
    const next = new Set(old)
    // Nobody can grant or remove what they do not hold; the API refuses it as well.
    list.filter((p) => can(p.module, p.action)).forEach((p) => (on ? next.add(p.id) : next.delete(p.id)))
    return next
  })

  return (
    <Dialog open onClose={onClose} wide title={role ? `Edit ${role.name}` : 'New role'} description={`${selected.size} permissions selected`}
      footer={<><Button variant="outline" onClick={onClose}>Cancel</Button>      <Button disabled={!name.trim() || (purchaseEditLimit !== '' && (!/^\d+$/.test(purchaseEditLimit) || Number(purchaseEditLimit) > 100))} loading={save.isPending} onClick={() => save.mutate(undefined)}>Save</Button></>}>
      <div className="mb-5 grid gap-4 sm:grid-cols-2">
        <Field label="Role name" required><Input value={name} maxLength={100} onChange={(e) => setName(e.target.value)} />
          <DuplicateWarning value={name} candidates={roles.filter((r) => r.id !== role?.id).map((r) => r.name)} />
        </Field>
        <Field label="Description"><Input value={description} maxLength={500} onChange={(e) => setDescription(e.target.value)} /></Field>
        {!role?.isSystemRole && <Field label="Purchase edit limit" hint="Maximum times users with this role can edit a purchase. Leave blank for no role-specific limit." className="sm:col-span-2">
          <Input type="number" min={0} max={100} value={purchaseEditLimit} onChange={(e) => setPurchaseEditLimit(e.target.value)} />
        </Field>}
      </div>
      {!permissions ? <Loader /> : (
        <div className="divide-y divide-line rounded-lg border border-line">
          {[...modules].map(([module, list]) => {
            const all = list.every((p) => selected.has(p.id))
            return (
              <div key={module} className="grid gap-x-4 gap-y-2 px-4 py-3 sm:grid-cols-[180px_1fr]">
                <label className="flex cursor-pointer items-center gap-2 font-semibold text-ink">
                  <input type="checkbox" className="size-4 accent-brand" checked={all} onChange={(e) => toggle(list, e.target.checked)} />{humanize(module)}
                </label>
                <div className="flex flex-wrap gap-x-5 gap-y-1.5">
                  {list.map((p) => (
                    <label key={p.id} className="flex cursor-pointer items-center gap-1.5 has-disabled:opacity-40">
                      <input type="checkbox" className="size-4 accent-brand" disabled={!can(p.module, p.action)} checked={selected.has(p.id)} onChange={(e) => toggle([p], e.target.checked)} />
                      {humanize(p.action)}
                    </label>
                  ))}
                </div>
              </div>
            )
          })}
        </div>
      )}
    </Dialog>
  )
}
