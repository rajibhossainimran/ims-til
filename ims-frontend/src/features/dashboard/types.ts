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
  activity: Activity
}

export type FlowKind = 'purchased' | 'received' | 'returned' | 'issued' | 'distributed' | 'sentBack' | 'writtenOff'
export interface Flow { kind: FlowKind; documents: number; lines: number; value: number }
export interface DocumentStats { total: number; value: number; waiting: number; statuses: { status: string; count: number }[] }
export interface Movement {
  postedAt: string; storeName: string; itemName: string; unitName: string; movementType: string; condition: string
  quantity: number; value: number; documentNo: string; postedByName: string | null
}
export interface Activity {
  period: Flow[]; today: Flow[]; days: { date: string; in: number; out: number }[]; todayMovements: Movement[]
  purchases: DocumentStats | null; stockIssues: DocumentStats | null; distributions: DocumentStats | null; returns: DocumentStats | null
}
