/**
 * Moments are stored in UTC, and shown and entered in the app's own time zone, whatever the zone of the browser. A
 * deadline is then the same for everyone who reads it. The zone comes with the session, before any page is shown.
 */

const browserZone = () => new Intl.DateTimeFormat().resolvedOptions().timeZone

let zone: string | undefined

/** @param name The IANA name from the session, such as `Europe/London`. */
export function setAppZone(name: string) {
  zone = name
  clock = undefined
}

const appZone = () => zone ?? browserZone()

/** "9 Jul 2026": the day a moment falls on. */
export const formatDay = (iso: string) => new Date(iso).toLocaleDateString(undefined, { dateStyle: 'medium', timeZone: appZone() })

/** "9 Jul 2026" for the midnight that ends that day: the last day that is in time for a deadline. */
export const formatEndOfDay = (iso: string) => formatDay(new Date(Date.parse(iso) - 1).toISOString())

/** "9 Jul 2026, 10:00". */
export const formatMoment = (iso: string) =>
  new Date(iso).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short', timeZone: appZone() })

/** "10:00", where the day is clear. */
export const formatTime = (iso: string) => new Date(iso).toLocaleTimeString(undefined, { timeStyle: 'short', timeZone: appZone() })

/** With seconds, for a tooltip or a detail. */
export const formatExactMoment = (iso: string) =>
  new Date(iso).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'medium', timeZone: appZone() })

/** "9 Jul 2026" for `2026-07-09`, a day without a time. */
export const formatDate = (date: string) => new Date(`${date}T00:00:00Z`).toLocaleDateString(undefined, { dateStyle: 'medium', timeZone: 'UTC' })

/** "London time" when the browser is in another zone than the app, so that nobody enters their own time. */
export function zoneHint() {
  const name = appZone()
  if (name === browserZone()) return undefined
  const place = name.split('/').at(-1)!.replaceAll('_', ' ')
  return name.includes('/') ? `${place} time` : place
}

let clock: Intl.DateTimeFormat | undefined

/** What a clock in the app's zone shows, as `2026-07-09 10:00:00`. Swedish writes it that way. */
function wallClock(at: number) {
  clock ??= new Intl.DateTimeFormat('sv-SE', { dateStyle: 'short', timeStyle: 'medium', timeZone: appZone() })
  return clock.format(at).replace(' ', 'T')
}

/** `2026-07-09`: the day it is now in the app's zone, as a `<DateField>` takes it. */
export const today = () => wallClock(Date.now()).slice(0, 10)

const MINUTE = 60_000
const DAY = 24 * 60 * MINUTE

/** `2026-07-12` for three days after `2026-07-09`. */
export const addDays = (date: string, days: number) => new Date(Date.parse(`${date}T00:00:00Z`) + days * DAY).toISOString().slice(0, 10)

/** How far the app's clock is ahead of UTC at this moment, in milliseconds. */
const offsetAt = (at: number) => Date.parse(`${wallClock(at)}Z`) - Math.floor(at / 1000) * 1000

/** The text of a `datetime-local` input for a moment: `2026-07-09T10:00`. */
export const toLocalText = (iso: string) => wallClock(Date.parse(iso)).slice(0, 16)

/**
 * The moment, in UTC, that the text of a `datetime-local` input means in the app's zone. Null while it is not complete:
 * the browser sends the year 0002 after the first digit of 2026.
 * A time that happens twice, when the clock goes back, is the first one. A time that a clock skips is the first moment
 * after it.
 */
export function toMoment(text: string): string | null {
  const wall = Date.parse(`${text}Z`)
  if (!/^[1-8]\d{3}-\d\d-\d\dT\d\d:\d\d/.test(text) || Number.isNaN(wall)) return null

  const before = offsetAt(wall - DAY)
  const after = offsetAt(wall + DAY)
  const matches = [wall - before, wall - after].filter((at) => at + offsetAt(at) === wall)
  if (matches.length > 0) return new Date(Math.min(...matches)).toISOString()

  let at = wall - after
  while (offsetAt(at) !== after) at += MINUTE
  return new Date(at).toISOString()
}
