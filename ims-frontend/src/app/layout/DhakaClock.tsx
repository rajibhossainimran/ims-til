import { useEffect, useState } from 'react'
import { CalendarDays } from 'lucide-react'
import { cn } from '@/shared/lib/utils'

const dhakaDate = new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Dhaka', weekday: 'short', day: '2-digit', month: 'short', year: 'numeric' })
const dhakaTime = new Intl.DateTimeFormat('en-US', { timeZone: 'Asia/Dhaka', hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: true })

/** Today and the time in Bangladesh, ticking every second; on its own so only it redraws. */
export function DhakaClock({ className }: { className?: string }) {
  const [now, setNow] = useState(() => new Date())
  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), 1000)
    return () => clearInterval(timer)
  }, [])
  const [time, period] = dhakaTime.format(now).split(' ')
  return (
    <div className={cn('flex items-center gap-3 rounded-full border border-purple-600 bg-gradient-to-r from-emerald-50 to-white py-1.5 pr-4 pl-1.5 shadow-sm shadow-emerald-500/10', className)}
      title="Bangladesh time (GMT+6)">
      <span className="flex items-center gap-2 rounded-full bg-emerald-500 px-3 py-1 text-[13px] font-semibold text-white">
        <CalendarDays className="size-4" />{dhakaDate.format(now).replace(',', '')}
      </span>
      <time dateTime={now.toISOString()} className="flex items-baseline gap-1 font-bold text-emerald-600">
        <span className="relative mr-1 flex size-2 self-center" aria-hidden>
          <span className="absolute inline-flex size-full animate-ping rounded-full bg-emerald-400 opacity-75 motion-reduce:animate-none" />
          <span className="relative inline-flex size-2 rounded-full bg-emerald-500" />
        </span>
        <span className="text-lg tabular-nums tracking-tight">{time}</span>
        <span className="text-[11px] font-semibold text-muted">{period}</span>
      </time>
    </div>
  )
}
