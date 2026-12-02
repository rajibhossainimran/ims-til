import { Eye } from 'lucide-react'
import { Button } from '@/components/ui/button'
import type { Column } from '@/components/ui/display'

/** A View button at the end of every row. */
export const viewColumn = <T,>(onView: (row: T) => void): Column<T> => ({
  header: '', className: 'no-print w-px whitespace-nowrap text-right',
  cell: (r) => <Button size="sm" variant="outline" icon={<Eye className="size-3.5" />} onClick={() => onView(r)}>View</Button>,
})
