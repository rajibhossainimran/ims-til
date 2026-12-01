import { Printer } from 'lucide-react'
import logo from '@/assets/logos/trust-innovation-logo.jpeg'
import { env } from '@/app/config/env'
import { Button } from '@/components/ui/button'

export const PrintButton = ({ label = 'Print / PDF' }: { label?: string }) =>
  <Button variant="outline" icon={<Printer className="size-4" />} onClick={() => window.print()}>{label}</Button>

export function PrintHeader({ title, subtitle }: { title: string; subtitle?: string }) {
  return (
    <div className="print-only mb-4 border-b-2 border-ink pb-3">
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-3">
          <img src={logo} alt="" className="h-14 w-32 object-cover" />
          <div>
            <p className="text-lg font-bold text-ink">{env.COMPANY}</p>
            <p>{env.APP_FULL_NAME}</p>
          </div>
        </div>
        <div className="text-right">
          <p className="text-lg font-bold text-ink">{title}</p>
          {subtitle && <p>{subtitle}</p>}
        </div>
      </div>
    </div>
  )
}

export function Signatures({ labels }: { labels: string[] }) {
  return (
    <div className="print-only keep pt-20">
      <div className="flex justify-between gap-8">
        {labels.map((l, i) => <p key={i} className="flex-1 border-t border-ink pt-1 text-center">{l}</p>)}
      </div>
    </div>
  )
}
