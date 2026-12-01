import type { StoreType } from '@/shared/types'

export interface Dashboard {
  stores: { storeId: number; storeName: string; type: StoreType; itemCount: number; value: number; damagedValue: number }[]
  mainStoreCategories: { categoryName: string; value: number }[]
  lowStock: { itemId: number; sku: string; itemName: string; unitName: string; available: number; minimumStock: number }[]
  lowStockCount: number
  purchases: {
    draftCount: number; submittedCount: number; returnedCount: number
    months: { month: string; amount: number }[]
  } | null
  pending: { purchases: number; stockIssues: number; distributions: number; receipts: number }
  inTransitValue: number | null
  openShortages: number | null
}
