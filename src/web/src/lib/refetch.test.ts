import { QueryClient, QueryObserver } from '@tanstack/react-query'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { refetchData, startOver } from './refetch'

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
    show(['projects'], onScreen)
    client.setQueryData(['project', 1], 'data')
    await vi.waitFor(() => expect(client.getQueryData(['projects'])).toBe('data'))

    await refetchData(client)

    expect(onScreen).toHaveBeenCalledTimes(2)
    expect(client.getQueryData(['project', 1])).toBe('data')
    expect(client.getQueryState(['project', 1])?.isInvalidated).toBe(true)
  })

  it('asks again after a first request that was already running', async () => {
    const answer = vi.fn().mockImplementationOnce(() => after(20, 'old')).mockResolvedValue('new')
    show(['projects'], answer)

    await refetchData(client)

    expect(client.getQueryData(['projects'])).toBe('new')
    expect(answer).toHaveBeenCalledTimes(2)
  })

  it('a steady stream of changes does not keep a slow page from loading', async () => {
    vi.useFakeTimers()
    const answer = vi.fn(() => after(1200, 'data'))
    show(['projects'], answer)

    for (let i = 0; i < 6; i++) {
      void refetchData(client)
      await vi.advanceTimersByTimeAsync(500)
    }

    expect(client.getQueryData(['projects'])).toBe('data')
    expect(answer.mock.calls.length).toBeLessThanOrEqual(3)
  })

  it('several changes during one request are followed by one more request', async () => {
    const answer = vi.fn(() => after(20, 'data'))
    show(['projects'], answer)

    await Promise.all([refetchData(client), refetchData(client), refetchData(client)])
    await vi.waitFor(() => expect(client.isFetching()).toBe(0))

    expect(answer).toHaveBeenCalledTimes(2)
  })

  it('keeps going after a request that failed', async () => {
    const answer = vi.fn().mockImplementationOnce(() => after(20, '').then(() => Promise.reject(new Error('down')))).mockResolvedValue('new')
    show(['projects'], answer)

    await refetchData(client)

    expect(client.getQueryData(['projects'])).toBe('new')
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
    show(['projects'], () => answers.shift())

    await startOver(client, { clear: false })
    expect(client.getQueryData(['projects'])).toBe('new')

    answerFirst('old')
    await after(10, '')
    expect(client.getQueryData(['projects'])).toBe('new')
  })

  it.each([
    [true, undefined],
    [false, 'secret'],
  ])('clear %s: what is not on screen becomes %s', async (clear, left) => {
    const onScreen = vi.fn(() => 'data')
    show(['projects'], onScreen)
    client.setQueryData(['project', 1], 'secret')
    await vi.waitFor(() => expect(client.getQueryData(['projects'])).toBe('data'))

    await startOver(client, { clear })

    expect(client.getQueryData(['project', 1])).toBe(left)
    expect(onScreen).toHaveBeenCalledTimes(2)
  })
})
