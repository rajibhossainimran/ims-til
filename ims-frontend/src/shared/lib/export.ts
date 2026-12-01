import { apiClient } from '@/shared/api/client'

export interface ExportColumn<T> {
  header: string
  value: (row: T) => string | number | null | undefined
  width?: number
}

/** Loaded on first use, so the spreadsheet code is not part of the main bundle. */
export async function exportExcel<T>(fileName: string, columns: ExportColumn<T>[], rows: T[]) {
  const { default: writeExcelFile } = await import('write-excel-file/browser')
  const header = columns.map((c) => ({ value: c.header, fontWeight: 'bold' as const, backgroundColor: '#E3F1FB' }))
  const body = rows.map((row) => columns.map((c) => {
    const value = c.value(row)
    return value === undefined || value === '' || value === null ? null : { value }
  }))
  await writeExcelFile([header, ...body], {
    columns: columns.map((c) => ({ width: c.width ?? 16 })),
    stickyRowsCount: 1,
  }).toFile(`${fileName}.xlsx`)
}

/** Downloads a protected file with the session token. */
export async function downloadFile(url: string, fileName: string) {
  const response = await apiClient.get<Blob>(url, { responseType: 'blob' })
  const href = URL.createObjectURL(response.data)
  const link = Object.assign(document.createElement('a'), { href, download: fileName })
  link.click()
  setTimeout(() => URL.revokeObjectURL(href), 10_000)
}
