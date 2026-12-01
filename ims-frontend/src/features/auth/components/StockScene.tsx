import { cn } from '@/shared/lib/utils'

/* Isometric drawing: x runs right-down, y runs left-down, z runs up. One unit is U pixels. */
const U = 36
type P = [x: number, y: number, z?: number]
const point = ([x, y, z = 0]: P) => `${((x - y) * 0.866 * U).toFixed(1)} ${(((x + y) * 0.5 - z) * U).toFixed(1)}`
const path = (...points: P[]) => `M${points.map(point).join('L')}`

type Tone = 'blue' | 'green' | 'pale' | 'steel' | 'transit'
// top, left face, right face
const tones: Record<Tone, [string, string, string]> = {
  blue: ['#7cc9f8', '#3d9fe0', '#2379b8'],
  green: ['#6fe6b4', '#2fd08a', '#1d9c68'],
  pale: ['#ffffff', '#cfe2ee', '#a9c6d8'],
  steel: ['#1f5575', '#184763', '#123a52'],
  transit: ['#ffd27d', '#f5ab35', '#c97f12'],
}

interface BoxProps { x: number; y: number; z?: number; w?: number; d?: number; h?: number; tone: Tone; band?: boolean }

function Box({ x, y, z = 0, w = 0.9, d = 0.9, h = 0.8, tone, band }: BoxProps) {
  const [top, left, right] = tones[tone]
  const t = z + h
  return (
    <g strokeLinejoin="round">
      <path d={`${path([x, y, t], [x + w, y, t], [x + w, y + d, t], [x, y + d, t])}Z`} fill={top} />
      <path d={`${path([x, y + d, t], [x + w, y + d, t], [x + w, y + d, z], [x, y + d, z])}Z`} fill={left} />
      <path d={`${path([x + w, y, t], [x + w, y + d, t], [x + w, y + d, z], [x + w, y, z])}Z`} fill={right} />
      {band && <path d={path([x + w / 2, y, t], [x + w / 2, y + d, t], [x + w / 2, y + d, t - h * 0.35])} fill="none" stroke="#fff" strokeOpacity={0.75} strokeWidth={3} />}
    </g>
  )
}

/** Painted back to front, so nearer crates cover the ones behind. */
const Crates = ({ list }: { list: BoxProps[] }) =>
  [...list].sort((a, b) => a.x + a.y - b.x - b.y || (a.z ?? 0) - (b.z ?? 0)).map((b) => <Box key={`${b.x}/${b.y}/${b.z}`} {...b} />)

const palette: Tone[] = ['blue', 'green', 'pale']
const levels = [[4, 3, 4, 2], [3, 4, 2, 1], [2, 3, 1, 2], [3, 1, 2, 1]]
const mainCrates = levels.flatMap((row, r) => row.flatMap((count, c) =>
  Array.from({ length: count }, (_, z): BoxProps => ({
    x: 0.55 + c * 1.25, y: 0.55 + r * 1.25, z: 0.3 + z * 0.84, tone: palette[(r * 2 + c + z) % 3], band: (r + c + z) % 2 === 0,
  }))))

const subs = [
  { y: -4.6, tone: 'blue' as Tone, stacks: [2, 1, 2, 1] },
  { y: 1.4, tone: 'green' as Tone, stacks: [3, 2, 1, 1] },
  { y: 7.4, tone: 'blue' as Tone, stacks: [2, 2, 1, 2] },
].map(({ y, tone, stacks }, i) => ({
  y,
  delay: `${i * -2.1}s`,
  inbound: path([5.6, 2.8], [7.4, 2.8], [7.4, y + 1.4], [9.2, y + 1.4]),
  outbound: path([12, y + 1.4], [13.9, y + 1.4]),
  crates: stacks.flatMap((count, s) => Array.from({ length: count }, (_, z): BoxProps => ({
    x: 9.5 + (s % 2) * 1.25, y: y + 0.3 + Math.floor(s / 2) * 1.25, z: 0.25 + z * 0.84, tone: (z + s) % 2 ? 'pale' : tone, band: z % 2 === 0,
  }))),
}))

function Label({ at, width, children }: { at: P; width: number; children: string }) {
  return (
    <g transform={`translate(${point(at)})`} className="max-sm:hidden">
      <rect x={-width / 2} y={-16} width={width} height={32} rx={16} fill="#fff" />
      <text y={5.5} textAnchor="middle" fontSize={16} fontWeight={600} fill="#0b2a3c">{children}</text>
    </g>
  )
}

/** Stock on its way: main store, sub-stores, receivers. */
export function StockScene({ className }: { className?: string }) {
  return (
    <svg viewBox="-182 -128 780 575" className={cn(className)} role="img" aria-label="Crates move from the main store to three sub-stores and on to receivers">
      <g strokeLinejoin="round" strokeLinecap="round" fill="none">
        {subs.map((s) => <path key={s.y} d={s.inbound + s.outbound} stroke="#1b4f6e" strokeWidth={17} />)}
        {subs.map((s) => <path key={s.y} d={s.inbound} stroke="#4db5f2" strokeWidth={2.5} strokeDasharray="2 9" />)}
        {subs.map((s) => <path key={s.y} d={s.outbound} stroke="#2fd08a" strokeWidth={2.5} strokeDasharray="2 9" />)}
      </g>

      <Box x={0} y={0} w={5.6} d={5.6} h={0.3} tone="steel" />
      <Crates list={mainCrates} />
      {subs.map((s) => (
        <g key={s.y} className="stock-crate" style={{ offsetPath: `path("${s.inbound}")`, animationDelay: s.delay }}>
          <Box x={-0.35} y={-0.35} w={0.7} d={0.7} h={0.6} tone="transit" band />
        </g>
      ))}
      {subs.map((s) => (
        <g key={s.y}>
          <Box x={9.2} y={s.y} w={2.8} d={2.8} h={0.25} tone="steel" />
          <Crates list={s.crates} />
          <g transform={`translate(${point([14.6, s.y + 1.4])})`}>
            <ellipse rx={31} ry={18} fill="#184763" />
            <path d="M-17 -2a17 15 0 0 1 34 0v3a17 9 0 0 1-34 0z" fill="#2fd08a" />
            <circle cy={-27} r={12} fill="#fff" />
          </g>
        </g>
      ))}

      <Label at={[1.8, 5.6, -1.1]} width={118}>Main store</Label>
      <Label at={[12, 10.2, -0.75]} width={110}>Sub-stores</Label>
      <Label at={[14.6, 8.8, 1.8]} width={104}>Receivers</Label>
    </svg>
  )
}
