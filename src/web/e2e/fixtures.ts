import AxeBuilder from '@axe-core/playwright'
import { expect, test as base, type Page, type Route } from '@playwright/test'
import type { QueryInput, QueryName, QueryResult } from '@/api/actions'
import type { components } from '@/api/schema'
import type { SessionUser } from '@/api/session'

export { expect }

export type MockApi = {
  /** Replaces parts of the signed-in user. The default is alice, an admin with every permission the web app asks for. */
  signInAs(user: Partial<SessionUser>): void
  /** Turns the browser's store on, as an Api with a master key does. A different text is a different key. */
  cacheKey(text: string | null): void
  /** The time zone of the app, in which pages show moments. The default is UTC. */
  timeZone(name: string): void
  /** The answer to `POST /api/queries/<name>`. Its type comes from the Api, so a contract change breaks the type check. */
  onQuery<N extends QueryName>(
    name: N,
    /** A function answers each request by its body, such as a page of a list. A promise holds the answer back until a test lets it go. */
    result: QueryResult<N> | ((input: QueryInput<N>) => QueryResult<N> | Promise<QueryResult<N>>),
    options?: { delayMs?: number },
  ): void
  /** The body of every request for this query so far. */
  inputs<N extends QueryName>(name: N): QueryInput<N>[]
  /** Makes `POST /api/queries/<name>` fail: with a ProblemDetails of this status and code, or with no answer at all for 0. */
  failQuery(name: QueryName, status: number, code?: string, options?: { delayMs?: number }): void
  /** Waits until the page follows the change stream. It refetches once then: wait for that request with `queried` before replacing an answer. */
  connected(): Promise<void>
  /** Sends a `changes` event on the change stream, as when another user or an agent changed something. */
  change(type: string, id: string): Promise<void>
  /** Sends a `reset`, after which the page reads everything on screen again. */
  reset(): Promise<void>
  /** How many times the page has asked for this query so far. */
  queried(name: QueryName): number
  /**
   * Answers `POST /api/actions/<name>/preview` and `POST /api/actions/<name>`. The default preview has one change and a
   * new token each time; the default execute answers `{}`. A list of execute answers is used in turn, the last one
   * again and again. Make an answer fail with `problem(…)`.
   */
  onAction(name: string, answers?: { preview?: Partial<Preview> | ProblemAnswer; execute?: unknown; previewDelayMs?: number; executeDelayMs?: number }): void
  /** Answers the development sign-in form: with where to go, or with `problem(…)`. */
  onDevSignIn(answer: { returnUrl: string } | ProblemAnswer): void
  /** Every development sign-in form sent so far. */
  devSignIns: URLSearchParams[]
  /** Every action request so far, in order. */
  calls: { name: string; phase: 'preview' | 'execute'; body: Record<string, unknown> }[]
}

export type Preview = components['schemas']['PreviewResponse']

/** An answer that fails with a ProblemDetails. */
export class ProblemAnswer {
  readonly status: number
  readonly code: string
  readonly details: unknown

  constructor(status: number, code: string, details: unknown = null) {
    this.status = status
    this.code = code
    this.details = details
  }

  fulfill(route: Route) {
    const { status, code, details } = this
    return route.fulfill({
      status,
      contentType: 'application/problem+json',
      json: { type: 'about:blank', title: `Failed with ${status}`, status, detail: 'It failed.', code, details, suggestion: 'Try something else.', traceId: 'trace-1' },
    })
  }
}

export const problem = (status: number, code: string, details?: unknown) => new ProblemAnswer(status, code, details)

/** The answer of a paged query that has only these rows. */
export const pageOf = <T>(items: T[]) => ({ items, total: items.length, counts: null })

/**
 * What pages ask for by themselves: the lists behind the menu ahead, the rules when a menu opens, and who changed a
 * row. These have an answer in tests that are about something else.
 */
const byThemselves: { [N in QueryName]?: QueryResult<N> } = {
  // example:start
  list_buildings: pageOf([]),
  list_contractors: pageOf([]),
  list_repairs: pageOf([]),
  list_work_orders: pageOf([]),
  // example:end
  list_users: pageOf([]),
  list_agent_connections: pageOf([]),
  list_all_agent_connections: pageOf([]),
  list_webhook_subscriptions: [],
  list_activity: [],
  list_settings: [],
  list_scheduled_runs: pageOf([]),
  list_schedule_groups: [],
  get_schedule_status: { subjectType: 'Thing', subjectId: '1', pausedAt: null, canManage: false },
  check_rules: { checkedAt: '2026-01-02T03:04:05Z', actions: [] },
}

const alice: SessionUser = {
  id: '0199a000-0000-7000-8000-00000000000a',
  name: 'alice',
  roles: ['admin'],
  permissions: [
    'agents.connect',
    'buildings.manage', // example:line
    'buildings.read', // example:line
    'contractors.manage', // example:line
    'contractors.read', // example:line
    'history.read',
    'homes.manage', // example:line
    'homes.own', // example:line
    'homes.read', // example:line
    'outbox.read',
    'repairs.manage', // example:line
    'repairs.read', // example:line
    'repairs.report', // example:line
    'rules.read',
    'schedule.control',
    'schedule.manage',
    'schedule.read',
    'settings.change',
    'settings.manage',
    'settings.read',
    'users.manage',
    'users.read',
    'webhooks.manage',
    'webhooks.read',
    'work_orders.manage', // example:line
    'work_orders.read', // example:line
    'work_orders.work', // example:line
  ],
}

/**
 * Answers the change stream. A mocked answer cannot stay open, so each one holds a single event and the browser
 * reconnects at once. It gets `hello` again and again, which the app ignores after the first, until there is a change.
 */
function mockStream(userId: () => string) {
  let position = 0
  let deliver: ((route: Route) => Promise<void>) | undefined
  let handled: (() => void) | undefined

  const answer = (route: Route, event: string, data: unknown) =>
    route.fulfill({
      contentType: 'text/event-stream',
      body: `retry: 100\nid: ${++position}\nevent: ${event}\ndata: ${JSON.stringify(data)}\n\n`,
    })

  return {
    answer: (route: Route) => {
      handled?.()
      handled = undefined
      return deliver ? deliver(route) : answer(route, 'hello', { userId: userId() })
    },
    // React's strict mode opens the stream twice. A third request is a reconnect, so the page has handled a `hello`.
    connected: () => expect.poll(() => position).toBeGreaterThanOrEqual(3),
    send: (event: string, data: unknown) =>
      new Promise<void>((resolve) => {
        deliver = async (route) => {
          deliver = undefined
          // The browser reconnects after it has passed the event on, so the next request says that the page has it.
          handled = resolve
          await answer(route, event, data)
        }
      }),
  }
}

/** The web app without an Api. A test fails on an Api request it has no answer for, and on any error in the page. */
export const test = base.extend<{ api: MockApi }>({
  api: [
    async ({ page }, use) => {
      let user = alice
      let cacheKey: string | null = null
      let timeZone = 'UTC'
      const results = new Map<string, (route: Route) => Promise<void>>()
      for (const [name, json] of Object.entries(byThemselves)) results.set(name, (route) => route.fulfill({ json }).catch(() => {}))
      const queried = new Map<string, number>()
      const inputs = new Map<string, unknown[]>()
      const actions = new Map<string, Record<'preview' | 'execute', (route: Route) => Promise<void>>>()
      const calls: MockApi['calls'] = []
      let devSignIn: { returnUrl: string } | ProblemAnswer = { returnUrl: '/' }
      const devSignIns: URLSearchParams[] = []
      let tokens = 0
      let version = 1
      const problems: string[] = []
      const stream = mockStream(() => user.id)
      // The browser logs every failed request. One log entry is expected for each request that a test made fail.
      const expected = new Map<string, number>()
      const expectFailure = (route: Route) => {
        const url = route.request().url()
        expected.set(url, (expected.get(url) ?? 0) + 1)
      }

      page.on('pageerror', (error) => problems.push(`Uncaught: ${error.message}`))
      page.on('console', (message) => {
        if (message.type() !== 'error') return
        const { url } = message.location()
        const left = expected.get(url) ?? 0
        if (left > 0 && message.text().startsWith('Failed to load resource')) return void expected.set(url, left - 1)
        problems.push(`console.error: ${message.text()}`)
      })
      // A function, because a glob such as **/api/** also matches Vite's own /src/api/actions.ts.
      await page.route(
        (url) => url.pathname.startsWith('/api/'),
        async (route) => {
          const path = new URL(route.request().url()).pathname
          if (path === '/api/auth/session') return route.fulfill({ json: { provider: 'dev', user, cacheKey, timeZone } })
          if (path === '/api/changes') return stream.answer(route)
          if (path === '/api/auth/sign-in' && route.request().method() === 'POST') {
            devSignIns.push(new URLSearchParams(route.request().postData() ?? ''))
            if (!(devSignIn instanceof ProblemAnswer)) return route.fulfill({ json: devSignIn })
            expectFailure(route)
            return devSignIn.fulfill(route)
          }
          if (path.startsWith('/api/actions/')) {
            const [name, preview] = path.replace('/api/actions/', '').split('/')
            const phase = preview === 'preview' ? 'preview' : 'execute'
            calls.push({ name, phase, body: route.request().postDataJSON() as Record<string, unknown> })
            const action = actions.get(name)
            if (action) return action[phase](route)
            problems.push(`No mock for ${phase} of ${name}`)
            return route.fulfill({ status: 500 })
          }
          const query = path.replace('/api/queries/', '')
          queried.set(query, (queried.get(query) ?? 0) + 1)
          inputs.set(query, [...(inputs.get(query) ?? []), route.request().postDataJSON()])
          const answer = results.get(query)
          if (answer) return answer(route)
          problems.push(`No mock for ${route.request().method()} ${path}`)
          return route.fulfill({ status: 500 })
        },
      )

      await use({
        signInAs: (changes) => (user = { ...user, ...changes }),
        cacheKey: (text) => (cacheKey = text === null ? null : btoa(text.padEnd(32, '.'))),
        timeZone: (name) => (timeZone = name),
        onQuery: (name, result, { delayMs = 0 } = {}) =>
          results.set(name, async (route) => {
            const json = typeof result === 'function' ? await (result as (input: unknown) => unknown)(route.request().postDataJSON()) : result
            if (delayMs) await new Promise((resolve) => setTimeout(resolve, delayMs))
            // The page may be gone by then.
            await route.fulfill({ json, headers: { 'X-User-Id': user.id } }).catch(() => {})
          }),
        inputs: (name) => (inputs.get(name) ?? []) as never[],
        failQuery: (name, status, code = 'request.not_found', { delayMs = 0 } = {}) => {
          results.set(name, async (route) => {
            if (delayMs) await new Promise((resolve) => setTimeout(resolve, delayMs))
            expectFailure(route)
            if (status === 0) return route.abort('failed')
            await route.fulfill({
              status,
              contentType: 'application/problem+json',
              headers: { 'X-User-Id': user.id },
              json: { type: 'about:blank', title: `Failed with ${status}`, status, detail: 'It failed.', code, suggestion: 'Try something else.', traceId: 'trace-1' },
            })
          })
        },
        connected: stream.connected,
        change: (type, id) => stream.send('changes', { changes: [{ type, id, version: ++version }] }),
        reset: () => stream.send('reset', { clear: false }),
        queried: (name) => queried.get(name) ?? 0,
        onDevSignIn: (answer) => (devSignIn = answer),
        devSignIns,
        calls,
        onAction: (name, { preview = {}, execute = {}, previewDelayMs = 0, executeDelayMs = 0 } = {}) => {
          const executes = Array.isArray(execute) ? [...execute] : [execute]
          actions.set(name, {
            preview: async (route) => {
              if (previewDelayMs) await new Promise((resolve) => setTimeout(resolve, previewDelayMs))
              if (preview instanceof ProblemAnswer) {
                expectFailure(route)
                return preview.fulfill(route)
              }
              return route.fulfill({
                json: {
                  action: name,
                  summary: `Preview of ${name}`,
                  changes: [{ entity: 'Thing', id: '1', field: 'state', op: 'update', before: 'old', after: 'new' }],
                  sideEffects: [],
                  warnings: [],
                  expiresAt: '2030-01-01T00:00:00Z',
                  previewToken: `token-${++tokens}`,
                  ...preview,
                } satisfies Preview,
              })
            },
            execute: async (route) => {
              const answer = executes.length > 1 ? executes.shift() : executes[0]
              if (executeDelayMs) await new Promise((resolve) => setTimeout(resolve, executeDelayMs))
              if (answer instanceof ProblemAnswer) {
                expectFailure(route)
                return answer.fulfill(route).catch(() => {})
              }
              await route.fulfill({ json: { aggregates: [], ...(answer as object) } }).catch(() => {})
            },
          })
        },
      })

      expect(problems).toEqual([])
    },
    { auto: true },
  ],
})

/**
 * Leaves the change stream unanswered. The page reads everything again once it follows the stream, so it can recover
 * from a failure by itself, before a test gets to press "Try again".
 */
export const withoutStream = (page: Page) => page.route((url) => url.pathname === '/api/changes', () => {})

/** Every value in the browser's own database, with bytes as text. A stored page is two of them: its data, and what is known about it. */
export const stored = (page: Page) =>
  page.evaluate(async () => {
    const done = <T>(request: IDBRequest<T>) =>
      new Promise<T>((resolve, reject) => {
        request.onsuccess = () => resolve(request.result)
        request.onerror = () => reject(request.error)
      })
    if (!(await indexedDB.databases()).some(({ name }) => name === 'app-cache')) return []
    const db = await done(indexedDB.open('app-cache'))
    const rows: { id: string }[] = []
    for (const name of Array.from(db.objectStoreNames)) rows.push(...((await done(db.transaction(name).objectStore(name).getAll())) as { id: string }[]))
    db.close()
    const text = (value: unknown) => (value instanceof ArrayBuffer || ArrayBuffer.isView(value) ? new TextDecoder().decode(value) : String(value))
    return rows.map((row) => Object.values(row).map(text).join(' '))
  })

/** The narrowest screen every page must work on. */
export const phone = { width: 375, height: 812 }

export async function expectNoSidewaysScroll(page: Page) {
  const overflow = () => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)
  await expect.poll(overflow).toBe(0)
}

/** Waits until every running animation and transition is over, such as a dialog that zooms in. */
export async function settled(page: Page) {
  await page.evaluate(() => Promise.all(document.getAnimations().map((a) => a.finished.catch(() => {}))))
}

/** Fails with what an automatic check of WCAG 2.0 and 2.1, levels A and AA, finds on the page. */
export async function expectAccessible(page: Page) {
  // Colours halfway through a transition, such as a button that was just enabled, are not what anyone reads.
  await settled(page)
  const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  const found = violations.flatMap((v) => v.nodes.map((n) => `${v.id}: ${n.target.join(' ')} ${n.failureSummary}`))
  expect(found).toEqual([])
}
