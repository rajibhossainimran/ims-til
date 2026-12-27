import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { Pencil, Plus, Send, ShoppingCart } from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'
import { Button, LinkButton } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { ActiveBadge, Badge, Card, Empty, Loaded, PageHeader, StatusBadge, Table } from '@/components/ui/display'
import { Checkbox, Field, Input, MultiPicker, Select } from '@/components/ui/form'
import { StoreStock } from '@/features/stock/pages/StockPages'
import { useAction, useGet, useLookups } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { DuplicateWarning } from '@/components/common/DuplicateWarning'
import { fmtDate, fmtMoney } from '@/shared/lib/utils'
import type { Paged } from '@/shared/types'
import type { PurchaseRow } from '@/features/purchases/types'

interface Member { id: number; name: string; departmentName: string | null; isActive: boolean }
interface Project { id: number; code: string; name: string; isActive: boolean; members: Member[]; itemCount: number; stockValue: number }

/**
 * Project-wise stock, kept apart from the main store: purchases made for a project add to its stock,
 * and its stock is distributed only to the users assigned to the project.
 */
export function ProjectsPage() {
  const { can } = usePermissions()
  const [params, setParams] = useSearchParams()
  const query = useGet<Project[]>('/projects')
  const [editing, setEditing] = useState<Project | 'new' | null>(null)
  return (
    <>
      <PageHeader title="Projects" description="Each project has its own stock, separate from the main store. Buy for a project on the purchase form, then distribute its stock to the project's members."
        actions={can('PROJECT', 'CREATE') && <Button icon={<Plus className="size-4" />} onClick={() => setEditing('new')}>New project</Button>} />
      <Loaded query={query}>{(projects) => {
        const current = projects.find((p) => String(p.id) === params.get('project')) ?? projects.find((p) => p.isActive) ?? projects[0]
        if (!current) return <Card><Empty title="No projects yet">{can('PROJECT', 'CREATE') ? 'Create a project, then assign its users.' : 'Ask an admin to create a project.'}</Empty></Card>
        return <>
          <div className="no-print mb-4 flex flex-wrap items-center gap-3 rounded-xl border border-line bg-white px-4 py-3">
            <label htmlFor="project" className="font-semibold text-ink">Project</label>
            <Select id="project" className="w-full sm:w-80" value={current.id} onChange={(e) => setParams({ project: e.target.value })}>
              {projects.map((p) => <option key={p.id} value={p.id}>{p.name}{p.isActive ? '' : ' (closed)'}</option>)}
            </Select>
            <span className="text-[13px] text-muted">{projects.length} {projects.length === 1 ? 'project' : 'projects'}</span>
          </div>
          <Card className="mb-5" title={<span className="flex flex-wrap items-center gap-2">{current.name}<Badge>{current.code}</Badge><ActiveBadge active={current.isActive} /></span>}
            actions={<>
              {can('PURCHASE', 'CREATE') && current.isActive && <LinkButton size="sm" variant="outline" to={`${R.PROJECT_PURCHASES}/new?project=${current.id}`} icon={<ShoppingCart className="size-3.5" />}>Buy for project</LinkButton>}
              {can('DISTRIBUTION', 'CREATE') && current.isActive && <LinkButton size="sm" variant="outline" to={`${R.PROJECT_DISTRIBUTIONS}/new?from=${current.id}`} icon={<Send className="size-3.5" />}>Distribute</LinkButton>}
              {can('PROJECT', 'UPDATE') && <Button size="sm" variant="outline" icon={<Pencil className="size-3.5" />} onClick={() => setEditing(current)}>Edit</Button>}
            </>}>
            <div className="grid gap-4 sm:grid-cols-[auto_minmax(0,1fr)]">
              <div className="flex gap-6">
                <div><p className="text-xs text-muted">Stock value</p><p className="text-lg font-bold text-ink">৳ {fmtMoney(current.stockValue)}</p></div>
                <div><p className="text-xs text-muted">Items in stock</p><p className="text-lg font-bold text-ink">{current.itemCount}</p></div>
              </div>
              <div>
                <p className="mb-1.5 text-xs text-muted">Members, who can receive this project's stock ({current.members.length})</p>
                {current.members.length === 0 ? <p className="text-muted">No members yet.{can('PROJECT', 'UPDATE') && ' Use Edit to assign users.'}</p> : (
                  <div className="flex flex-wrap gap-1.5">
                    {current.members.map((m) => <Badge key={m.id} tone={m.isActive ? 'brand' : 'neutral'}>{m.name}{m.departmentName && `, ${m.departmentName}`}{!m.isActive && ' (disabled)'}</Badge>)}
                  </div>
                )}
              </div>
            </div>
          </Card>
          <StoreStock key={current.id} storeId={current.id} storeName={current.name} />
          <ProjectPurchases project={current} />
        </>
      }}</Loaded>
      {editing && <ProjectDialog project={editing === 'new' ? null : editing} projects={query.data ?? []} onClose={() => setEditing(null)}
        onSaved={(id) => setParams({ project: String(id) })} />}
    </>
  )
}

function ProjectPurchases({ project }: { project: Project }) {
  const query = useGet<Paged<PurchaseRow>>('/purchases', { projectStoreId: project.id, pageNumber: 1, pageSize: 5 })
  return (
    <Card className="mt-5" flush title="Recent project purchases"
      actions={<LinkButton size="sm" variant="outline" to={`${R.PROJECT_PURCHASES}?projectStoreId=${project.id}`}>View all</LinkButton>}>
      <Loaded query={query}>{(data) => <Table rows={data.items} rowKey={(p) => p.id}
        empty={<Empty title="No purchases for this project" />}
        columns={[
          { header: 'Reference', cell: (p) => <Link to={`${R.PROJECT_PURCHASES}/${p.id}`} className="font-semibold text-brand hover:underline">{p.referenceNo}</Link> },
          { header: 'Date', cell: (p) => fmtDate(p.purchaseDate) },
          { header: 'Supplier', cell: (p) => p.supplierName },
          { header: 'Lines', num: true, cell: (p) => p.itemCount },
          { header: 'Amount', num: true, cell: (p) => `৳ ${fmtMoney(p.totalAmount)}` },
          { header: 'Status', cell: (p) => <StatusBadge status={p.status} /> },
        ]} />}</Loaded>
    </Card>
  )
}

function ProjectDialog({ project, projects, onClose, onSaved }: { project: Project | null; projects: Project[]; onClose: () => void; onSaved: (id: number) => void }) {
  const { users } = useLookups()
  const [code, setCode] = useState(project?.code ?? '')
  const [name, setName] = useState(project?.name ?? '')
  const [isActive, setIsActive] = useState(project?.isActive ?? true)
  const [memberIds, setMemberIds] = useState<number[]>(project?.members.map((m) => m.id) ?? [])
  // Disabled users stay on the list so saving does not drop them silently.
  const options = [...users.map((u) => ({ value: u.id, label: u.name, hint: u.departmentName ?? undefined })),
    ...(project?.members.filter((m) => !users.some((u) => u.id === m.id)).map((m) => ({ value: m.id, label: m.name, hint: 'disabled' })) ?? [])]
  const save = useAction(() => {
    const body = { code, name, isActive, memberIds }
    return project ? api.put(`/projects/${project.id}`, body).then(() => project.id) : api.post<number>('/projects', body)
  }, { success: 'Project saved', onDone: (id) => { onSaved(id); onClose() } })
  return (
    <Dialog open onClose={onClose} title={project ? `Edit ${project.name}` : 'New project'}
      footer={<>
        <Button variant="outline" onClick={onClose}>Cancel</Button>
        <Button disabled={!name.trim() || (!project && !code.trim())} loading={save.isPending} onClick={() => save.mutate(undefined)}>Save</Button>
      </>}>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Code" required hint={project ? 'Cannot be changed' : 'Printed on documents'}>
          <Input maxLength={30} value={code} readOnly={!!project} className={project ? 'bg-canvas text-muted' : ''} onChange={(e) => setCode(e.target.value)} />
          <DuplicateWarning value={code} candidates={projects.filter((p) => p.id !== project?.id).map((p) => p.code)} />
        </Field>
        <Field label="Name" required><Input maxLength={200} value={name} onChange={(e) => setName(e.target.value)} />
          <DuplicateWarning value={name} candidates={projects.filter((p) => p.id !== project?.id).map((p) => p.name)} />
        </Field>
        <Field group label="Members" className="sm:col-span-2" hint="The users this project's stock can be distributed to">
          <MultiPicker label="Members" placeholder="Choose users" options={options} value={memberIds} onChange={setMemberIds} />
        </Field>
        <div className="sm:col-span-2"><Checkbox label="Active" hint="A closed project keeps its history but cannot be bought for or distributed from. Only a project without stock can be closed." checked={isActive} onChange={(e) => setIsActive(e.target.checked)} /></div>
      </div>
    </Dialog>
  )
}
