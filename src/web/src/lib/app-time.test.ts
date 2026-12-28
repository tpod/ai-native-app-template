import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { addDays, formatDate, formatDay, formatEndOfDay, formatMoment, setAppZone, today, toLocalText, toMoment, zoneHint } from './app-time'

beforeEach(() => setAppZone('Europe/London'))

describe('toMoment', () => {
  it.each([
    ['in winter', '2026-01-09T10:00', '2026-01-09T10:00:00.000Z'],
    ['in summer', '2026-07-09T10:00', '2026-07-09T09:00:00.000Z'],
    ['at midnight in summer, which is the day before in UTC', '2026-07-10T00:00', '2026-07-09T23:00:00.000Z'],
    ['just before the clock goes forward', '2026-03-29T00:59', '2026-03-29T00:59:00.000Z'],
    ['that the clock skips: the first moment after it', '2026-03-29T01:30', '2026-03-29T01:00:00.000Z'],
    ['just after the clock went forward', '2026-03-29T02:00', '2026-03-29T01:00:00.000Z'],
    ['that happens twice: the first one', '2026-10-25T01:30', '2026-10-25T00:30:00.000Z'],
    ['just after the clock went back', '2026-10-25T02:00', '2026-10-25T02:00:00.000Z'],
  ])('reads a time %s', (_, text, moment) => expect(toMoment(text)).toBe(moment))

  it('works west of Greenwich', () => {
    setAppZone('America/New_York')
    expect(toMoment('2026-07-09T22:00')).toBe('2026-07-10T02:00:00.000Z')
  })

  it.each(['', '2026-07-09', 'soon', '2026-13-40T10:00', '0002-07-09T10:00', '0202-07-09T10:00'])('is null for %j', (text) => expect(toMoment(text)).toBeNull())
})

describe('today', () => {
  afterEach(() => vi.useRealTimers())

  it('is the day in the zone of the app, also just after its midnight', () => {
    vi.useFakeTimers({ now: new Date('2026-07-08T23:30:00Z') })
    expect(today()).toBe('2026-07-09')
  })
})

describe('addDays', () => {
  it('counts calendar days, also over a clock change and a leap day', () => {
    expect(addDays('2026-03-28', 2)).toBe('2026-03-30')
    expect(addDays('2028-02-28', 2)).toBe('2028-03-01')
  })
})

describe('toLocalText', () => {
  it.each(['2026-01-09T10:00', '2026-07-09T10:00', '2026-07-10T00:00'])('gives back %s', (text) =>
    expect(toLocalText(toMoment(text)!)).toBe(text),
  )
})

describe('what a reader sees', () => {
  it('is in the zone of the app', () => {
    expect(formatDay('2026-07-09T23:00:00Z')).toBe(formatDate('2026-07-10'))
    expect(formatMoment('2026-07-09T09:00:00Z')).toBe(formatMoment('2026-07-09T10:00:00+01:00'))
    expect(formatMoment('2026-07-09T09:00:00Z')).toContain('10:00')
  })

  it('names the last day that is in time for a deadline that ends with a day', () => {
    expect(formatEndOfDay('2026-01-10T00:00:00Z')).toBe(formatDate('2026-01-09'))
    expect(formatEndOfDay('2026-07-09T23:00:00Z')).toBe(formatDate('2026-07-09'))
  })

  it('names the zone only when the browser is in another one', () => {
    setAppZone('Pacific/Pago_Pago')
    expect(zoneHint()).toBe('Pago Pago time')
    setAppZone(new Intl.DateTimeFormat().resolvedOptions().timeZone)
    expect(zoneHint()).toBeUndefined()
  })
})
