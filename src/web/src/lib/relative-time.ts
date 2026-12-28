const units: ['day' | 'hour' | 'minute', number][] = [
  ['day', 86400],
  ['hour', 3600],
  ['minute', 60],
]

/** For a hook that needs a moment where there is none. */
export const NEVER = '9999-12-31T00:00:00Z'

/** `14 days` or `1 second`: how long this many milliseconds are, in the largest unit that fits. */
export function duration(ms: number) {
  const seconds = Math.round(ms / 1000)
  const [unit, size] = units.find(([, size]) => seconds >= size) ?? (['second', 1] as const)
  return new Intl.NumberFormat(undefined, { style: 'unit', unit, unitDisplay: 'long' }).format(Math.round(seconds / size))
}

/** `9 days`: how long it still is until a moment. */
export const timeLeft = (iso: string, now = Date.now()) => duration(Math.max(0, Date.parse(iso) - now))

/** `2026-11-30T10:00:00Z` → `2 minutes ago`, or `in 10 seconds` for the future. */
export function relativeTime(iso: string, now = Date.now()) {
  const seconds = Math.round((new Date(iso).getTime() - now) / 1000)
  const format = new Intl.RelativeTimeFormat(undefined, { numeric: 'auto' })
  for (const [unit, size] of units) {
    if (Math.abs(seconds) >= size) return format.format(Math.round(seconds / size), unit)
  }
  return format.format(seconds, 'second')
}
