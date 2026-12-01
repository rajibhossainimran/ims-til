import { useRef, useState, type ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Camera, Trash2 } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { ConfirmDialog, Dialog } from '@/components/ui/dialog'
import { useAuthStore } from '@/features/auth/store/auth.store'
import { useAction } from '@/hooks/useApi'
import { api, apiClient } from '@/shared/api/client'
import { fitPhoto, toDataUrl } from '@/shared/lib/photo'
import { cn } from '@/shared/lib/utils'

export interface PhotoUser { id: number; username: string; fullName: string | null; photo: string | null }

export const displayName = (user: PhotoUser) => user.fullName || user.username

/** The photo needs the session token, so it cannot be a plain image address. A new upload has a new name. */
function usePhoto(user: PhotoUser) {
  return useQuery({
    queryKey: ['user-photo', user.id, user.photo],
    queryFn: async () => toDataUrl((await apiClient.get<Blob>(`/users/${user.id}/photo`, { responseType: 'blob' })).data),
    enabled: !!user.photo,
    staleTime: 'static',
    retry: false,
  }).data
}

const initials = (name: string) => {
  const words = name.trim().split(/\s+/)
  return (words.length > 1 ? [...words[0]][0] + [...words[words.length - 1]][0] : [...words[0]].slice(0, 2).join('')).toUpperCase()
}

const sizes = { sm: 'size-9 text-[13px]', md: 'size-12 text-base', lg: 'size-28 text-4xl' }

/** The user's photo, or the initials when there is none. */
export function Avatar({ user, size = 'sm', className }: { user: PhotoUser; size?: keyof typeof sizes; className?: string }) {
  const src = usePhoto(user)
  const shape = cn('shrink-0 rounded-full', sizes[size], className)
  return src
    ? <img src={src} alt="" className={cn(shape, 'bg-canvas object-cover object-[50%_25%]')} />
    : <span aria-hidden="true" className={cn(shape, 'flex items-center justify-center bg-brand font-bold text-white')}>{initials(displayName(user))}</span>
}

export function PhotoDialog({ user, open, onClose }: { user: PhotoUser; open: boolean; onClose: () => void }) {
  const src = usePhoto(user)
  return (
    <Dialog open={open} onClose={onClose} title={displayName(user)} dismissable>
      {src && <img src={src} alt={`Photo of ${displayName(user)}`} className="mx-auto max-h-[min(420px,65vh)] max-w-full rounded-xl object-contain" />}
    </Dialog>
  )
}

/** An avatar that opens the photo in a medium size. Without a photo it is not clickable. */
export function ZoomAvatar({ user, size, className }: { user: PhotoUser; size?: keyof typeof sizes; className?: string }) {
  const [open, setOpen] = useState(false)
  const src = usePhoto(user)
  if (!src) return <Avatar user={user} size={size} className={className} />
  return (
    <>
      <button type="button" aria-label={`View photo of ${displayName(user)}`} title="View photo" onClick={() => setOpen(true)} className="shrink-0 cursor-zoom-in rounded-full hover:brightness-90">
        <Avatar user={user} size={size} className={className} />
      </button>
      <PhotoDialog user={user} open={open} onClose={() => setOpen(false)} />
    </>
  )
}

/** Photo with upload and remove. Saves at once. */
export function PhotoEditor({ user, onChange, children }: { user: PhotoUser; onChange?: (photo: string | null) => void; children?: ReactNode }) {
  const input = useRef<HTMLInputElement>(null)
  const [removing, setRemoving] = useState(false)
  const me = useAuthStore((s) => s.user?.id)
  const reload = useAuthStore((s) => s.load)
  const changed = async (photo: string | null) => {
    onChange?.(photo)
    if (me === user.id) await reload().catch(() => undefined) // the header shows the photo too
    return photo
  }

  const upload = useAction(async (file: File) => {
    const form = new FormData()
    form.append('file', await fitPhoto(file), 'photo.jpg')
    return changed(await api.post<string>(`/users/${user.id}/photo`, form))
  }, { success: 'Photo saved' })
  const remove = useAction(async () => {
    await api.delete(`/users/${user.id}/photo`)
    return changed(null)
  }, { success: 'Photo removed', onDone: () => setRemoving(false) })

  return (
    <div className="flex flex-wrap items-center gap-5">
      <ZoomAvatar user={user} size="lg" className="ring-4 ring-brand-soft" />
      <div className="min-w-0 space-y-3">
        {children}
        <div className="flex flex-wrap gap-2">
          <input ref={input} type="file" accept="image/jpeg,image/png,image/webp" className="hidden" aria-label="Photo"
            onChange={(e) => { const file = e.target.files?.[0]; e.target.value = ''; if (file) upload.mutate(file) }} />
          <Button variant="outline" size="sm" icon={<Camera className="size-4" />} loading={upload.isPending} onClick={() => input.current?.click()}>
            {user.photo ? 'Change photo' : 'Upload photo'}
          </Button>
          {user.photo && <Button variant="danger" size="sm" icon={<Trash2 className="size-4" />} disabled={upload.isPending} onClick={() => setRemoving(true)}>Remove</Button>}
        </div>
        <p className="text-xs text-muted">JPG, PNG or WebP.{user.photo && ' Click the photo to view it.'}</p>
      </div>
      <ConfirmDialog open={removing} onClose={() => setRemoving(false)} title="Remove photo" message="The initials will be shown instead." confirmLabel="Remove" danger
        loading={remove.isPending} onConfirm={() => remove.mutate(undefined)} />
    </div>
  )
}
