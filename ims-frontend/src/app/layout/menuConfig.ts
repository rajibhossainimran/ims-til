import {
  AlertOctagon, ArrowRightLeft, BookOpen, Boxes, Building2, ClipboardCheck, FileBarChart2, FileSpreadsheet, FolderKanban, GitBranch, LayoutDashboard,
  ListTree, Package, PackageCheck, PackageX, Ruler, Send, SendHorizontal, ShieldCheck, ShoppingBag, ShoppingCart, Store, Tag, Truck, Undo2, Users, Warehouse, type LucideIcon,
} from 'lucide-react'
import { APP_ROUTES as R } from '@/app/config/constants'

export interface MenuItem {
  label: string
  to: string
  icon: LucideIcon
  /** Any one of these opens the page; empty means everyone. */
  any: string[]
}

export const menu: { title: string; items: MenuItem[] }[] = [
  {
    title: 'Overview',
    items: [
      { label: 'Dashboard', to: R.DASHBOARD, icon: LayoutDashboard, any: [] },
      { label: 'My approvals', to: R.APPROVALS, icon: ClipboardCheck, any: ['PURCHASE', 'STOCK_ISSUE', 'DISTRIBUTION'] },
      { label: 'Receiving', to: R.RECEIVING, icon: PackageCheck, any: ['RECEIVING'] },
    ],
  },
  {
    title: 'Purchasing',
    items: [
      { label: 'Purchases', to: R.PURCHASES, icon: ShoppingCart, any: ['PURCHASE'] },
      { label: 'Suppliers', to: R.SUPPLIERS, icon: Truck, any: ['SUPPLIER'] },
    ],
  },
  {
    title: 'Stock',
    items: [
      { label: 'Main store', to: R.MAIN_STORE, icon: Warehouse, any: ['MAIN_STORE'] },
      { label: 'Sub-stores', to: R.SUB_STORES, icon: Store, any: ['SUB_STORE', 'SUB_STORE.VIEW_ALL'] },
      { label: 'Stock ledger', to: R.LEDGER, icon: BookOpen, any: ['MAIN_STORE', 'SUB_STORE', 'SUB_STORE.VIEW_ALL', 'PROJECT'] },
      { label: 'Damaged stock', to: R.DAMAGED, icon: PackageX, any: ['DAMAGED_STOCK'] },
    ],
  },
  {
    title: 'Projects',
    items: [
      { label: 'Projects', to: R.PROJECTS, icon: FolderKanban, any: ['PROJECT'] },
      { label: 'Project purchase', to: R.PROJECT_PURCHASES, icon: ShoppingBag, any: ['PROJECT'] },
      { label: 'Project distribution', to: R.PROJECT_DISTRIBUTIONS, icon: SendHorizontal, any: ['PROJECT'] },
    ],
  },
  {
    title: 'Movement',
    items: [
      { label: 'Stock issue', to: R.STOCK_ISSUES, icon: ArrowRightLeft, any: ['STOCK_ISSUE'] },
      { label: 'Distribution', to: R.DISTRIBUTIONS, icon: Send, any: ['DISTRIBUTION'] },
      { label: 'Returns', to: R.RETURNS, icon: Undo2, any: ['STOCK_RETURN'] },
      { label: 'Shortages', to: R.SHORTAGES, icon: AlertOctagon, any: ['SHORTAGE'] },
    ],
  },
  {
    title: 'Reports',
    items: [{ label: 'Monthly stock', to: R.MONTHLY_REPORT, icon: FileBarChart2, any: ['REPORTS'] }],
  },
  {
    title: 'Catalog',
    items: [
      { label: 'Items', to: R.ITEMS, icon: Package, any: ['ITEM'] },
      { label: 'Categories', to: R.CATEGORIES, icon: ListTree, any: ['CATEGORY'] },
      { label: 'Brands', to: R.BRANDS, icon: Tag, any: ['BRAND'] },
      { label: 'Units', to: R.UNITS, icon: Ruler, any: ['UNIT'] },
    ],
  },
  {
    title: 'Settings',
    items: [
      { label: 'Users', to: R.USERS, icon: Users, any: ['USER_MANAGEMENT'] },
      { label: 'Roles', to: R.ROLES, icon: ShieldCheck, any: ['ROLE_MANAGEMENT'] },
      { label: 'Approval setup', to: R.APPROVAL_SETUP, icon: GitBranch, any: ['APPROVAL_SETUP'] },
      { label: 'Purchase settings', to: R.PURCHASE_SETTINGS, icon: ShoppingCart, any: ['ROLE_MANAGEMENT'] },
      { label: 'Stores', to: R.STORES, icon: Boxes, any: ['ORGANIZATION'] },
      { label: 'Departments', to: R.DEPARTMENTS, icon: Building2, any: ['ORGANIZATION'] },
      { label: 'Excel import', to: R.IMPORT, icon: FileSpreadsheet, any: ['DATA_IMPORT.CREATE'] },
    ],
  },
]
