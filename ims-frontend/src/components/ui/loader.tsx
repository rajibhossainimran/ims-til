import { useIsFetching, useIsMutating } from '@tanstack/react-query'
import logo from '@/assets/logos/til-logo.png'
import { env } from '@/app/config/env'
import { cn } from '@/shared/lib/utils'

// top, left face, right face
const crates = [
  { x: 4, y: 34, faces: ['#7cc9f8', '#3d9fe0', '#2379b8'] },
  { x: 36, y: 34, faces: ['#6fe6b4', '#2fd08a', '#1d9c68'] },
  { x: 20, y: 6, faces: ['#ffd27d', '#f5ab35', '#c97f12'] },
]

/** Crates being stacked: the sign that a page or its data is on the way. */
export function Loader({ label = 'Loading', className }: { label?: string; className?: string }) {
  return (
    <div role="status" className={cn('loader-in flex flex-col items-center justify-center gap-3 px-5 py-16', className)}>
      <svg viewBox="0 0 72 74" className="w-16 overflow-visible" aria-hidden="true">
        <ellipse cx="36" cy="66" rx="34" ry="7" fill="#0b2a3c" opacity=".08" />
        {crates.map(({ x, y, faces: [top, left, right] }, i) => (
          <g key={x} transform={`translate(${x} ${y})`}>
            <g className="loader-crate" style={{ animationName: `loader-crate-${i}` }}>
              <path d="M16 0 32 8 16 16 0 8Z" fill={top} />
              <path d="M0 8 16 16V34L0 26Z" fill={left} />
              <path d="M32 8 16 16V34L32 26Z" fill={right} />
              <path d="M8 4 24 12V18" fill="none" stroke="#fff" strokeOpacity=".75" strokeWidth="2.5" />
            </g>
          </g>
        ))}
      </svg>
      <span className="text-[13px] font-semibold text-muted">{label}</span>
    </div>
  )
}

/** Three small blocks, for buttons. Takes the colour of the text. */
export function BlocksLoader({ className }: { className?: string }) {
  return (
    <span aria-hidden="true" className={cn('inline-flex h-4 shrink-0 items-center gap-[3px]', className)}>
      {[0, 1, 2].map((i) => <span key={i} className="loader-block size-[5px] rounded-[1.5px] bg-current" style={{ animationDelay: `${i * 0.14}s` }} />)}
    </span>
  )
}

/** The whole window, while the session is checked. The same as the start screen in index.html, which also holds its styles. */
export function FullPageLoader() {
  return (
    <div className="splash" role="status" aria-label="Loading">
      <div className="splash-logo"><img src={logo} alt="" /></div>
      <p>{env.APP_FULL_NAME}</p>
    </div>
  )
}

/** A thin bar at the top while something is saved or loaded for the first time. Silent refreshes do not show it. */
export function TopProgress() {
  const loading = useIsFetching({ predicate: (q) => q.state.status === 'pending' && q.queryKey[0] !== 'user-photo' })
  const saving = useIsMutating()
  if (loading + saving === 0) return null
  return <div aria-hidden="true" className="loader-in no-print pointer-events-none fixed inset-x-0 top-0 z-[60] h-[3px] overflow-hidden bg-brand-soft"><div className="loader-bar h-full w-2/5 rounded-full" /></div>
}
