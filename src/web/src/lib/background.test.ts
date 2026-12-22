import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

const MINUTE = 60_000

const page = new EventTarget()
const sent: Request[] = []

/** The api modules as a fresh page load has them. */
async function load() {
  vi.resetModules()
  return { ...(await import('@/api/actions')), ...(await import('@/api/session')) }
}

beforeEach(() => {
  vi.useFakeTimers()
  sent.length = 0
  vi.stubEnv('VITE_API_BASE_URL', 'http://api.test')
  vi.stubGlobal('window', page)
  vi.stubGlobal('addEventListener', page.addEventListener.bind(page))
  vi.stubGlobal('fetch', (request: Request) => {
    sent.push(request)
    return Promise.resolve(Response.json({ provider: null, user: null }))
  })
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
  vi.unstubAllEnvs()
})

const marks = () => sent.map((request) => request.headers.get('X-Background'))

describe('X-Background', () => {
  it('is not sent just after the page loaded', async () => {
    const { runQuery, fetchSession } = await load()

    await runQuery('list_rules', {})
    await fetchSession()

    expect(marks()).toEqual([null, null])
  })

  it('is sent when nobody touched the page for a minute', async () => {
    const { runQuery, fetchSession } = await load()
    vi.advanceTimersByTime(MINUTE + 1)

    await runQuery('list_rules', {})
    await fetchSession()

    expect(marks()).toEqual(['1', '1'])
  })

  it('a request that is not sent with it counts as use of the session', async () => {
    const { runQuery } = await load()
    const { sinceLastUse } = await import('./background')
    vi.advanceTimersByTime(MINUTE - 1)
    await runQuery('list_rules', {})
    expect(sinceLastUse()).toBe(0)

    vi.advanceTimersByTime(MINUTE)
    await runQuery('list_rules', {})

    expect(sinceLastUse()).toBe(MINUTE)
  })

  it.each(['pointerdown', 'keydown', 'click'])('is not sent after a %s', async (type) => {
    const { runQuery } = await load()
    vi.advanceTimersByTime(MINUTE + 1)
    page.dispatchEvent(new Event(type))

    await runQuery('list_rules', {})

    expect(marks()).toEqual([null])
  })
})
