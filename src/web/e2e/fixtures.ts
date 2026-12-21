import AxeBuilder from '@axe-core/playwright'
import { expect, test as base, type Page, type Route } from '@playwright/test'
import type { QueryName, QueryResult } from '@/api/actions'
import type { SessionUser } from '@/api/session'

export { expect }

export type MockApi = {
  /** Replaces parts of the signed-in user. The default is alice, an admin with every permission the web app asks for. */
  signInAs(user: Partial<SessionUser>): void
  /** The answer to `POST /api/queries/<name>`. Its type comes from the Api, so a contract change breaks the type check. */
  onQuery<N extends QueryName>(name: N, result: QueryResult<N>, options?: { delayMs?: number }): void
  /** Makes `POST /api/queries/<name>` fail: with a ProblemDetails of this status and code, or with no answer at all for 0. */
  failQuery(name: QueryName, status: number, code?: string): void
  /** Waits until the page follows the change stream. It refetches once then: wait for that request with `queried` before replacing an answer. */
  connected(): Promise<void>
  /** Sends a `changes` event on the change stream, as when another user or an agent changed something. */
  change(type: string, id: string): Promise<void>
  /** How many times the page has asked for this query so far. */
  queried(name: QueryName): number
}

const alice: SessionUser = {
  id: '0199a000-0000-7000-8000-00000000000a',
  name: 'alice',
  roles: ['admin'],
  permissions: [
    'history.read',
    'outbox.read',
    'projects.read',
    'projects.write',
    'rules.read',
    'users.manage',
    'users.read',
    'webhooks.manage',
    'webhooks.read',
  ],
}

/**
 * Answers the change stream. A mocked answer cannot stay open, so each one holds a single event and the browser
 * reconnects at once. It gets `hello` again and again, which the app ignores after the first, until there is a change.
 */
function mockStream(userId: () => string) {
  let position = 0
  let deliver: ((route: Route) => Promise<void>) | undefined

  const answer = (route: Route, event: string, data: unknown) =>
    route.fulfill({
      contentType: 'text/event-stream',
      body: `retry: 100\nid: ${++position}\nevent: ${event}\ndata: ${JSON.stringify(data)}\n\n`,
    })

  return {
    answer: (route: Route) => (deliver ? deliver(route) : answer(route, 'hello', { userId: userId() })),
    // React's strict mode opens the stream twice. A third request is a reconnect, so the page has handled a `hello`.
    connected: () => expect.poll(() => position).toBeGreaterThanOrEqual(3),
    send: (event: string, data: unknown) =>
      new Promise<void>((resolve) => {
        deliver = async (route) => {
          deliver = undefined
          await answer(route, event, data)
          resolve()
        }
      }),
  }
}

/** The web app without an Api. A test fails on an Api request it has no answer for, and on any error in the page. */
export const test = base.extend<{ api: MockApi }>({
  api: [
    async ({ page }, use) => {
      let user = alice
      const results = new Map<string, (route: Route) => Promise<void>>()
      const queried = new Map<string, number>()
      const problems: string[] = []
      const stream = mockStream(() => user.id)
      // The browser logs every failed request. Once a test makes a request fail, that is expected.
      let failing = false

      page.on('pageerror', (error) => problems.push(`Uncaught: ${error.message}`))
      page.on('console', (message) => {
        if (message.type() !== 'error') return
        if (failing && message.text().startsWith('Failed to load resource')) return
        problems.push(`console.error: ${message.text()}`)
      })
      // A function, because a glob such as **/api/** also matches Vite's own /src/api/actions.ts.
      await page.route(
        (url) => url.pathname.startsWith('/api/'),
        async (route) => {
          const path = new URL(route.request().url()).pathname
          if (path === '/api/auth/session') return route.fulfill({ json: { provider: 'dev', user } })
          if (path === '/api/changes') return stream.answer(route)
          const query = path.replace('/api/queries/', '')
          queried.set(query, (queried.get(query) ?? 0) + 1)
          const answer = results.get(query)
          if (answer) return answer(route)
          problems.push(`No mock for ${route.request().method()} ${path}`)
          return route.fulfill({ status: 500 })
        },
      )

      await use({
        signInAs: (changes) => (user = { ...user, ...changes }),
        onQuery: (name, result, { delayMs = 0 } = {}) =>
          results.set(name, async (route) => {
            if (delayMs) await new Promise((resolve) => setTimeout(resolve, delayMs))
            // The page may be gone by then.
            await route.fulfill({ json: result }).catch(() => {})
          }),
        failQuery: (name, status, code = 'request.not_found') => {
          failing = true
          results.set(name, (route) =>
            status === 0
              ? route.abort('failed')
              : route.fulfill({
                  status,
                  contentType: 'application/problem+json',
                  json: { type: 'about:blank', title: `Failed with ${status}`, status, detail: 'It failed.', code, suggestion: 'Try something else.', traceId: 'trace-1' },
                }),
          )
        },
        connected: stream.connected,
        change: (type, id) => stream.send('changes', { changes: [{ type, id, version: 2 }] }),
        queried: (name) => queried.get(name) ?? 0,
      })

      expect(problems).toEqual([])
    },
    { auto: true },
  ],
})

/** The narrowest screen every page must work on. */
export const phone = { width: 375, height: 812 }

export async function expectNoSidewaysScroll(page: Page) {
  const overflow = () => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)
  await expect.poll(overflow).toBe(0)
}

/** Fails with what an automatic check of WCAG 2.0 and 2.1, levels A and AA, finds on the page. */
export async function expectAccessible(page: Page) {
  const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  const found = violations.flatMap((v) => v.nodes.map((n) => `${v.id}: ${n.target.join(' ')} ${n.failureSummary}`))
  expect(found).toEqual([])
}
