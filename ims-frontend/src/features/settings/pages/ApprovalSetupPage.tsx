import { useEffect, useState } from 'react'
import { ArrowDown, ArrowUp, Trash2 } from 'lucide-react'
import { Button, IconButton } from '@/components/ui/button'
import { Card, Loaded, PageHeader } from '@/components/ui/display'
import { Picker } from '@/components/ui/form'
import { useAction, useGet, useLookups } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import type { DocumentType } from '@/shared/types'

const documents: { type: DocumentType; title: string; text: string }[] = [
  { type: 'Purchase', title: 'Purchase', text: 'Every purchase. Stock is added after the last step.' },
  { type: 'StockIssue', title: 'Stock issue', text: 'Main store to sub-store, when the voucher has an item whose category needs approval.' },
  { type: 'Distribution', title: 'Distribution', text: 'Sub-store to user or department, for the same categories.' },
]

export function ApprovalSetupPage() {
  return (
    <>
      <PageHeader title="Approval setup" description="Choose the roles that approve, in order. Changes apply to documents submitted from now on." />
      <div className="grid items-start gap-5 lg:grid-cols-3">{documents.map((d) => <StepsCard key={d.type} {...d} />)}</div>
    </>
  )
}

function StepsCard({ type, title, text }: (typeof documents)[number]) {
  const { can } = usePermissions()
  const { roles } = useLookups()
  const query = useGet<{ roleId: number; roleName: string }[]>(`/approval-steps/${type}`)
  const [steps, setSteps] = useState<number[]>([])
  const saved = query.data?.map((s) => s.roleId)
  const savedKey = saved?.join()
  useEffect(() => { if (savedKey !== undefined) setSteps(savedKey ? savedKey.split(',').map(Number) : []) }, [savedKey])
  const save = useAction(() => api.put(`/approval-steps/${type}`, { roleIds: steps }), { success: `${title} approval saved` })
  const editable = can('APPROVAL_SETUP', 'UPDATE')
  const move = (from: number, to: number) => setSteps((list) => { const next = [...list]; next.splice(to, 0, next.splice(from, 1)[0]); return next })

  return (
    <Card title={title}>
      <p className="mb-4 text-muted">{text}</p>
      <Loaded query={query}>{() => <>
        {steps.length === 0 && <p className="mb-3 rounded-lg bg-transit-soft px-3 py-2 font-medium text-transit">No steps yet, so nothing can be submitted.</p>}
        <ol className="space-y-2">
          {steps.map((id, i) => (
            <li key={id} className="flex items-center gap-1 sm:gap-2 rounded-lg border border-line px-3 py-1.5">
              <span className="flex size-6 items-center justify-center rounded-full bg-brand-soft text-xs font-bold text-brand-dark">{i + 1}</span>
              <span className="min-w-0 flex-1 font-semibold break-words text-ink">{roles.find((r) => r.id === id)?.name ?? query.data?.find((s) => s.roleId === id)?.roleName}</span>
              {editable && <>
                <IconButton label="Move up" disabled={i === 0} onClick={() => move(i, i - 1)}><ArrowUp className="size-4" /></IconButton>
                <IconButton label="Move down" disabled={i === steps.length - 1} onClick={() => move(i, i + 1)}><ArrowDown className="size-4" /></IconButton>
                <IconButton label="Remove step" onClick={() => setSteps(steps.filter((s) => s !== id))}><Trash2 className="size-4" /></IconButton>
              </>}
            </li>
          ))}
        </ol>
        {editable && (
          <div className="mt-3 space-y-3">
            <Picker placeholder="Add a role" value={null} onChange={(id) => id && setSteps([...steps, id])}
              options={roles.filter((r) => !steps.includes(r.id)).map((r) => ({ value: r.id, label: r.name }))} />
            <Button className="w-full" disabled={steps.length === 0 || steps.join() === savedKey} loading={save.isPending} onClick={() => save.mutate(undefined)}>Save</Button>
          </div>
        )}
      </>}</Loaded>
    </Card>
  )
}
