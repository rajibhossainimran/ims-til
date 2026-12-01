import { useState, type ReactNode } from 'react'
import * as Radix from '@radix-ui/react-dialog'
import { X } from 'lucide-react'
import { cn } from '@/shared/lib/utils'
import { Button, IconButton } from './button'
import { Field, Textarea } from './form'

export function Dialog({ open, onClose, title, description, children, footer, wide, side, dismissable }: {
  open: boolean; onClose: () => void; title: string; description?: string
  children: ReactNode; footer?: ReactNode; wide?: boolean; side?: boolean
  /** Nothing to lose: a click outside closes it. */
  dismissable?: boolean
}) {
  return (
    <Radix.Root open={open} onOpenChange={(next) => !next && onClose()}>
      <Radix.Portal>
        <Radix.Overlay className="no-print fixed inset-0 z-40 bg-ink/50" />
        <Radix.Content aria-describedby={undefined}
          // Dropdown menus live outside the dialog, and a stray click must not throw away a filled form.
          onInteractOutside={(e) => { if (!(side || dismissable) || (e.target as Element).closest('.pick__menu')) e.preventDefault() }}
          onEscapeKeyDown={(e) => { if (document.querySelector('.pick__menu')) e.preventDefault() }}
          className={cn('pop fixed z-50 flex flex-col bg-white shadow-2xl focus:outline-none',
            side ? 'inset-y-0 right-0 w-full max-w-2xl'
              : 'inset-x-0 bottom-0 max-h-[92dvh] w-full rounded-t-2xl sm:inset-x-auto sm:top-1/2 sm:bottom-auto sm:left-1/2 sm:w-[calc(100%-24px)] sm:-translate-x-1/2 sm:-translate-y-1/2 sm:rounded-2xl',
            !side && (wide ? 'sm:max-w-3xl' : 'sm:max-w-lg'))}>
          <div className="flex items-start justify-between gap-4 border-b border-line px-4 py-4 sm:px-5">
            <div className="min-w-0 break-words">
              <Radix.Title className="text-lg font-bold text-ink">{title}</Radix.Title>
              {description && <p className="mt-0.5 text-[13px] text-muted">{description}</p>}
            </div>
            <Radix.Close asChild><IconButton label="Close"><X className="size-4" /></IconButton></Radix.Close>
          </div>
          <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain px-4 py-5 sm:px-5">{children}</div>
          {footer && <div className="flex justify-end gap-2 border-t border-line px-4 py-3 pb-[calc(12px+env(safe-area-inset-bottom))] max-sm:*:flex-1 sm:px-5">{footer}</div>}
        </Radix.Content>
      </Radix.Portal>
    </Radix.Root>
  )
}

/** Asks before an action; with remarks it also collects the reason. */
export function ConfirmDialog({ open, onClose, onConfirm, title, message, confirmLabel = 'Confirm', danger, remarks, loading }: {
  open: boolean; onClose: () => void; onConfirm: (remarks: string) => void
  title: string; message: ReactNode; confirmLabel?: string; danger?: boolean
  remarks?: 'optional' | 'required'; loading?: boolean
}) {
  const [text, setText] = useState('')
  const close = () => { setText(''); onClose() }
  return (
    <Dialog open={open} onClose={close} title={title}
      footer={<>
        <Button variant="outline" onClick={close}>Cancel</Button>
        <Button variant={danger ? 'danger' : 'primary'} loading={loading} disabled={remarks === 'required' && !text.trim()}
          onClick={() => onConfirm(text.trim())}>{confirmLabel}</Button>
      </>}>
      <div className="space-y-4">
        <div className="text-body">{message}</div>
        {remarks && (
          <Field label="Remarks" required={remarks === 'required'}>
            <Textarea value={text} maxLength={1000} onChange={(e) => setText(e.target.value)} />
          </Field>
        )}
      </div>
    </Dialog>
  )
}
