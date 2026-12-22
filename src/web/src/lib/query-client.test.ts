import { QueryObserver, type QueryClient } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Problem } from '@/api/actions'
import { ProblemError } from '@/api/problem-error'
import { createQueryClient } from './query-client'

const problem = (status: number) => new ProblemError({ status, code: 'test.failed', title: 'Failed', detail: 'It failed.' } as Problem)

let client: QueryClient
const stops: (() => void)[] = []

/** Keeps a query on screen. */
function show(key: string, queryFn: () => unknown) {
  const observer = new QueryObserver(client, { queryKey: [key], queryFn, retryDelay: 0 })
  stops.push(observer.subscribe(() => {}))
  return observer
}

const settled = () => vi.waitFor(() => expect(client.isFetching()).toBe(0))

beforeEach(() => {
  client = createQueryClient()
})

afterEach(() => {
  for (const stop of stops.splice(0)) stop()
  client.clear()
})

describe('createQueryClient', () => {
  it.each([403, 404])('drops the data when a refetch answers %i', async (status) => {
    const refused = problem(status)
    const shown = show('record', vi.fn().mockResolvedValueOnce('secret').mockRejectedValue(refused))
    await settled()
    expect(shown.getCurrentResult().data).toBe('secret')

    await client.refetchQueries({ queryKey: ['record'] })

    expect(shown.getCurrentResult()).toMatchObject({ data: undefined, status: 'error', error: refused })
    expect(client.getQueryData(['record'])).toBeUndefined()
  })

  it.each([
    ['a problem of 500', problem(500)],
    ['no answer', new TypeError('Failed to fetch')],
  ])('keeps the data when a refetch fails with %s', async (_, error) => {
    const shown = show('record', vi.fn().mockResolvedValueOnce('data').mockRejectedValue(error))
    await settled()

    await client.refetchQueries({ queryKey: ['record'] })

    expect(shown.getCurrentResult()).toMatchObject({ data: 'data', error })
  })

  it('drops the data of the refused query only', async () => {
    show('record', vi.fn().mockResolvedValueOnce('secret').mockRejectedValue(problem(403)))
    show('list', () => 'rows')
    await settled()

    await client.refetchQueries()

    expect(client.getQueryData(['record'])).toBeUndefined()
    expect(client.getQueryData(['list'])).toBe('rows')
  })

  it('loads again when a refused query is opened again', async () => {
    const answer = vi.fn().mockRejectedValueOnce(problem(404)).mockResolvedValue('data')
    show('record', answer)
    await settled()
    stops.splice(0).forEach((stop) => stop())

    show('record', answer)

    await vi.waitFor(() => expect(client.getQueryData(['record'])).toBe('data'))
  })

  it.each([
    ['a problem of 422', problem(422), 1],
    ['a problem of 500', problem(500), 2],
    ['no answer', new TypeError('Failed to fetch'), 2],
  ])('asks after %s this often: %#', async (_, error, times) => {
    const answer = vi.fn().mockRejectedValue(error)
    show('record', answer)
    await settled()

    expect(answer).toHaveBeenCalledTimes(times)
  })
})
