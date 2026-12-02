import { useState } from 'react'
import { Check, CornerUpLeft, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/dialog'
import { Badge, Card, Loaded, type Tone } from '@/components/ui/display'
import { useAction, useGet } from '@/hooks/useApi'
import { api } from '@/shared/api/client'
import { cn, fmtDateTime } from '@/shared/lib/utils'
import type { ApprovalAction, ApprovalHistory, ApprovalStep } from '@/shared/types'

const actionTone: Record<ApprovalAction, Tone> = { Submitted: 'brand', Approved: 'good', Returned: 'short', Rejected: 'damaged' }

export function ApprovalSteps({ steps }: { steps: ApprovalStep[] }) {
  if (steps.length === 0) return null
  const closed = steps.some((s) => s.action === 'Rejected' || s.action === 'Returned')
  const current = closed ? undefined : steps.find((s) => s.action === null)
  return (
    <ol className="flex flex-wrap items-center gap-2">
      {steps.map((s, i) => (
        <li key={s.stepNumber} className="flex items-center gap-2">
          {i > 0 && <span className="h-px w-5 bg-line" />}
          <span className={cn('flex items-center gap-2 rounded-full border px-3 py-1.5 text-[13px] font-semibold',
            s.action === 'Approved' ? 'border-good/30 bg-good-soft text-good'
              : s.action ? 'border-damaged/30 bg-damaged-soft text-damaged'
              : s === current ? 'border-transit/40 bg-transit-soft text-transit' : 'border-line text-muted')}>
            {s.action === 'Approved' ? <Check className="size-3.5" /> : <span>{s.stepNumber}.</span>}
            {s.roleName}{s === current && ' (waiting)'}{s.action && s.action !== 'Approved' && ` (${s.action.toLowerCase()})`}
          </span>
        </li>
      ))}
    </ol>
  )
}

/** Approve, return and reject. Shown only when the document is in this user's pending list. */
export function DecisionBar({ baseUrl, id, version, onDone }: { baseUrl: string; id: number; version: number; onDone?: () => void }) {
  const pending = useGet<{ id: number }[]>(`${baseUrl}/pending-approval`)
  const [action, setAction] = useState<'approve' | 'return' | 'reject' | null>(null)
  const decide = useAction(
    (remarks: string) => api.post(`${baseUrl}/${id}/${action}`, { version, remarks }),
    { success: 'Decision saved', onDone: () => { setAction(null); onDone?.() } },
  )
  if (!pending.data?.some((p) => p.id === id)) return null
  return (
    <>
      <Button variant="success" icon={<Check className="size-4" />} onClick={() => setAction('approve')}>Approve</Button>
      <Button variant="outline" icon={<CornerUpLeft className="size-4" />} onClick={() => setAction('return')}>Return</Button>
      <Button variant="danger" icon={<X className="size-4" />} onClick={() => setAction('reject')}>Reject</Button>
      <ConfirmDialog open={action !== null} onClose={() => setAction(null)} onConfirm={decide.mutate} loading={decide.isPending}
        danger={action === 'reject'} remarks={action === 'approve' ? 'optional' : 'required'}
        title={action === 'approve' ? 'Approve document' : action === 'return' ? 'Return for correction' : 'Reject document'}
        message={action === 'approve' ? 'It moves to the next step, or is approved if this is the last one.'
          : action === 'return' ? 'It can be edited and submitted again.' : 'A rejected document cannot be used again.'}
        confirmLabel={action === 'approve' ? 'Approve' : action === 'return' ? 'Return' : 'Reject'} />
    </>
  )
}

export function HistoryCard({ url }: { url: string }) {
  const query = useGet<ApprovalHistory[]>(url)
  return (
    <Card title="Approval history" className="no-print">
      <Loaded query={query}>{(rows) => rows.length === 0 ? <p className="text-muted">Not submitted yet.</p> : (
        <ol className="space-y-4 border-l-2 border-line pl-4">
          {rows.map((h, i) => (
            <li key={i}>
              <div className="flex flex-wrap items-center gap-2">
                <Badge tone={actionTone[h.action]}>{h.action}</Badge>
                <span className="font-semibold text-ink">{h.userName}</span>
                {h.roleName && <span className="text-muted">{h.roleName}, step {h.stepNumber}</span>}
              </div>
              <p className="mt-0.5 text-xs text-muted">{fmtDateTime(h.actedAt)}{h.round > 1 && `, submission ${h.round}`}</p>
              {h.remarks && <p className="mt-1">{h.remarks}</p>}
            </li>
          ))}
        </ol>
      )}</Loaded>
    </Card>
  )
}
