import { useMemo, useState } from 'react'
import { useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { Trash2 } from 'lucide-react'
import { Button, IconButton, LinkButton } from '@/components/ui/button'
import { Badge, Card, CategoryBadge, Empty, Loaded, PageHeader } from '@/components/ui/display'
import { Field, Input, Picker, Select, Textarea } from '@/components/ui/form'
import { issuableStores, storeLabel, useAction, useGet, useLookups } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { cn, fmtDate, fmtMoney, fmtPrice, fmtQty } from '@/shared/lib/utils'
import { kindOf, type Kind } from '../config'
import type { AvailableLot, Transfer } from '../types'

interface Line { lotId: number; quantity: string; serials: string[] }

export function TransferFormPage({ kind, project: forProject = false }: { kind: Kind; project?: boolean }) {
  const { id } = useParams()
  const query = useGet<Transfer>(id ? `${kindOf(kind).api}/${id}` : null)
  if (!id) return <TransferForm kind={kind} forProject={forProject} />
  return <Loaded query={query}>{(t) => <TransferForm key={t.id} kind={kind} forProject={forProject} transfer={t} />}</Loaded>
}

function TransferForm({ kind, forProject, transfer }: { kind: Kind; forProject: boolean; transfer?: Transfer }) {
  const k = kindOf(kind, forProject)
  const [params] = useSearchParams()
  const navigate = useNavigate()
  const { user, can } = usePermissions()
  const { stores, users, departments } = useLookups()
  const subs = issuableStores(stores)
  // A distribution leaves an assigned sub-store; a project distribution leaves a project.
  const mine = forProject
    ? stores.filter((s) => s.type === 'Project' && can('PROJECT'))
    : stores.filter((s) => s.type === 'Sub' && (user?.isSuperAdmin || user?.storeIds.includes(s.id)))
  const [version] = useState(transfer?.version)
  const [fromStoreId, setFromStoreId] = useState<number | null>(transfer?.fromStoreId ?? (Number(params.get('from')) || null))
  const [toStoreId, setToStoreId] = useState<number | null>(transfer?.toStoreId ?? null)
  const [recipientType, setRecipientType] = useState<'user' | 'department'>(transfer?.recipientDepartmentId ? 'department' : 'user')
  const [recipientId, setRecipientId] = useState<number | null>(transfer?.recipientUserId ?? transfer?.recipientDepartmentId ?? null)
  const [remarks, setRemarks] = useState(transfer?.remarks ?? '')
  const [issueDate, setIssueDate] = useState(transfer?.createdAt.slice(0, 10) ?? new Date().toLocaleDateString('en-CA'))
  const [approverId, setApproverId] = useState<number | null>(transfer?.approverId ?? null)
  const approvers = useGet<{ userId: number; name: string; roles: string | null }[]>(kind === 'issue' ? '/stock-issues/approvers' : null).data ?? []
  const [lines, setLines] = useState<Line[]>(transfer?.items.map((i) => ({ lotId: i.lotId, quantity: String(i.quantity), serials: i.serialNumbers })) ?? [])
  const [itemId, setItemId] = useState<number | null>(null)

  const from = kind === 'issue' ? null : (fromStoreId ?? (mine.length === 1 ? mine[0].id : null))
  const project = stores.find((s) => s.id === from && s.type === 'Project')
  const receiverType = project ? 'user' : recipientType
  const lotsQuery = useGet<AvailableLot[]>(kind === 'issue' || from ? `${k.api}/available-lots` : null, { fromStoreId: from, transferId: transfer?.dispatchedAt ? transfer.id : undefined })
  const lots = useMemo(() => lotsQuery.data ?? [], [lotsQuery.data])
  const lotOf = (lotId: number) => lots.find((l) => l.lotId === lotId)
  const itemOptions = useMemo(() => [...new Map(lots.map((l) => [l.itemId, { value: l.itemId, label: l.itemName, hint: l.sku }])).values()], [lots])

  const setLine = (lotId: number, patch: Partial<Line> | null) => setLines((old) => {
    if (!patch) return old.filter((l) => l.lotId !== lotId)
    return old.some((l) => l.lotId === lotId) ? old.map((l) => (l.lotId === lotId ? { ...l, ...patch } : l)) : [...old, { lotId, quantity: '', serials: [], ...patch }]
  })
  const chosen = lines.filter((l) => Number(l.quantity) > 0)
  const problem = (l: Line) => {
    const lot = lotOf(l.lotId)
    if (!lot) return lotsQuery.data ? 'No longer in stock' : null
    const availableForEdit = lot.available + (transfer?.dispatchedAt ? transfer.items.find(i => i.lotId === l.lotId)?.quantity ?? 0 : 0)
    if (Number(l.quantity) > availableForEdit) return `Only ${fmtQty(availableForEdit)} available`
    if (!lot.allowsDecimal && Number(l.quantity) % 1 !== 0) return 'Whole numbers only'
    return null
  }
  const needsApproval = kind === 'issue' && !transfer?.dispatchedAt && chosen.some((l) => lotOf(l.lotId)?.requiresApproval)
  const activeLines = needsApproval ? chosen.filter((l) => lotOf(l.lotId)?.requiresApproval).length : 0
  const recipientOk = !project || (recipientId !== null && project.memberIds.includes(recipientId))
  const invalid = chosen.some((l) => problem(l)) || chosen.length === 0 || (kind === 'issue' ? !toStoreId || !issueDate : !from || !recipientId || !recipientOk) || (needsApproval && !approverId)
  const value = chosen.reduce((sum, l) => sum + Number(l.quantity) * (lotOf(l.lotId)?.unitCost ?? 0), 0)

  const save = useAction(() => {
    const body = {
      version, remarks,
      ...(kind === 'issue' ? { issueDate } : {}),
      ...(kind === 'issue' ? { toStoreId, approverId: needsApproval ? approverId : null } : { fromStoreId: from, recipientUserId: receiverType === 'user' ? recipientId : null, recipientDepartmentId: receiverType === 'department' ? recipientId : null }),
      items: chosen.map((l) => ({ lotId: l.lotId, quantity: Number(l.quantity), serialNumbers: l.serials })),
    }
    if (transfer?.dispatchedAt) return api.post(`${k.api}/${transfer.id}/edit-dispatched`, body).then(() => transfer.id)
    return transfer ? api.put(`${k.api}/${transfer.id}`, body).then(() => transfer.id) : api.post<number>(k.api, body)
  }, { success: transfer?.dispatchedAt ? 'Voucher updated' : 'Voucher saved', onDone: (id) => navigate(`${k.route}/${id}`) })

  return (
    <>
      <PageHeader title={transfer ? `Edit ${transfer.voucherNo}` : `New ${k.title.toLowerCase()}`} back={transfer ? `${k.route}/${transfer.id}` : k.route} pinActions
        actions={<>
          <LinkButton variant="outline" to={transfer ? `${k.route}/${transfer.id}` : k.route}>Cancel</LinkButton>
          <Button disabled={invalid} loading={save.isPending} onClick={() => save.mutate(undefined)}>{transfer?.dispatchedAt ? 'Save changes' : 'Save draft'}</Button>
        </>} />
      {transfer?.dispatchedAt && <p className="mb-3 text-sm text-muted">Edit limit: {transfer.editLimit} times · {transfer.remainingEdits} remaining</p>}
      <Card className="mb-5">
        <div className="grid gap-4 md:grid-cols-3">
          {kind === 'issue' ? <>
            <Field label="From"><Input value={stores.find((s) => s.type === 'Main')?.name ?? ''} disabled /></Field>
            <Field group label="To sub-store" required><Picker label="To sub-store" value={toStoreId} onChange={setToStoreId} options={subs.map((s) => ({ value: s.id, label: storeLabel(stores, s), hint: s.code }))} /></Field>
          </> : <>
            <Field group label={forProject ? 'From project' : 'From sub-store'} required hint={mine.length === 0 ? (forProject ? 'No project yet. Create one on the Projects page.' : 'You are not assigned to a sub-store') : undefined}>
              <Picker label={forProject ? 'From project' : 'From sub-store'} value={from} disabled={mine.length === 0} onChange={(v) => { setFromStoreId(v); setLines([]); setItemId(null); setRecipientId(null) }}
                options={mine.map((s) => ({ value: s.id, label: storeLabel(stores, s), hint: s.type === 'Project' ? 'Project' : s.code }))} />
            </Field>
            <Field group label="Receiver" required hint={project ? (project.memberIds.length === 0 ? 'This project has no members yet. Add them on the Projects page.' : 'Project stock goes only to the members of the project.') : undefined}
              error={!recipientOk ? 'Not a member of this project' : undefined}>
              <div className="flex gap-2">
                <Select aria-label="Receiver type" className="w-32 shrink-0 sm:w-36" value={receiverType} disabled={!!project} onChange={(e) => { setRecipientType(e.target.value as 'user'); setRecipientId(null) }}><option value="user">User</option><option value="department">Department</option></Select>
                <div className="min-w-0 flex-1"><Picker label="Receiver" value={recipientId} onChange={setRecipientId}
                  options={receiverType === 'user' ? users.filter((u) => !project || project.memberIds.includes(u.id)).map((u) => ({ value: u.id, label: u.name, hint: u.departmentName ?? undefined })) : departments.map((d) => ({ value: d.id, label: d.name }))} /></div>
              </div>
            </Field>
          </>}
            {kind === 'issue' && <Field label="Issue date" required><Input type="date" value={issueDate} onChange={(e) => setIssueDate(e.target.value)} /></Field>}
            <Field label="Remarks" className={kind === 'issue' ? '' : 'md:col-span-1'}><Textarea rows={1} maxLength={1000} value={remarks} onChange={(e) => setRemarks(e.target.value)} /></Field>
        </div>
      </Card>

      {needsApproval && (
        <Card className="mb-5 border-transit/40 bg-transit-soft/40">
          <div className="grid gap-4 md:grid-cols-[minmax(0,1fr)_minmax(0,1.2fr)] md:items-end">
            <Field group label="Approver for the Active items" required hint={approvers.length === 0 ? 'Nobody is on the approver list yet. Ask the admin to add approvers on the Approval setup page.' : undefined}>
              <Picker label="Approver" placeholder="Choose who approves" value={approverId} onChange={setApproverId}
                options={approvers.filter((a) => a.userId !== user?.id).map((a) => ({ value: a.userId, label: a.name, hint: a.roles ?? undefined }))} />
            </Field>
            <p className="text-[13px] text-ink">At dispatch the Passive and Admin items leave at once. The {activeLines} Active {activeLines === 1 ? 'line waits' : 'lines wait'}, reserved in the main store, until this person approves; then {activeLines === 1 ? 'it leaves' : 'they leave'} on its own.</p>
          </div>
        </Card>
      )}

      <div className="grid items-start gap-5 xl:grid-cols-2">
        <Card title="1. Choose the item and batch">
          {kind === 'distribution' && !from ? <Empty title={forProject ? 'Choose the project first' : 'Choose the sub-store first'} /> : <Loaded query={lotsQuery}>{() => itemOptions.length === 0 ? <Empty title="This store has no stock" /> : <>
            <Picker label="Item" placeholder="Search an item in stock" value={itemId} onChange={setItemId} options={itemOptions} clearable />
            {!itemId && <p className="mt-4 text-muted">Choose an item to see its batches. You decide which batch to give from.</p>}
            <ul className="mt-4 space-y-3">
              {lots.filter((l) => l.itemId === itemId).map((l) => {
                const line = lines.find((x) => x.lotId === l.lotId)
                const prior = transfer?.dispatchedAt ? transfer.items.find(i => i.lotId === l.lotId) : undefined
                const editableLot = prior ? { ...l, available: l.available + prior.quantity, serials: [...new Set([...l.serials, ...prior.serialNumbers])] } : l
                return <LotCard key={l.lotId} lot={editableLot} line={line} onChange={(p) => setLine(l.lotId, p)} />
              })}
            </ul>
          </>}</Loaded>}
        </Card>

        <Card title="2. Voucher lines" flush actions={needsApproval && <Badge tone="transit">{activeLines} Active {activeLines === 1 ? 'line needs' : 'lines need'} approval</Badge>}>
          {lines.length === 0 ? <Empty title="Nothing chosen yet" /> : (
            <ul className="divide-y divide-line">
              {lines.map((l) => {
                const lot = lotOf(l.lotId)
                const old = transfer?.items.find((i) => i.lotId === l.lotId)
                const error = problem(l)
                return (
                  <li key={l.lotId} className="flex items-center gap-3 px-4 py-3 max-sm:flex-wrap max-sm:gap-y-1 sm:px-5">
                    <button type="button" className="min-w-0 flex-1 text-left max-sm:basis-full" onClick={() => setItemId(lot?.itemId ?? null)}>
                      <span className="block font-semibold text-ink">{lot?.itemName ?? old?.itemName}</span>
                      <span className="block truncate text-xs text-muted">{lot?.lotNo ?? old?.lotNo}, ৳ {fmtPrice(lot?.unitCost ?? old?.unitCost ?? 0)}</span>
                      {l.serials.length > 0 && <span className="block text-xs break-words">Serials: {l.serials.join(', ')}</span>}
                      {error && <span className="block text-xs font-semibold text-damaged">{error}</span>}
                    </button>
                    {lot && <CategoryBadge name={lot.categoryName} />}
                    <b className="num ml-auto text-ink">{fmtQty(Number(l.quantity) || 0)} {lot?.unitName ?? old?.unitName}</b>
                    <IconButton label={`Remove ${lot?.itemName ?? 'line'}`} onClick={() => setLine(l.lotId, null)}><Trash2 className="size-4" /></IconButton>
                  </li>
                )
              })}
            </ul>
          )}
          <div className="flex justify-between border-t-2 border-line px-5 py-3 font-bold text-ink"><span>{chosen.length} {chosen.length === 1 ? 'batch' : 'batches'}</span><span>৳ {fmtMoney(value)}</span></div>
        </Card>
      </div>
    </>
  )
}

function LotCard({ lot, line, onChange }: { lot: AvailableLot; line?: Line; onChange: (patch: Partial<Line> | null) => void }) {
  const selected = Number(line?.quantity) > 0
  const toggle = (serial: string) => {
    const serials = line?.serials.includes(serial) ? line.serials.filter((s) => s !== serial) : [...(line?.serials ?? []), serial]
    onChange(serials.length ? { serials, quantity: String(serials.length) } : null)
  }
  return (
    <li className={cn('rounded-xl border p-4', selected ? 'border-brand ring-2 ring-brand/15' : 'border-line')}>
      <div className="flex flex-wrap items-center gap-4">
        <span className="rounded-lg bg-brand-soft px-3 py-2 text-center"><span className="block text-xs text-brand-dark">Price</span><b className="text-brand-dark">৳ {fmtPrice(lot.unitCost)}</b></span>
        <span className="min-w-32 flex-1">
          <span className="block font-semibold break-words text-ink">{lot.lotNo}</span>
          <span className="block text-xs text-muted">Received {fmtDate(lot.receivedDate)}</span>
          {lot.batchNo && <span className="block text-xs">Batch {lot.batchNo}{lot.expiryDate && `, expires ${fmtDate(lot.expiryDate)}`}</span>}
          <span className="block text-xs font-semibold text-good">{fmtQty(lot.available)} {lot.unitName} available</span>
        </span>
        {!lot.isSerialTracked && (
          <div className="flex w-full items-center gap-2 sm:w-auto">
            <Input aria-label={`Quantity from ${lot.lotNo}`} type="number" inputMode="decimal" min={0} max={lot.available} step={lot.allowsDecimal ? 'any' : 1} placeholder="Quantity" className="w-28 text-right"
              value={line?.quantity ?? ''} onChange={(e) => onChange(e.target.value === '' ? null : { quantity: e.target.value })} />
            <span className="text-muted">{lot.unitName}</span>
          </div>
        )}
      </div>
      {lot.isSerialTracked && (
        <fieldset className="mt-3">
          <legend className="mb-1.5 text-xs text-muted">Choose the pieces by serial number</legend>
          <div className="flex max-h-44 flex-wrap gap-1.5 overflow-y-auto">
            {lot.serials.map((s) => (
              <button key={s} type="button" aria-pressed={!!line?.serials.includes(s)} onClick={() => toggle(s)}
                className={cn('rounded-md border px-2 py-1 text-xs font-semibold', line?.serials.includes(s) ? 'border-brand bg-brand text-white' : 'border-line text-ink hover:border-brand')}>{s}</button>
            ))}
          </div>
        </fieldset>
      )}
    </li>
  )
}
