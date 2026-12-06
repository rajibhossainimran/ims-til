export interface Paged<T> {
  items: T[]
  totalCount: number
  pageNumber: number
  totalPages: number
}

export interface Named {
  id: number
  name: string
}

export type TrackingMode = 'None' | 'Batch' | 'Serial'
export type StoreType = 'Main' | 'Sub' | 'Project'
export type DocumentType = 'Purchase' | 'StockIssue' | 'Distribution'
export type ApprovalAction = 'Submitted' | 'Approved' | 'Returned' | 'Rejected'

export interface ApprovalStep {
  stepNumber: number
  roleName: string
  action: ApprovalAction | null
}

export interface ApprovalHistory {
  round: number
  stepNumber: number | null
  roleName: string | null
  action: ApprovalAction
  userName: string
  remarks: string | null
  actedAt: string
}
