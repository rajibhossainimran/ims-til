import { APP_ROUTES as R } from '@/app/config/constants'

/** Stock issues and distributions are the same voucher with a different sender and receiver. */
export const kinds = {
  issue: {
    title: 'Stock issue', plural: 'Stock issues', api: '/stock-issues', route: R.STOCK_ISSUES, module: 'STOCK_ISSUE',
    description: 'Main store to sub-store. Stock leaves at dispatch and is added after the sub-store confirms.',
  },
  distribution: {
    title: 'Distribution', plural: 'Distributions', api: '/distributions', route: R.DISTRIBUTIONS, module: 'DISTRIBUTION',
    description: 'Sub-store to a user or department. The receiver confirms what arrived.',
  },
} as const
export type Kind = keyof typeof kinds
