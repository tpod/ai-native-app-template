import { QueryClient, QueryObserver } from '@tanstack/react-query'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Session } from '@/api/session'
import { refetchData, refetchQueries, refreshSession, startOver } from './refetch'

const client = new QueryClient({ defaultOptions: { queries: { retry: false, networkMode: 'always' } } })
const stops: (() => void)[] = []

/** Keeps a query on screen. */
function show(queryKey: unknown[], queryFn: () => unknown) {
  const observer = new QueryObserver(client, { queryKey, queryFn })
  stops.push(observer.subscribe(() => {}))
}

const after = (ms: number, value: string) => new Promise<string>((resolve) => setTimeout(() => resolve(value), ms))

afterEach(() => {
  vi.useRealTimers()
  for (const stop of stops.splice(0)) stop()
  client.clear()
})

describe('refetchData', () => {
  it('refetches what is on screen and marks the rest stale', async () => {
    const onScreen = vi.fn(() => 'data')
    show(['notes'], onScreen)
    client.setQueryData(['note', 1], 'data')
    await vi.waitFor(() => expect(client.getQueryData(['notes'])).toBe('data'))

    await refetchData(client)

    expect(onScreen).toHaveBeenCalledTimes(2)
    expect(client.getQueryData(['note', 1])).toBe('data')
    expect(client.getQueryState(['note', 1])?.isInvalidated).toBe(true)
  })

  it('asks again after a first request that was already running', async () => {
    const answer = vi.fn().mockImplementationOnce(() => after(20, 'old')).mockResolvedValue('new')
    show(['notes'], answer)

    await refetchData(client)

    expect(client.getQueryData(['notes'])).toBe('new')
    expect(answer).toHaveBeenCalledTimes(2)
  })

  it('a steady stream of changes does not keep a slow page from loading', async () => {
    vi.useFakeTimers()
    const answer = vi.fn(() => after(1200, 'data'))
    show(['notes'], answer)

    for (let i = 0; i < 6; i++) {
      void refetchData(client)
      await vi.advanceTimersByTimeAsync(500)
    }

    expect(client.getQueryData(['notes'])).toBe('data')
    expect(answer.mock.calls.length).toBeLessThanOrEqual(3)
  })

  it('several changes during one request are followed by one more request', async () => {
    const answer = vi.fn(() => after(20, 'data'))
    show(['notes'], answer)

    await Promise.all([refetchData(client), refetchData(client), refetchData(client)])
    await vi.waitFor(() => expect(client.isFetching()).toBe(0))

    expect(answer).toHaveBeenCalledTimes(2)
  })

  it('waits for the request that follows, also when an earlier change asked for it', async () => {
    const answer = vi.fn().mockImplementationOnce(() => after(20, 'old')).mockImplementation(() => after(20, 'new'))
    show(['notes'], answer)
    void refetchData(client)

    await refetchData(client)

    expect(client.getQueryData(['notes'])).toBe('new')
    expect(answer).toHaveBeenCalledTimes(2)
  })

  it('keeps going after a request that failed', async () => {
    const answer = vi.fn().mockImplementationOnce(() => after(20, '').then(() => Promise.reject(new Error('down')))).mockResolvedValue('new')
    show(['notes'], answer)

    await refetchData(client)

    expect(client.getQueryData(['notes'])).toBe('new')
  })

  it('of some queries leaves the others alone', async () => {
    client.setQueryData(['note', 1], 'data')
    client.setQueryData(['note', 2], 'data')
    const offScreen = vi.fn()

    await refetchQueries(client, client.getQueryCache().findAll({ queryKey: ['note', 1] }), offScreen)

    expect(client.getQueryState(['note', 1])?.isInvalidated).toBe(true)
    expect(client.getQueryState(['note', 2])?.isInvalidated).toBe(false)
    expect(offScreen.mock.calls.map(([query]) => query.queryKey)).toEqual([['note', 1]])
  })

  it('leaves previews alone', async () => {
    const preview = vi.fn(() => 'preview')
    show(['preview', 'rename_project'], preview)
    await vi.waitFor(() => expect(client.getQueryData(['preview', 'rename_project'])).toBe('preview'))

    await refetchData(client)
    await startOver(client, { clear: true })

    expect(preview).toHaveBeenCalledTimes(1)
  })
})

describe('startOver', () => {
  it('drops the answer of a request that was already running', async () => {
    let answerFirst: (value: string) => void = () => {}
    const answers = [new Promise<string>((resolve) => (answerFirst = resolve)), Promise.resolve('new')]
    show(['notes'], () => answers.shift())

    await startOver(client, { clear: false })
    expect(client.getQueryData(['notes'])).toBe('new')

    answerFirst('old')
    await after(10, '')
    expect(client.getQueryData(['notes'])).toBe('new')
  })

  it.each([
    [true, undefined],
    [false, 'secret'],
  ])('clear %s: what is not on screen becomes %s', async (clear, left) => {
    const onScreen = vi.fn(() => 'data')
    show(['notes'], onScreen)
    client.setQueryData(['note', 1], 'secret')
    await vi.waitFor(() => expect(client.getQueryData(['notes'])).toBe('data'))

    await startOver(client, { clear })

    expect(client.getQueryData(['note', 1])).toBe(left)
    expect(onScreen).toHaveBeenCalledTimes(2)
  })

  it.each([
    [true, undefined],
    [false, 'secret'],
  ])('clear %s: what is on screen and cannot be read again becomes %s', async (clear, left) => {
    const answer = vi.fn().mockResolvedValueOnce('secret').mockRejectedValue(new Error('down'))
    show(['note', 1], answer)
    await vi.waitFor(() => expect(client.getQueryData(['note', 1])).toBe('secret'))

    await startOver(client, { clear })

    expect(client.getQueryData(['note', 1])).toBe(left)
    expect(client.getQueryState(['note', 1])?.status).toBe('error')
  })

  it('clear keeps what is on screen until the new answer is there', async () => {
    const answer = vi.fn().mockResolvedValueOnce('old').mockImplementation(() => after(20, 'new'))
    show(['note', 1], answer)
    await vi.waitFor(() => expect(client.getQueryData(['note', 1])).toBe('old'))

    const done = startOver(client, { clear: true })
    await after(5, '')
    expect(client.getQueryData(['note', 1])).toBe('old')

    await done
    expect(client.getQueryData(['note', 1])).toBe('new')
  })

  it('clear drops what cannot be read again without waiting for a slower request', async () => {
    const slow = vi.fn().mockResolvedValueOnce('alice').mockImplementation(() => new Promise(() => {}))
    const answer = vi.fn().mockResolvedValueOnce('secret').mockRejectedValue(new Error('down'))
    show(['session'], slow)
    show(['note', 1], answer)
    await vi.waitFor(() => expect(client.getQueryData(['note', 1])).toBe('secret'))

    void startOver(client, { clear: true })

    await vi.waitFor(() => expect(client.getQueryData(['note', 1])).toBeUndefined())
    expect(client.isFetching({ queryKey: ['session'] })).toBe(1)
  })

  it('clear keeps a session that cannot be read again', async () => {
    const answer = vi.fn().mockResolvedValueOnce('alice').mockRejectedValue(new Error('down'))
    show(['session'], answer)
    await vi.waitFor(() => expect(client.getQueryData(['session'])).toBe('alice'))

    await startOver(client, { clear: true })

    expect(client.getQueryData(['session'])).toBe('alice')
  })
})

describe('refreshSession', () => {
  const session = (...permissions: string[]) =>
    ({ provider: 'Dev', user: { id: '1', name: 'alice', roles: [], permissions } }) as unknown as Session

  it('puts the answer where the page reads it', async () => {
    client.setQueryData(['session'], session('notes.read'))

    const answer = await refreshSession(client, () => Promise.resolve(session()))

    expect(answer).toEqual(session())
    expect(client.getQueryData(['session'])).toEqual(session())
  })

  it('a slow answer does not replace a newer one', async () => {
    let answerSlow: (value: Session) => void = () => {}
    const read = vi
      .fn<() => Promise<Session>>()
      .mockResolvedValueOnce(session('notes.read'))
      .mockImplementationOnce(() => new Promise((resolve) => (answerSlow = resolve)))
      .mockResolvedValue(session())
    show(['session'], read)
    await vi.waitFor(() => expect(client.getQueryData(['session'])).toEqual(session('notes.read')))

    const slow = refreshSession(client, read)
    await client.invalidateQueries({ queryKey: ['session'] })
    expect(client.getQueryData(['session'])).toEqual(session())

    answerSlow(session('notes.read'))
    await slow

    expect(client.getQueryData(['session'])).toEqual(session())
  })

  it('rejects when the session cannot be read', async () => {
    await expect(refreshSession(client, () => Promise.reject(new Error('down')))).rejects.toThrow('down')
  })
})
