import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createRowIntent } from './row-intent'

const prefetch = vi.fn()
const intent = createRowIntent(prefetch)

beforeEach(() => void vi.useFakeTimers())
afterEach(() => {
  vi.useRealTimers()
  prefetch.mockReset()
})

describe('createRowIntent', () => {
  it('loads once the mouse has rested on a row', () => {
    intent.enter('a')
    vi.advanceTimersByTime(79)
    expect(prefetch).not.toHaveBeenCalled()

    vi.advanceTimersByTime(1)
    expect(prefetch.mock.calls).toEqual([['a']])
  })

  it('loads nothing for rows the mouse only passes', () => {
    intent.enter('a')
    vi.advanceTimersByTime(50)
    intent.enter('b')
    vi.advanceTimersByTime(50)
    intent.leave()
    vi.advanceTimersByTime(1000)

    expect(prefetch).not.toHaveBeenCalled()
  })

  it('loads at once when the user acts in the row, and not again for the mouse', () => {
    intent.enter('a')
    intent.act('a')
    vi.advanceTimersByTime(1000)

    expect(prefetch.mock.calls).toEqual([['a']])
  })
})
