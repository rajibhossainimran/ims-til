import type { ApprovalStep } from '@/shared/types'

export type TransferStatus = 'Draft' | 'Submitted' | 'Returned' | 'Approved' | 'Rejected' | 'Cancelled' | 'Dispatched' | 'PartiallyReceived' | 'Received'
export const transferStatuses: TransferStatus[] = ['Draft', 'Submitted', 'Returned', 'Approved', 'Rejected', 'Cancelled', 'Dispatched', 'PartiallyReceived', 'Received']

export type LineApproval = 'NotRequired' | 'Pending' | 'Approved' | 'Rejected'

export interface TransferRow {
  id: number; type: 'StockIssue' | 'Distribution'; voucherNo: string; status: TransferStatus; version: number
  fromStoreName: string; toStoreName: string | null; recipientUserName: string | null; recipientDepartmentName: string | null
  lineCount: number; createdAt: string; dispatchedAt: string | null; remarks: string | null
  pendingLines: number; approverName: string | null
}

export interface TransferItem {
  id: number; itemId: number; sku: string; itemName: string; categoryName: string; unitName: string
  lotId: number; lotNo: string; unitCost: number
  quantity: number; goodQuantity: number; damagedQuantity: number; shortQuantity: number; inTransit: number; serialNumbers: string[]
  approval: LineApproval; requiresApproval: boolean
}

export interface ReceiptLine {
  id: number; transferItemId: number; itemName: string; goodQuantity: number; damagedQuantity: number; shortQuantity: number
  goodSerials: string[]; damagedSerials: string[]; shortSerials: string[]; remarks: string | null
}

export interface Receipt {
  id: number; receiptNo: string; receivedAt: string; receivedByName: string | null; remarks: string | null; items: ReceiptLine[]
}

export interface TransferEditHistory { itemName: string; oldQuantity: number; newQuantity: number; editedByName: string | null; editedAt: string }

export interface Transfer extends TransferRow {
  fromStoreId: number; toStoreId: number | null; recipientUserId: number | null; recipientDepartmentId: number | null
  remarks: string | null; createdByName: string | null; dispatchedByName: string | null; needsApproval: boolean
  approverId: number | null; createdById: number | null; dispatchedById: number | null
  items: TransferItem[]; approvalSteps: ApprovalStep[]; receipts: Receipt[]; editHistory: TransferEditHistory[]
  editCount: number; editLimit: number; remainingEdits: number
}

export interface AvailableLot {
  lotId: number; lotNo: string; itemId: number; sku: string; itemName: string; categoryName: string; requiresApproval: boolean
  unitName: string; allowsDecimal: boolean; isSerialTracked: boolean; unitCost: number; receivedDate: string
  purchaseReferenceNo: string | null; batchNo: string | null; expiryDate: string | null; available: number; serials: string[]
}

export const receiverOf = (t: TransferRow) => t.toStoreName ?? t.recipientUserName ?? t.recipientDepartmentName ?? '-'
