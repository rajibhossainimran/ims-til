export function DuplicateWarning({ value, candidates }: { value: string; candidates: string[] }) {
  const normalized = value.trim().toLocaleLowerCase()
  if (!normalized || !candidates.some((candidate) => candidate.trim().toLocaleLowerCase() === normalized)) return null
  return <span className="mt-1 block text-xs text-transit">A matching entry already exists. This is only a reminder; you can still save.</span>
}

export function hasDuplicate(value: string, candidates: string[]) {
  const normalized = value.trim().toLocaleLowerCase()
  return !!normalized && candidates.some((candidate) => candidate.trim().toLocaleLowerCase() === normalized)
}
