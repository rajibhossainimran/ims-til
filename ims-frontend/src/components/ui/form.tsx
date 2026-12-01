import { useId, type InputHTMLAttributes, type ReactNode, type Ref, type SelectHTMLAttributes, type TextareaHTMLAttributes } from 'react'
import ReactSelect from 'react-select'
import { Search } from 'lucide-react'
import { cn } from '@/shared/lib/utils'

const control =
  'w-full rounded-lg border border-line bg-white px-3 text-ink placeholder:text-muted/60 focus:border-brand focus:outline-none focus:ring-2 focus:ring-brand/20 disabled:bg-canvas disabled:text-muted'

/** Use group when the content is not a single native control; a label would steal its clicks. */
export function Field({ label, error, hint, required, children, className, group }:
  { label: string; error?: string; hint?: string; required?: boolean; children: ReactNode; className?: string; group?: boolean }) {
  const Tag = group ? 'div' : 'label'
  return (
    <Tag className={cn('block', className)}>
      <span className="mb-1.5 block text-[13px] font-semibold text-ink">
        {label}{required && <span className="text-damaged"> *</span>}
      </span>
      {children}
      {hint && !error && <span className="mt-1 block text-xs text-muted">{hint}</span>}
      {error && <span role="alert" className="mt-1 block text-xs font-medium text-damaged">{error}</span>}
    </Tag>
  )
}

export function Input({ className, ...props }: InputHTMLAttributes<HTMLInputElement> & { ref?: Ref<HTMLInputElement> }) {
  return <input className={cn(control, 'h-10 pointer-coarse:h-11', className)} {...props} />
}

export function Textarea({ className, ...props }: TextareaHTMLAttributes<HTMLTextAreaElement> & { ref?: Ref<HTMLTextAreaElement> }) {
  return <textarea rows={3} className={cn(control, 'py-2', className)} {...props} />
}

export function Select({ className, children, ...props }: SelectHTMLAttributes<HTMLSelectElement> & { ref?: Ref<HTMLSelectElement> }) {
  return <select className={cn(control, 'h-10 pr-8 pointer-coarse:h-11', className)} {...props}>{children}</select>
}

export function Checkbox({ label, hint, ...props }: InputHTMLAttributes<HTMLInputElement> & { label: string; hint?: string; ref?: Ref<HTMLInputElement> }) {
  return (
    <label className="flex cursor-pointer items-start gap-2.5">
      <input type="checkbox" className="mt-0.5 size-4 shrink-0 accent-brand" {...props} />
      <span>
        <span className="font-medium text-ink">{label}</span>
        {hint && <span className="block text-xs text-muted">{hint}</span>}
      </span>
    </label>
  )
}

export function SearchInput({ value, onChange, placeholder = 'Search' }: { value: string; onChange: (value: string) => void; placeholder?: string }) {
  return (
    <div className="filter-wide relative w-full sm:w-64">
      <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted" />
      <Input type="search" aria-label={placeholder} value={value} onChange={(e) => onChange(e.target.value)} placeholder={placeholder} className="pl-9 font-normal" />
    </div>
  )
}

export interface Option {
  value: number
  label: string
  hint?: string
}

interface PickerProps {
  options: Option[]
  placeholder?: string
  disabled?: boolean
  label?: string
}

const pickerProps = {
  classNamePrefix: 'pick',
  menuPortalTarget: document.body,
  styles: {
    control: (base: object, state: { isFocused: boolean }) => ({
      ...base, minHeight: 40, borderRadius: 8, boxShadow: state.isFocused ? '0 0 0 2px rgb(15 111 184 / .2)' : 'none',
      borderColor: state.isFocused ? 'var(--color-brand)' : 'var(--color-line)',
    }),
    // Dialogs block pointer events outside themselves; the menu lives in a portal.
    menuPortal: (base: object) => ({ ...base, zIndex: 100, pointerEvents: 'auto' as const }),
    option: (base: object, state: { isSelected: boolean; isFocused: boolean }) => ({
      ...base, backgroundColor: state.isSelected ? 'var(--color-brand)' : state.isFocused ? 'var(--color-brand-soft)' : 'white',
      color: state.isSelected ? 'white' : 'var(--color-ink)',
    }),
  },
  formatOptionLabel: (o: Option) => (
    <span className="flex items-baseline justify-between gap-3">
      <span>{o.label}</span>{o.hint && <span className="text-xs opacity-65">{o.hint}</span>}
    </span>
  ),
  getOptionValue: (o: Option) => String(o.value),
  filterOption: (o: { data: Option }, input: string) => `${o.data.label} ${o.data.hint ?? ''}`.toLowerCase().includes(input.toLowerCase()),
}

export function Picker({ value, onChange, options, placeholder = 'Select', disabled, label, clearable }:
  PickerProps & { value: number | null; onChange: (value: number | null) => void; clearable?: boolean }) {
  const id = useId()
  return (
    <ReactSelect<Option> {...pickerProps} inputId={id} aria-label={label ?? placeholder} options={options} isDisabled={disabled} isClearable={clearable}
      placeholder={placeholder} value={options.find((o) => o.value === value) ?? null} onChange={(o) => onChange(o?.value ?? null)} />
  )
}

export function MultiPicker({ value, onChange, options, placeholder = 'Select', disabled, label }:
  PickerProps & { value: number[]; onChange: (value: number[]) => void }) {
  const id = useId()
  return (
    <ReactSelect<Option, true> {...pickerProps} inputId={id} aria-label={label ?? placeholder} isMulti closeMenuOnSelect={false} options={options} isDisabled={disabled}
      placeholder={placeholder} value={options.filter((o) => value.includes(o.value))} onChange={(list) => onChange(list.map((o) => o.value))} />
  )
}
