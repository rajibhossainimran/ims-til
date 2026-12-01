import { env } from '@/app/config/env'

const WIDTH = 520

/** The system name as one lockup: both lines share the same width, over a delivery route. */
export function SystemTitle({ className }: { className?: string }) {
  const [first, ...rest] = env.APP_FULL_NAME.toUpperCase().split(' ')
  return (
    <h1 aria-label={env.APP_FULL_NAME} className={className}>
      <svg viewBox={`0 0 ${WIDTH} 152`} className="block w-full overflow-visible" aria-hidden="true">
        <g fontWeight={700}>
          <text y={68} fontSize={86} textLength={WIDTH} lengthAdjust="spacingAndGlyphs" fill="#fff">{first}</text>
          <text y={112} fontSize={33} textLength={WIDTH} fill="#2fd08a">{rest.join(' ')}</text>
        </g>
        <path d={`M5 139H${WIDTH - 6}`} stroke="#1b4f6e" strokeWidth={9} strokeLinecap="round" />
        <path d={`M5 139H${WIDTH - 6}`} stroke="#4db5f2" strokeWidth={2} strokeDasharray="2 8" strokeLinecap="round" />
        <g className="title-crate">
          <rect y={126} width={26} height={22} rx={3} fill="#f5ab35" />
          <path d="M13 126v9" stroke="#fff" strokeWidth={4} />
        </g>
      </svg>
    </h1>
  )
}
