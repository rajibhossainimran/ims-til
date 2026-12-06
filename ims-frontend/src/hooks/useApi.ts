import { useEffect, useState } from 'react'
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import { api } from '@/shared/api/client'
import { clean } from '@/shared/lib/utils'
import type { Named, StoreType, TrackingMode } from '@/shared/types'

export function useGet<T>(url: string | null, params: object = {}, refetchInterval?: number) {
  const filters = clean(params)
  return useQuery({
    queryKey: [url, filters],
    queryFn: () => api.get<T>(url!, filters),
    enabled: url !== null,
    refetchInterval,
    // Paging and filtering keep the old rows until the new ones arrive, but never across different URLs.
    placeholderData: (previous, query) => (query?.queryKey[0] === url ? keepPreviousData(previous) : undefined),
  })
}

/** Runs a write, reports the result and refreshes everything on screen. Errors are shown by the query client. */
export function useAction<A, R = unknown>(fn: (arg: A) => Promise<R>, options: { success?: string; onDone?: (result: R) => void } = {}) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: fn,
    onSuccess: async (result) => {
      if (options.success) toast.success(options.success)
      options.onDone?.(result)
      await client.invalidateQueries()
    },
  })
}

export function useDebounced<T>(value: T, delay = 300) {
  const [debounced, setDebounced] = useState(value)
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delay)
    return () => clearTimeout(timer)
  }, [value, delay])
  return debounced
}

export interface ItemUnit extends Named {
  allowsDecimal: boolean
  factor: number
}

export interface ItemLookup extends Named {
  sku: string
  categoryId: number
  categoryName: string
  trackingMode: TrackingMode
  hasExpiry: boolean
  units: ItemUnit[]
}

export interface StoreLookup extends Named {
  code: string
  type: StoreType
  parentStoreId: number | null
  memberIds: number[]
}

/** Sub-stores that stock can be issued to: every sub-store except one divided into zones, which is only a group. */
export const issuableStores = (stores: StoreLookup[]) =>
  stores.filter((s) => s.type === 'Sub' && !stores.some((z) => z.parentStoreId === s.id))

/** "AHQ Zone" becomes "Dhaka Cantonment / AHQ Zone" where the group matters. */
export const storeLabel = (stores: StoreLookup[], s: StoreLookup) => {
  const parent = s.parentStoreId ? stores.find((p) => p.id === s.parentStoreId) : undefined
  return parent ? `${parent.name} / ${s.name}` : s.name
}

export interface Lookups {
  /** A zone has parentStoreId; a project lists the users its stock may go to. */
  stores: StoreLookup[]
  departments: Named[]
  users: (Named & { departmentName: string | null })[]
  roles: Named[]
  suppliers: Named[]
  categories: (Named & { requiresDistributionApproval: boolean })[]
  units: (Named & { allowsDecimal: boolean })[]
  items: ItemLookup[]
}

const none: Lookups = { stores: [], departments: [], users: [], roles: [], suppliers: [], categories: [], units: [], items: [] }

export const useLookups = () => useGet<Lookups>('/lookups').data ?? none
