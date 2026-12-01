import type { ButtonHTMLAttributes, ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { cn } from '@/shared/lib/utils'
import { BlocksLoader } from './loader'

const variants = {
  primary: 'bg-brand text-white hover:bg-brand-dark',
  success: 'bg-good text-white hover:brightness-90',
  outline: 'border border-line bg-white text-ink hover:border-brand hover:text-brand',
  ghost: 'text-muted hover:bg-brand-soft hover:text-brand-dark',
  danger: 'border border-damaged/40 bg-white text-damaged hover:bg-damaged hover:text-white',
}

interface Base {
  variant?: keyof typeof variants
  size?: 'sm' | 'md'
  icon?: ReactNode
}

const classes = ({ variant = 'primary', size = 'md' }: Base, className?: string) =>
  cn(
    'inline-flex shrink-0 items-center justify-center gap-2 rounded-lg font-semibold whitespace-nowrap transition-colors disabled:opacity-50 disabled:cursor-not-allowed',
    size === 'sm' ? 'h-8 px-3 text-[13px] pointer-coarse:h-10' : 'h-10 px-4 text-sm pointer-coarse:h-11',
    variants[variant],
    className,
  )

export function Button({ variant, size, icon, loading, className, children, disabled, type = 'button', ...props }:
  Base & ButtonHTMLAttributes<HTMLButtonElement> & { loading?: boolean }) {
  return (
    <button type={type} className={classes({ variant, size }, className)} disabled={disabled || loading} aria-busy={loading || undefined} {...props}>
      {loading ? <BlocksLoader /> : icon}
      {children}
    </button>
  )
}

export function LinkButton({ variant, size, icon, className, children, to }: Base & { to: string; className?: string; children: ReactNode }) {
  return <Link to={to} className={classes({ variant, size }, className)}>{icon}{children}</Link>
}

export function IconButton({ label, className, children, ...props }: ButtonHTMLAttributes<HTMLButtonElement> & { label: string }) {
  return (
    <button type="button" aria-label={label} title={label} {...props}
      className={cn('inline-flex size-8 shrink-0 items-center justify-center rounded-lg text-muted pointer-coarse:size-10 hover:bg-brand-soft hover:text-brand-dark disabled:opacity-40', className)}>
      {children}
    </button>
  )
}
