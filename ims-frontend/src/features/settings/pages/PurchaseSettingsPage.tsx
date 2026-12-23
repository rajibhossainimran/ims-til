import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Card, Loaded, PageHeader } from '@/components/ui/display'
import { Field, Input } from '@/components/ui/form'
import { useAction, useGet } from '@/hooks/useApi'
import { api } from '@/shared/api/client'

export function PurchaseSettingsPage() {
  const query = useGet<{ editLimit: number }>('/settings/purchases/edit-limit')
  return <Loaded query={query}>{(setting) => <><PurchaseEditLimit initial={setting.editLimit} /><TransferEditLimit /></>}</Loaded>
}

function PurchaseEditLimit({ initial }: { initial: number }) {
  const [value, setValue] = useState(String(initial))
  const save = useAction(() => api.put('/settings/purchases/edit-limit', { editLimit: Number(value) }), { success: 'Purchase edit limit saved' })
  const valid = /^\d+$/.test(value) && Number(value) >= 0 && Number(value) <= 100
  return (
    <>
      <PageHeader title="Purchase settings" />
      <Card title="Purchase edit limit">
        <div className="max-w-md space-y-4">
          <Field label="Maximum edits per purchase" hint="0 disables purchase editing. Maximum: 100." required>
            <Input type="number" min={0} max={100} value={value} onChange={(e) => setValue(e.target.value)} />
          </Field>
          <Button loading={save.isPending} disabled={!valid} onClick={() => save.mutate(undefined)}>Save</Button>
        </div>
      </Card>
    </>
  )
}

function TransferEditLimit() {
  const query = useGet<{ editLimit: number }>('/settings/transfers/edit-limit')
  return <Loaded query={query}>{(setting) => <TransferLimitForm initial={setting.editLimit} />}</Loaded>
}

function TransferLimitForm({ initial }: { initial: number }) {
  const [value, setValue] = useState(String(initial))
  const save = useAction(() => api.put('/settings/transfers/edit-limit', { editLimit: Number(value) }), { success: 'Transfer edit limit saved' })
  const valid = /^\d+$/.test(value) && Number(value) >= 0 && Number(value) <= 100
  return <Card title="Stock transfer edit limit" className="mt-5">
    <div className="max-w-md space-y-4">
      <Field label="Maximum edits per dispatched voucher" hint="Applies to the dispatcher and super admins until the voucher is fully received. 0 disables editing. Maximum: 100." required>
        <Input type="number" min={0} max={100} value={value} onChange={(e) => setValue(e.target.value)} />
      </Field>
      <Button loading={save.isPending} disabled={!valid} onClick={() => save.mutate(undefined)}>Save</Button>
    </div>
  </Card>
}
