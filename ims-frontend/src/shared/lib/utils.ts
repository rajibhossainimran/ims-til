import { clsx, type ClassValue } from 'clsx'
import { twMerge } from 'tailwind-merge'

export const cn = (...inputs: ClassValue[]) => twMerge(clsx(inputs))

// South Asian grouping: 4,77,464.68
const quantity = new Intl.NumberFormat('en-IN', { maximumFractionDigits: 3 })
const money = new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
const price = new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 4 })

export const fmtQty = (value: number) => quantity.format(value)
export const fmtMoney = (value: number) => money.format(value)
export const fmtPrice = (value: number) => price.format(value)

export function fmtCompact(value: number) {
  const abs = Math.abs(value)
  if (abs >= 1e7) return `${(value / 1e7).toFixed(2)} Cr`
  if (abs >= 1e5) return `${(value / 1e5).toFixed(2)} Lac`
  return quantity.format(Math.round(value))
}

/** Accepts a date (yyyy-MM-dd, no time zone shift) or a date-time. */
export function fmtDate(value?: string | null) {
  if (!value) return '-'
  const date = /^\d{4}-\d{2}-\d{2}$/.test(value) ? new Date(`${value}T00:00:00`) : new Date(value)
  return date.toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' })
}

export const fmtDateTime = (value?: string | null) =>
  value ? `${fmtDate(value)}, ${new Date(value).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })}` : '-'

/** 'just now', '12 min ago', '3 h ago', then the date. */
export function fmtAgo(value: string) {
  const minutes = Math.max(0, Math.floor((Date.now() - new Date(value).getTime()) / 60_000))
  if (minutes < 1) return 'just now'
  if (minutes < 60) return `${minutes} min ago`
  return minutes < 24 * 60 ? `${Math.floor(minutes / 60)} h ago` : fmtDateTime(value)
}

/** Today in the user's time zone, as yyyy-MM-dd. */
export const today = () => new Date().toLocaleDateString('en-CA')

/** Avoids 0.1 + 0.2 in quantity sums; quantities have at most 3 decimals. */
export const round3 = (value: number) => Math.round(value * 1000) / 1000

/** 'PartiallyReceived' -> 'Partially received' */
export const humanize = (value: string) =>
  value.replace(/_/g, ' ').replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase().replace(/^./, (c) => c.toUpperCase())

/** Removes empty filters before they become query parameters. */
export const clean = <T extends object>(params: T) =>
  Object.fromEntries(Object.entries(params).filter(([, v]) => v !== '' && v != null))
