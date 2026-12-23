import { lazy, Suspense, type ComponentType, type ReactNode } from 'react'
import { Navigate, Route, Routes } from 'react-router-dom'
import { APP_ROUTES as R, AUTH_ROUTES } from '@/app/config/constants'
import { AppShell } from '@/app/layout/AppShell'
import { menu } from '@/app/layout/menuConfig'
import { NotFoundPage } from '@/app/pages/StatusPages'
import { Loader } from '@/components/ui/loader'
import { LoginPage } from '@/features/auth/pages/LoginPage'
import { AuthGuard, GuestGuard, PermissionGuard } from './guards'

/** Pages load on demand; every module exports named components. */
// eslint-disable-next-line @typescript-eslint/no-explicit-any
const page = <K extends string>(load: () => Promise<Record<K, ComponentType<any>>>, name: K) =>
  lazy(() => load().then((m) => ({ default: m[name] })))

const masters = () => import('@/features/masters/pages/MasterPages')
const stock = () => import('@/features/stock/pages/StockPages')
const receiving = () => import('@/features/receiving/pages/ReceivingPages')
const returns = () => import('@/features/returns/pages/ReturnPages')
const exceptions = () => import('@/features/exceptions/pages/ExceptionPages')

const DashboardPage = page(() => import('@/features/dashboard/pages/DashboardPage'), 'DashboardPage')
const ProfilePage = page(() => import('@/features/auth/pages/ProfilePage'), 'ProfilePage')
const ApprovalsPage = page(() => import('@/features/approvals/pages/ApprovalsPage'), 'ApprovalsPage')
const PurchasesPage = page(() => import('@/features/purchases/pages/PurchasesPage'), 'PurchasesPage')
const PurchaseFormPage = page(() => import('@/features/purchases/pages/PurchaseFormPage'), 'PurchaseFormPage')
const PurchaseDetailPage = page(() => import('@/features/purchases/pages/PurchaseDetailPage'), 'PurchaseDetailPage')
const SuppliersPage = page(masters, 'SuppliersPage')
const CategoriesPage = page(masters, 'CategoriesPage')
const BrandsPage = page(masters, 'BrandsPage')
const UnitsPage = page(masters, 'UnitsPage')
const DepartmentsPage = page(masters, 'DepartmentsPage')
const StoresPage = page(masters, 'StoresPage')
const ItemsPage = page(() => import('@/features/items/pages/ItemsPage'), 'ItemsPage')
const MainStorePage = page(stock, 'MainStorePage')
const SubStoresPage = page(stock, 'SubStoresPage')
const LedgerPage = page(stock, 'LedgerPage')
const ProjectsPage = page(() => import('@/features/projects/pages/ProjectsPage'), 'ProjectsPage')
const TransfersPage = page(() => import('@/features/transfers/pages/TransfersPage'), 'TransfersPage')
const TransferFormPage = page(() => import('@/features/transfers/pages/TransferFormPage'), 'TransferFormPage')
const TransferDetailPage = page(() => import('@/features/transfers/pages/TransferDetailPage'), 'TransferDetailPage')
const ReceivingPage = page(receiving, 'ReceivingPage')
const ReceiveDetailPage = page(receiving, 'ReceiveDetailPage')
const ReturnsPage = page(returns, 'ReturnsPage')
const ReturnFormPage = page(returns, 'ReturnFormPage')
const ReturnDetailPage = page(returns, 'ReturnDetailPage')
const ShortagesPage = page(exceptions, 'ShortagesPage')
const DamagedStockPage = page(exceptions, 'DamagedStockPage')
const MonthlyStockPage = page(() => import('@/features/reports/pages/MonthlyStockPage'), 'MonthlyStockPage')
const UsersPage = page(() => import('@/features/settings/pages/UsersPage'), 'UsersPage')
const RolesPage = page(() => import('@/features/settings/pages/RolesPage'), 'RolesPage')
const ImportPage = page(() => import('@/features/settings/pages/ImportPage'), 'ImportPage')
const ApprovalSetupPage = page(() => import('@/features/settings/pages/ApprovalSetupPage'), 'ApprovalSetupPage')
const PurchaseSettingsPage = page(() => import('@/features/settings/pages/PurchaseSettingsPage'), 'PurchaseSettingsPage')

// The menu is the single list of which permission opens which page.
const access = new Map(menu.flatMap((g) => g.items).map((i) => [i.to, i.any]))
const open = (element: ReactNode, any: string[]) => <PermissionGuard any={any}><Suspense fallback={<Loader />}>{element}</Suspense></PermissionGuard>
const route = (path: string, element: ReactNode, parent = path, any = access.get(parent) ?? []) =>
  <Route key={path} path={path} element={open(element, any)} />

export function AppRoutes() {
  return (
    <Routes>
      <Route path={AUTH_ROUTES.LOGIN} element={<GuestGuard><LoginPage /></GuestGuard>} />
      <Route element={<AuthGuard><AppShell /></AuthGuard>}>
        {route(R.DASHBOARD, <DashboardPage />)}
        {route(R.PROFILE, <ProfilePage />)}
        {route(R.APPROVALS, <ApprovalsPage />)}
        {route(R.PURCHASES, <PurchasesPage key="main" />)}
        {route(`${R.PURCHASES}/new`, <PurchaseFormPage key="new" />, R.PURCHASES, ['PURCHASE.CREATE'])}
        {route(`${R.PURCHASES}/:id/edit`, <PurchaseFormPage key="edit" />, R.PURCHASES, ['PURCHASE.UPDATE'])}
        {route(`${R.PURCHASES}/:id`, <PurchaseDetailPage />, R.PURCHASES)}
        {route(R.PROJECT_PURCHASES, <PurchasesPage key="project" project />)}
        {route(`${R.PROJECT_PURCHASES}/new`, <PurchaseFormPage key="project-new" project />, R.PROJECT_PURCHASES, ['PURCHASE.CREATE'])}
        {route(`${R.PROJECT_PURCHASES}/:id/edit`, <PurchaseFormPage key="project-edit" project />, R.PROJECT_PURCHASES, ['PURCHASE.UPDATE'])}
        {route(`${R.PROJECT_PURCHASES}/:id`, <PurchaseDetailPage key="project" />, R.PROJECT_PURCHASES)}
        {route(R.SUPPLIERS, <SuppliersPage />)}
        {route(R.MAIN_STORE, <MainStorePage />)}
        {route(R.SUB_STORES, <SubStoresPage />)}
        {route(R.PROJECTS, <ProjectsPage />)}
        {route(R.LEDGER, <LedgerPage />)}
        {route(R.DAMAGED, <DamagedStockPage />)}
        {([['issue', R.STOCK_ISSUES, 'STOCK_ISSUE'], ['distribution', R.DISTRIBUTIONS, 'DISTRIBUTION']] as const).flatMap(([kind, path, module]) => [
          route(path, <TransfersPage key={kind} kind={kind} />),
          route(`${path}/new`, <TransferFormPage key={`${kind}-new`} kind={kind} />, path, [`${module}.CREATE`]),
          route(`${path}/:id/edit`, <TransferFormPage key={`${kind}-edit`} kind={kind} />, path, [`${module}.UPDATE`]),
          route(`${path}/:id`, <TransferDetailPage key={kind} kind={kind} />, path),
        ])}
        {route(R.PROJECT_DISTRIBUTIONS, <TransfersPage key="project" kind="distribution" project />)}
        {route(`${R.PROJECT_DISTRIBUTIONS}/new`, <TransferFormPage key="project-new" kind="distribution" project />, R.PROJECT_DISTRIBUTIONS, ['DISTRIBUTION.CREATE'])}
        {route(`${R.PROJECT_DISTRIBUTIONS}/:id/edit`, <TransferFormPage key="project-edit" kind="distribution" project />, R.PROJECT_DISTRIBUTIONS, ['DISTRIBUTION.UPDATE'])}
        {route(`${R.PROJECT_DISTRIBUTIONS}/:id`, <TransferDetailPage key="project" kind="distribution" project />, R.PROJECT_DISTRIBUTIONS)}
        {route(R.RECEIVING, <ReceivingPage />)}
        {route(`${R.RECEIVING}/:id`, <ReceiveDetailPage />, R.RECEIVING)}
        {route(R.RETURNS, <ReturnsPage />)}
        {route(`${R.RETURNS}/new`, <ReturnFormPage />, R.RETURNS, ['STOCK_RETURN.CREATE'])}
        {route(`${R.RETURNS}/:id`, <ReturnDetailPage />, R.RETURNS)}
        {route(R.SHORTAGES, <ShortagesPage />)}
        {route(R.MONTHLY_REPORT, <MonthlyStockPage />)}
        {route(R.ITEMS, <ItemsPage />)}
        {route(R.CATEGORIES, <CategoriesPage />)}
        {route(R.BRANDS, <BrandsPage />)}
        {route(R.UNITS, <UnitsPage />)}
        {route(R.USERS, <UsersPage />)}
        {route(R.ROLES, <RolesPage />)}
        {route(R.APPROVAL_SETUP, <ApprovalSetupPage />)}
        {route(R.PURCHASE_SETTINGS, <PurchaseSettingsPage />)}
        {route(R.STORES, <StoresPage />)}
        {route(R.IMPORT, <ImportPage />)}
        {route(R.DEPARTMENTS, <DepartmentsPage />)}
        <Route path="/" element={<Navigate to={R.DASHBOARD} replace />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  )
}
