import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { startLiveUpdates } from './live-updates'

const CONNECTING = 0
const OPEN = 1
const CLOSED = 2

class FakeEventSource extends EventTarget {
  readyState = OPEN
  readonly url: string

  constructor(url: string) {
    super()
    this.url = url
  }

  close() {
    this.readyState = CLOSED
  }

  send(type: string, data: unknown, lastEventId = '') {
    this.dispatchEvent(new MessageEvent(type, { data: JSON.stringify(data), lastEventId }))
  }

  fail(readyState: number) {
    this.readyState = readyState
    this.dispatchEvent(new Event('error'))
  }
}

const sources: FakeEventSource[] = []
const last = () => sources[sources.length - 1]
const hint = { type: 'User', id: 'bob', version: 2 }
const onStart = vi.fn()
const onHints = vi.fn()
const onConnection = vi.fn()
const onReset = vi.fn()
const onOtherUser = vi.fn()
const hasSession = vi.fn<() => Promise<boolean>>()
let stop = () => {}

/** The stream ended for good, and the session check answered. */
async function close() {
  last().fail(CLOSED)
  await vi.advanceTimersByTimeAsync(0)
}

beforeEach(() => {
  vi.useFakeTimers()
  vi.resetAllMocks()
  hasSession.mockResolvedValue(true)
  sources.length = 0
  stop = startLiveUpdates({
    userId: 'alice',
    onStart,
    onHints,
    onConnection,
    onReset,
    onOtherUser,
    hasSession,
    open: (url) => {
      sources.push(new FakeEventSource(url))
      return last() as unknown as EventSource
    },
  })
})

afterEach(() => {
  stop()
  vi.useRealTimers()
})

describe('startLiveUpdates', () => {
  it('first hello calls onStart once', () => {
    expect(sources.map((s) => s.url)).toEqual(['/api/changes'])

    last().send('hello', { userId: 'alice' }, '5')
    vi.advanceTimersByTime(1000)

    expect(onStart).toHaveBeenCalledTimes(1)
  })

  it('hello after a reconnect does not call onStart, and says whether the stream is connected', () => {
    last().send('hello', { userId: 'alice' }, '5')
    last().fail(CONNECTING)
    last().send('hello', { userId: 'alice' }, '5')
    vi.advanceTimersByTime(1000)

    expect(onStart).toHaveBeenCalledTimes(1)
    expect(onConnection.mock.calls).toEqual([[true], [false], [true]])
  })

  it('hello for another user calls onOtherUser', () => {
    last().send('hello', { userId: 'bob' }, '5')
    vi.advanceTimersByTime(1000)

    expect(onOtherUser).toHaveBeenCalledTimes(1)
    expect(onStart).not.toHaveBeenCalled()
    expect(onConnection).not.toHaveBeenCalled()
  })

  it('several changes within the delay call onHints once, with the newest version of each', () => {
    const carol = { type: 'User', id: 'carol', version: 7 }
    last().send('changes', { changes: [hint] }, '1')
    last().send('changes', { changes: [{ ...hint, version: 4 }, carol] }, '2')
    // A resumed stream may repeat hints.
    last().send('changes', { changes: [{ ...hint, version: 3 }] }, '3')
    expect(onHints).not.toHaveBeenCalled()

    vi.advanceTimersByTime(500)

    expect(onHints.mock.calls).toEqual([[[{ ...hint, version: 4 }, carol]]])
  })

  it('a change after the delay calls onHints again', () => {
    last().send('changes', { changes: [hint] }, '1')
    vi.advanceTimersByTime(500)
    last().send('changes', { changes: [hint] }, '2')
    vi.advanceTimersByTime(500)

    expect(onHints).toHaveBeenCalledTimes(2)
  })

  it.each([true, false])('reset passes clear: %s', (clear) => {
    last().send('changes', { changes: [hint] }, '1')
    last().send('reset', { clear }, '5')

    expect(onReset.mock.calls).toEqual([[clear]])
    vi.advanceTimersByTime(1000)
    expect(onHints).not.toHaveBeenCalled()
  })

  it('a closed stream without a session stops', async () => {
    hasSession.mockResolvedValue(false)

    await close()
    await vi.advanceTimersByTimeAsync(120_000)

    expect(sources).toHaveLength(1)
  })

  it('a closed stream without a session drops a change that was waiting', async () => {
    hasSession.mockResolvedValue(false)
    last().send('changes', { changes: [hint] }, '1')

    await close()
    await vi.advanceTimersByTimeAsync(1000)

    expect(onHints).not.toHaveBeenCalled()
  })

  it('a closed stream keeps trying while the session cannot be read', async () => {
    hasSession.mockRejectedValue(new Error('The Api is down.'))

    await close()
    await vi.advanceTimersByTimeAsync(1000)

    expect(sources).toHaveLength(2)
  })

  it('a closed stream with a session reopens with growing delays', async () => {
    for (const delay of [1000, 2000, 4000, 8000, 16_000, 30_000, 30_000]) {
      const before = sources.length
      await close()
      await vi.advanceTimersByTimeAsync(delay - 1)
      expect(sources).toHaveLength(before)
      await vi.advanceTimersByTimeAsync(1)
      expect(sources).toHaveLength(before + 1)
    }

    last().send('hello', { userId: 'alice' }, '5')
    const before = sources.length
    await close()
    await vi.advanceTimersByTimeAsync(1000)
    expect(sources).toHaveLength(before + 1)
  })

  it('reopening sends the last position', async () => {
    last().send('hello', { userId: 'alice' }, '5')
    last().send('ping', {}, '9')

    await close()
    await vi.advanceTimersByTimeAsync(1000)

    expect(last().url).toBe('/api/changes?after=9')
  })

  it('an event without a position keeps the last one', async () => {
    last().send('ping', {}, '9')
    last().send('hello', { userId: 'alice' })

    await close()
    await vi.advanceTimersByTimeAsync(1000)

    expect(last().url).toBe('/api/changes?after=9')
  })

  it('a stream the browser is reconnecting is left alone', async () => {
    last().fail(CONNECTING)
    await vi.advanceTimersByTimeAsync(120_000)

    expect(sources).toHaveLength(1)
    expect(hasSession).not.toHaveBeenCalled()
  })

  it('stop closes the stream and cancels timers', async () => {
    last().send('changes', { changes: [hint] }, '1')

    stop()
    await vi.advanceTimersByTimeAsync(120_000)

    expect(last().readyState).toBe(CLOSED)
    expect(onHints).not.toHaveBeenCalled()
  })

  it('stop while the session is checked opens nothing', async () => {
    last().fail(CLOSED)
    stop()
    await vi.advanceTimersByTimeAsync(120_000)

    expect(sources).toHaveLength(1)
  })
})
