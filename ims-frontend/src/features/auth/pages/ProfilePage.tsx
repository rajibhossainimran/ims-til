import { useForm } from 'react-hook-form'
import { PhotoEditor, displayName } from '@/components/common/UserPhoto'
import { Button } from '@/components/ui/button'
import { Card, Facts, PageHeader } from '@/components/ui/display'
import { Field, Input } from '@/components/ui/form'
import { useAction, useLookups } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { humanize } from '@/shared/lib/utils'

interface PasswordForm { currentPassword: string; newPassword: string; confirm: string }

export function ProfilePage() {
  const { user } = usePermissions()
  const { stores } = useLookups()
  const { register, handleSubmit, reset, watch, formState: { errors } } = useForm<PasswordForm>()
  const change = useAction(({ currentPassword, newPassword }: PasswordForm) => api.post('/auth/change-password', { currentPassword, newPassword }),
    { success: 'Password changed', onDone: () => reset() })

  return (
    <>
      <PageHeader title="My profile" />
      <div className="grid gap-5 lg:grid-cols-[2fr_1fr]">
        <Card title="Account">
          {user && (
            <div className="mb-6 border-b border-line pb-6">
              <PhotoEditor user={user}>
                <div>
                  <p className="text-xl font-bold text-ink">{displayName(user)}</p>
                  <p className="text-muted">{user.roles.map(humanize).join(', ') || 'No role'}</p>
                </div>
              </PhotoEditor>
            </div>
          )}
          <Facts items={[
            ['Name', user?.fullName], ['Username', user?.username], ['Email', user?.email],
            ['Roles', user?.roles.map(humanize).join(', ')],
            ['Stores', stores.filter((s) => user?.storeIds.includes(s.id)).map((s) => s.name).join(', ')],
          ]} />
        </Card>
        <Card title="Change password">
          <form className="space-y-4" onSubmit={handleSubmit((v) => change.mutate(v))}>
            <Field label="Current password" required error={errors.currentPassword?.message}>
              <Input type="password" autoComplete="current-password" maxLength={72} {...register('currentPassword', { required: 'Required' })} />
            </Field>
            <Field label="New password" required hint="At least 8 characters" error={errors.newPassword?.message}>
              <Input type="password" autoComplete="new-password" maxLength={72} {...register('newPassword', { required: 'Required', minLength: { value: 8, message: 'At least 8 characters' } })} />
            </Field>
            <Field label="Repeat new password" required error={errors.confirm?.message}>
              <Input type="password" autoComplete="new-password" maxLength={72} {...register('confirm', { validate: (v) => v === watch('newPassword') || 'Passwords do not match' })} />
            </Field>
            <Button type="submit" loading={change.isPending}>Change password</Button>
          </form>
        </Card>
      </div>
    </>
  )
}
