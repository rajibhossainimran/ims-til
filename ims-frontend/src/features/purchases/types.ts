import type { ApprovalStep } from '@/shared/types'

export type PurchaseStatus = 'Draft' | 'Submitted' | 'Returned' | 'Approved' | 'Rejected' | 'Dispatched' | 'Received'
export const purchaseStatuses: PurchaseStatus[] = ['Draft', 'Submitted', 'Returned', 'Approved', 'Rejected', 'Dispatched', 'Received']

export interface PurchaseRow {
  id: number; referenceNo: string; supplierId: number | null; supplierName: string; supplierInvoiceNo: string | null
  /** Bought for a project: its stock goes to the project, not to the main store. */
  projectStoreId: number | null; projectName: string | null
  purchaseDate: string; status: PurchaseStatus; itemCount: number; totalAmount: number; createdAt: string
}

export interface PurchaseItem {
  id: number; itemId: number; sku: string; itemName: string; categoryName: string; unitId: number; unitName: string
  /** The line's own supplier, or null for the purchase's; supplierName is who it was bought from either way. */
  supplierId: number | null; supplierName: string
  quantity: number; baseQuantity: number; baseUnitName: string; unitPrice: number; lineTotal: number
  batchNo: string | null; expiryDate: string | null; remarks: string | null; serialNumbers: string[]
}

export interface Purchase extends PurchaseRow {
  version: number; editCount: number; editLimit: number; remainingEdits: number
  remarks: string | null; approvedAt: string | null
  items: PurchaseItem[]
  documents: { id: number; fileName: string; size: number; uploadedAt: string }[]
  approvalSteps: ApprovalStep[]
}
