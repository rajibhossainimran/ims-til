export type ReturnSource = 'SubStore' | 'User' | 'Department' | 'External'

export const sourceLabels: Record<ReturnSource, string> = {
  SubStore: 'Sub-store', User: 'User', Department: 'Department', External: 'Outside party',
}

/** The Main Store takes back from sub-stores and people; a sub-store from people and from outside. */
export const sourcesFor = (storeType: 'Main' | 'Sub' | 'Project'): ReturnSource[] =>
  storeType === 'Main' ? ['SubStore', 'User', 'Department'] : storeType === 'Project' ? ['User'] : ['User', 'Department', 'External']

export interface ReturnRow {
  id: number; returnNo: string; storeId: number; storeName: string; source: ReturnSource; sourceText: string
  lineCount: number; value: number; remarks: string; createdAt: string; createdByName: string | null
}

export interface ReturnItem {
  id: number; itemId: number; sku: string; itemName: string; categoryName: string; lotId: number; lotNo: string
  unitName: string; unitCost: number; quantity: number; condition: 'Good' | 'Damaged'; serialNumbers: string[]; remarks: string | null
}

export interface StockReturn extends ReturnRow {
  sourceStoreId: number | null; sourceUserId: number | null; sourceDepartmentId: number | null; items: ReturnItem[]
}
