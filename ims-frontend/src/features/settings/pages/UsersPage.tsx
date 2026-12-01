import { useState } from 'react'
import { Controller, useForm } from 'react-hook-form'
import { KeyRound, Pencil, Plus } from 'lucide-react'
import { PhotoEditor, ZoomAvatar } from '@/components/common/UserPhoto'
import { Button, IconButton } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Badge, Card, Empty, Loaded, PageHeader, Pagination, Table } from '@/components/ui/display'
import { Checkbox, Field, Input, MultiPicker, SearchInput, Select } from '@/components/ui/form'
import { useAction, useDebounced, useGet, useLookups } from '@/hooks/useApi'
import { usePermissions } from '@/hooks/usePermissions'
import { api } from '@/shared/api/client'
import { cn, fmtAgo, fmtDateTime, humanize } from '@/shared/lib/utils'
import type { Named, Paged } from '@/shared/types'

interface User {
  id: number; username: string; fullName: string | null; email: string | null; mobile: string | null; photo: string | null; isActive: boolean
  departmentId: number | null; departmentName: string | null; lastLoginAt: string | null; lastSeenAt: string | null; isOnline: boolean; roles: Named[]; stores: Named[]
}

const REFRESH = 30_000

function OnlineStatus({ user }: { user: User }) {
  return (
    <span className="flex items-center gap-2 whitespace-nowrap">
      <span aria-hidden="true" className={cn('size-2.5 shrink-0 rounded-full', user.isOnline ? 'bg-good' : 'border-2 border-muted/50')} />
      <span>
        <span className={cn('block font-semibold', user.isOnline ? 'text-good' : 'text-muted')}>{user.isOnline ? 'Online now' : 'Offline'}</span>
        {!user.isOnline && user.lastSeenAt && <span className="block text-xs text-muted">Last seen {fmtAgo(user.lastSeenAt)}</span>}
      </span>
    </span>
  )
}

export function UsersPage() {
  const { can } = usePermissions()
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [onlineOnly, setOnlineOnly] = useState(false)
  const query = useGet<Paged<User>>('/users', { search: useDebounced(search), onlineOnly: onlineOnly || null, pageNumber: page }, REFRESH)
  const online = useGet<Paged<User>>('/users', { onlineOnly: true, pageSize: 1 }, REFRESH).data?.totalCount
  const [editing, setEditing] = useState<User | 'new' | null>(null)
  const [resetting, setResetting] = useState<User | null>(null)

  return (
    <>
      <PageHeader title="Users" description="A user's roles decide what they can do, and the assigned stores decide where."
        actions={can('USER_MANAGEMENT', 'CREATE') && <Button icon={<Plus className="size-4" />} onClick={() => setEditing('new')}>New user</Button>} />
      <Card flush title={<SearchInput value={search} onChange={(v) => { setSearch(v); setPage(1) }} />}
        actions={
          <button type="button" aria-pressed={onlineOnly} onClick={() => { setOnlineOnly(!onlineOnly); setPage(1) }}
            className={cn('flex h-10 items-center gap-2 rounded-full border px-4 font-semibold', onlineOnly ? 'border-good bg-good-soft text-good' : 'border-line bg-white text-ink hover:border-good')}>
            <span aria-hidden="true" className="size-2.5 rounded-full bg-good" />Online now{online !== undefined && <span className="num">{online}</span>}
          </button>
        }>
        <Loaded query={query}>{(data) => <>
          <Table rows={data.items} rowKey={(r) => r.id} empty={<Empty title={onlineOnly ? 'No user is online' : 'No users found'} />} columns={[
            { header: 'User', cell: (r) => <div className="flex items-center gap-3"><ZoomAvatar user={r} /><div className="min-w-0"><span className="font-semibold text-ink">{r.fullName ?? r.username}</span><span className="block text-xs text-muted">{r.username}{r.email && `, ${r.email}`}</span></div></div> },
            { header: 'Online status', cell: (r) => <OnlineStatus user={r} /> },
            { header: 'Department', cell: (r) => r.departmentName ?? '-' },
            { header: 'Roles', cell: (r) => <div className="flex flex-wrap gap-1">{r.roles.map((x) => <Badge key={x.id} tone="brand">{humanize(x.name)}</Badge>)}</div> },
            { header: 'Stores', cell: (r) => r.stores.map((s) => s.name).join(', ') || '-' },
            { header: 'Last sign in', cell: (r) => fmtDateTime(r.lastLoginAt) },
            { header: 'Account', cell: (r) => <Badge tone={r.isActive ? 'neutral' : 'damaged'}>{r.isActive ? 'Enabled' : 'Disabled'}</Badge> },
            { header: '', className: 'w-px whitespace-nowrap', cell: (r) => can('USER_MANAGEMENT', 'UPDATE') && <>
              <IconButton label={`Edit ${r.username}`} onClick={() => setEditing(r)}><Pencil className="size-4" /></IconButton>
              <IconButton label={`Reset password of ${r.username}`} onClick={() => setResetting(r)}><KeyRound className="size-4" /></IconButton>
            </> },
          ]} />
          <Pagination page={page} totalPages={data.totalPages} totalCount={data.totalCount} onPage={setPage} />
        </>}</Loaded>
      </Card>
      {editing && <UserDialog user={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
      {resetting && <ResetDialog user={resetting} onClose={() => setResetting(null)} />}
    </>
  )
}

interface UserForm {
  username: string; password: string; fullName: string; email: string; mobile: string; departmentId: string
  roleIds: number[]; storeIds: number[]; isActive: boolean
}

function UserDialog({ user, onClose }: { user: User | null; onClose: () => void }) {
  const { roles, stores, departments } = useLookups()
  const [photo, setPhoto] = useState(user?.photo ?? null)
  const { register, control, handleSubmit, formState: { errors } } = useForm<UserForm>({
    defaultValues: {
      username: user?.username ?? '', password: '', fullName: user?.fullName ?? '', email: user?.email ?? '', mobile: user?.mobile ?? '',
      departmentId: user?.departmentId ? String(user.departmentId) : '', roleIds: user?.roles.map((r) => r.id) ?? [],
      storeIds: user?.stores.map((s) => s.id) ?? [], isActive: user?.isActive ?? true,
    },
  })
  const save = useAction((v: UserForm) => {
    const body = { ...v, departmentId: v.departmentId ? Number(v.departmentId) : null, email: v.email || null }
    return user ? api.put(`/users/${user.id}`, body) : api.post('/users', body)
  }, { success: 'User saved', onDone: onClose })
  const options = (list: Named[], own: Named[] = []) =>
    [...list, ...own.filter((o) => !list.some((x) => x.id === o.id))].map((x) => ({ value: x.id, label: x.name }))

  return (
    <Dialog open onClose={onClose} wide title={user ? `Edit ${user.username}` : 'New user'}
      footer={<><Button variant="outline" onClick={onClose}>Cancel</Button><Button type="submit" form="user-form" loading={save.isPending}>Save</Button></>}>
      {user
        ? <div className="mb-5 border-b border-line pb-5"><PhotoEditor user={{ ...user, photo }} onChange={setPhoto} /></div>
        : <p className="mb-4 text-[13px] text-muted">A photo can be added with Edit after the user is saved.</p>}
      <form id="user-form" className="grid gap-4 sm:grid-cols-2" autoComplete="off" onSubmit={handleSubmit((v) => save.mutate(v))}>
        {!user && <>
          <Field label="Username" required error={errors.username?.message}>
            <Input autoComplete="off" {...register('username', { pattern: { value: /^[A-Za-z0-9._-]{3,100}$/, message: '3 or more letters, digits, dots, dashes' }, required: 'Username is required' })} />
          </Field>
          <Field label="Password" required hint="At least 8 characters" error={errors.password?.message}>
            <Input type="password" autoComplete="new-password" maxLength={72} {...register('password', { required: 'Password is required', minLength: { value: 8, message: 'At least 8 characters' } })} />
          </Field>
        </>}
        <Field label="Full name" required error={errors.fullName?.message}><Input maxLength={200} {...register('fullName', { required: 'Full name is required' })} /></Field>
        <Field label="Department"><Select {...register('departmentId')}><option value="">None</option>{options(departments, user?.departmentId ? [{ id: user.departmentId, name: user.departmentName ?? '' }] : []).map((d) => <option key={d.value} value={d.value}>{d.label}</option>)}</Select></Field>
        <Field label="Email"><Input type="email" maxLength={200} {...register('email')} /></Field>
        <Field label="Mobile"><Input maxLength={30} {...register('mobile')} /></Field>
        <Field group label="Roles" className="sm:col-span-2">
          <Controller control={control} name="roleIds" render={({ field }) => <MultiPicker label="Roles" options={options(roles)} value={field.value} onChange={field.onChange} />} />
        </Field>
        <Field group label="Stores" className="sm:col-span-2" hint="Sub-stores where this user issues, receives and sees stock">
          <Controller control={control} name="storeIds" render={({ field }) => <MultiPicker label="Stores" options={options(stores, user?.stores)} value={field.value} onChange={field.onChange} />} />
        </Field>
        {user && <div className="sm:col-span-2"><Checkbox label="Account enabled" hint="A disabled user is signed out of all actions at once." {...register('isActive')} /></div>}
      </form>
    </Dialog>
  )
}

function ResetDialog({ user, onClose }: { user: User; onClose: () => void }) {
  const { register, handleSubmit, formState: { errors } } = useForm<{ newPassword: string }>()
  const reset = useAction((v: { newPassword: string }) => api.post(`/users/${user.id}/reset-password`, v), { success: 'Password reset', onDone: onClose })
  return (
    <Dialog open onClose={onClose} title={`Reset password of ${user.username}`}
      footer={<><Button variant="outline" onClick={onClose}>Cancel</Button><Button type="submit" form="reset-form" loading={reset.isPending}>Reset</Button></>}>
      <form id="reset-form" onSubmit={handleSubmit((v) => reset.mutate(v))}>
        <Field label="New password" required hint="At least 8 characters. Give it to the user in person." error={errors.newPassword?.message}>
          <Input type="password" autoComplete="new-password" maxLength={72} {...register('newPassword', { required: 'Required', minLength: { value: 8, message: 'At least 8 characters' } })} />
        </Field>
      </form>
    </Dialog>
  )
}
