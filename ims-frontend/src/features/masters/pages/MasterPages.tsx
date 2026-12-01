import { MasterPage } from '@/components/common/MasterPage'
import { ActiveBadge, Badge } from '@/components/ui/display'
import { useLookups } from '@/hooks/useApi'
import type { StoreType } from '@/shared/types'

interface Base { id: number; code: string; name: string; isActive: boolean }

const code = { header: 'Code', cell: (r: { code: string }) => <span className="font-semibold text-ink">{r.code}</span> }
const name = { header: 'Name', cell: (r: { name: string }) => <span className="font-semibold text-ink">{r.name}</span> }
const active = { header: 'Status', cell: (r: { isActive: boolean }) => <ActiveBadge active={r.isActive} /> }
const codeField = { name: 'code', label: 'Code', required: true, maxLength: 30, createOnly: true }
const nameField = { name: 'name', label: 'Name', required: true }

export const CategoriesPage = () => (
  <MasterPage<Base & { requiresDistributionApproval: boolean; itemCount: number }> title="Categories" singular="Category" url="/categories" module="CATEGORY" deletable
    description="The category decides whether an item needs approval before it is issued or distributed."
    columns={[code, name,
      { header: 'Issue and distribution', cell: (r) => r.requiresDistributionApproval ? <Badge tone="transit">Approval needed</Badge> : <Badge tone="good">No approval</Badge> },
      { header: 'Items', num: true, cell: (r) => r.itemCount }, active]}
    fields={[codeField, nameField, { name: 'requiresDistributionApproval', label: 'Needs approval before issue or distribution', type: 'checkbox' }]} />
)

export const UnitsPage = () => (
  <MasterPage<Base & { allowsDecimal: boolean }> title="Units" singular="Unit" url="/units" module="UNIT" deletable
    description="Units of measure for items."
    columns={[code, name, { header: 'Decimals', cell: (r) => (r.allowsDecimal ? 'Allowed' : 'Whole numbers only') }, active]}
    fields={[codeField, nameField, { name: 'allowsDecimal', label: 'Allow decimals', type: 'checkbox', hint: 'For measured units such as metre.' }]} />
)

export const DepartmentsPage = () => (
  <MasterPage<Base> title="Departments" singular="Department" url="/departments" module="ORGANIZATION"
    description="Departments that receive distributions." columns={[code, name, active]} fields={[codeField, nameField]} />
)

export function StoresPage() {
  const { departments } = useLookups()
  return (
    <MasterPage<Base & { type: StoreType; departmentName: string | null }> title="Stores" singular="Sub-store" url="/stores" module="ORGANIZATION"
      description="There is one main store. Add as many sub-stores as you need."
      columns={[code, name, { header: 'Type', cell: (r) => <Badge tone={r.type === 'Main' ? 'brand' : 'neutral'}>{r.type === 'Main' ? 'Main store' : 'Sub-store'}</Badge> },
        { header: 'Department', cell: (r) => r.departmentName ?? '-' }, active]}
      fields={[codeField, nameField, { name: 'departmentId', label: 'Department', type: 'select', options: departments, full: true }]} />
  )
}

export const SuppliersPage = () => (
  <MasterPage<{ id: number; name: string; isActive: boolean; contactPerson: string | null; phone: string | null; email: string | null }>
    title="Suppliers" singular="Supplier" url="/suppliers" module="SUPPLIER" deletable description="Companies you buy from."
    columns={[name, { header: 'Contact', cell: (r) => r.contactPerson || '-' }, { header: 'Phone', cell: (r) => r.phone || '-' }, { header: 'Email', cell: (r) => r.email || '-' }, active]}
    fields={[{ ...nameField, full: true }, { name: 'contactPerson', label: 'Contact person' }, { name: 'phone', label: 'Phone', maxLength: 30 },
      { name: 'email', label: 'Email', type: 'email', full: true }, { name: 'address', label: 'Address', type: 'textarea' }]} />
)
