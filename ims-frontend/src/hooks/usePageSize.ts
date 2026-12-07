import { useState } from 'react'
import { PAGE_SIZES } from '@/components/ui/display'

/** Rows per page of one list, remembered in this browser. */
export function usePageSize(list: string, fallback = 20, sizes = PAGE_SIZES) {
  const key = `ims.pageSize.${list}`
  const [size, setSize] = useState(() => {
    try {
      const saved = Number(localStorage.getItem(key))
      return sizes.includes(saved) ? saved : fallback
    } catch {
      return fallback
    }
  })
  const change = (next: number) => {
    setSize(next)
    try { localStorage.setItem(key, String(next)) } catch { /* private mode: only this visit */ }
  }
  return [size, change] as const
}
