import { useRef, useState, type DragEvent } from 'react'
import { toast } from 'sonner'
import { Eye, FileImage, FileText, Paperclip, Trash2 } from 'lucide-react'
import { IconButton } from '@/components/ui/button'
import { cn } from '@/shared/lib/utils'

export const MAX_FILE_BYTES = 10 * 1024 * 1024
export const MAX_FILES = 10
export const ACCEPT = 'application/pdf,.pdf,image/jpeg,image/png,image/webp,.jpg,.jpeg,.png,.webp'
const allowed = /\.(pdf|jpe?g|png|webp)$/i

export const fileSize = (bytes: number) => (bytes < 1024 * 1024 ? `${Math.max(1, Math.ceil(bytes / 1024))} KB` : `${(bytes / 1024 / 1024).toFixed(1)} MB`)
export const FileIcon = ({ name }: { name: string }) => /\.pdf$/i.test(name)
  ? <FileText className="size-5 shrink-0 text-damaged" /> : <FileImage className="size-5 shrink-0 text-brand" />

/** Keeps the files that can be attached and says why the others cannot. */
export function acceptFiles(chosen: File[], room: number) {
  const ok: File[] = []
  for (const f of chosen) {
    if (!allowed.test(f.name)) toast.error(`${f.name}: only PDF, JPG, PNG and WebP files can be attached.`)
    else if (f.size > MAX_FILE_BYTES) toast.error(`${f.name} is larger than 10 MB.`)
    else if (ok.length >= room) { toast.error(`At most ${MAX_FILES} files can be attached.`); break }
    else ok.push(f)
  }
  return ok
}

/** Drop area and button for choosing several files at once. */
export function FileDrop({ onFiles, disabled, compact }: { onFiles: (files: File[]) => void; disabled?: boolean; compact?: boolean }) {
  const input = useRef<HTMLInputElement>(null)
  const [over, setOver] = useState(false)
  const drop = (e: DragEvent) => { e.preventDefault(); setOver(false); if (!disabled) onFiles([...e.dataTransfer.files]) }
  return (
    <div onDragOver={(e) => { e.preventDefault(); setOver(true) }} onDragLeave={() => setOver(false)} onDrop={drop}
      className={cn('rounded-xl border-2 border-dashed text-center', over ? 'border-brand bg-brand-soft' : 'border-line', disabled && 'opacity-50', compact ? 'px-4 py-4' : 'px-4 py-7')}>
      <input ref={input} type="file" multiple accept={ACCEPT} className="hidden" aria-label="Attach files"
        onChange={(e) => { const files = [...(e.target.files ?? [])]; e.target.value = ''; onFiles(files) }} />
      <Paperclip className="mx-auto mb-2 size-6 text-muted" />
      <p className="text-ink"><button type="button" disabled={disabled} onClick={() => input.current?.click()} className="font-semibold text-brand hover:underline disabled:no-underline">Choose files</button> or drop them here</p>
      <p className="mt-1 text-xs text-muted">Invoice, challan or photo. PDF, JPG, PNG or WebP, up to 10 MB each, {MAX_FILES} files at most.</p>
    </div>
  )
}

/** Files chosen in the form, uploaded after the purchase is saved. */
export function PendingFiles({ files, onView, onRemove }: { files: File[]; onView: (file: File) => void; onRemove: (index: number) => void }) {
  if (files.length === 0) return null
  return (
    <ul className="mt-3 space-y-2">
      {files.map((f, i) => (
        <li key={`${f.name}${f.size}${i}`} className="flex items-center gap-3 rounded-lg border border-line px-3 py-2">
          <FileIcon name={f.name} />
          <span className="min-w-0 flex-1"><button type="button" className="block max-w-full truncate text-left font-medium text-ink hover:text-brand hover:underline" onClick={() => onView(f)}>{f.name}</button><span className="text-xs text-muted">{fileSize(f.size)}, attached when you save</span></span>
          <IconButton label={`View ${f.name}`} onClick={() => onView(f)}><Eye className="size-4" /></IconButton>
          <IconButton label={`Remove ${f.name}`} onClick={() => onRemove(i)}><Trash2 className="size-4" /></IconButton>
        </li>
      ))}
    </ul>
  )
}
