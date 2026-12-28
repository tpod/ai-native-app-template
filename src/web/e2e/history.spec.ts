import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, pageOf, test, type MockApi } from './fixtures'

const bob = { id: '0199a000-0000-7000-8000-00000000000b', name: 'bob', roles: ['member' as const] }

type Entry = QueryResult<'get_history'>[number]

/** Entry `n` of a history, where the newest has the highest number. */
const entry = (n: number): Entry => ({
  id: n,
  occurredAt: '2026-01-02T03:04:05Z',
  eventType: 'user.changed',
  eventVersion: 1,
  payload: {},
  action: 'grant_role',
  channel: 'http',
  client: null,
  executionId: '0199a000-0000-7000-8000-0000000000e1',
  userId: null,
  userName: null,
  agentConnectionId: null,
  agentName: null,
  reason: null,
  traceId: null,
  aggregateVersion: n,
  overriddenRules: [],
  correlationId: null,
  causationId: null,
  cause: null,
  causedBy: null,
  setOffBy: null,
  step: null,
  settingsUsed: [],
  chainChanges: 1,
  chainPlanned: 0,
})

/** Answers as the Api does: at most 50, newest first, before the id that was asked for. */
function answerFrom(api: MockApi, total: number) {
  api.onQuery('get_history', ({ beforeId }) => {
    const newest = beforeId ? Number(beforeId) - 1 : total
    return Array.from({ length: Math.min(50, newest) }, (_, i) => entry(newest - i))
  })
}

// Visible only: the chain hides the list rather than dropping it.
const entries = (page: Page) => page.getByRole('dialog').locator('ol > li').visible()
const loadMore = (page: Page) => page.getByRole('button', { name: 'Load more' })

async function openHistory(page: Page, api: MockApi) {
  api.onQuery('list_users', pageOf([bob]))
  await page.goto('/admin/users')
  // What was read before the page follows the change stream is read again, which would count here.
  await api.connected()
  await expect.poll(() => api.queried('list_users')).toBe(2)
  await page.getByRole('button', { name: 'Actions for bob' }).click()
  await page.getByRole('menuitem', { name: 'Business history' }).click()
  await expect(entries(page).first()).toBeVisible()
}

test('shows 50 entries, and has the next 50 before "Load more" is pressed', async ({ page, api }) => {
  answerFrom(api, 120)
  await openHistory(page, api)
  await expect.poll(() => api.queried('get_history')).toBe(2)
  await expect(entries(page)).toHaveCount(50)

  await loadMore(page).click()

  await expect(entries(page)).toHaveCount(100)
  await expect.poll(() => api.inputs('get_history').at(-1)?.beforeId).toBe(21)
  await loadMore(page).click()
  await expect(entries(page)).toHaveCount(120)
  await expect(loadMore(page)).toHaveCount(0)
})

test('has no "Load more" when the page ahead turns out to be empty', async ({ page, api }) => {
  answerFrom(api, 50)

  await openHistory(page, api)

  await expect(loadMore(page)).toHaveCount(0)
  await expect(entries(page)).toHaveCount(50)
})

test('keeps the entries when the page ahead fails, and says so only after "Load more"', async ({ page, api }) => {
  answerFrom(api, 120)
  await openHistory(page, api)
  await expect.poll(() => api.queried('get_history')).toBe(2)
  api.failQuery('get_history', 400, 'request.malformed')
  await loadMore(page).click()
  await expect(entries(page)).toHaveCount(100)
  await expect.poll(() => api.queried('get_history')).toBe(3)
  await expect(page.getByRole('alert')).toHaveCount(0)

  await loadMore(page).click()

  await expect(page.getByRole('alert')).toContainText('request.malformed')
  await expect(entries(page)).toHaveCount(100)
})

test('loads no page ahead while changes would not reach it', async ({ page, api }) => {
  // The stream never answers.
  await page.route((url) => url.pathname === '/api/changes', () => {})
  answerFrom(api, 120)
  api.onQuery('list_users', pageOf([bob]))
  await page.goto('/admin/users')
  await page.getByRole('button', { name: 'Actions for bob' }).click()
  await page.getByRole('menuitem', { name: 'Business history' }).click()
  await expect(entries(page)).toHaveCount(50)

  await loadMore(page).click()

  await expect(entries(page)).toHaveCount(100)
  await expect(loadMore(page)).toBeEnabled()
  expect(api.queried('get_history')).toBe(2)
})

test('shows as much as before once a refused history can be read again', async ({ page, api }) => {
  answerFrom(api, 170)
  await openHistory(page, api)
  await expect.poll(() => api.queried('get_history')).toBe(2)
  await loadMore(page).click()
  await expect.poll(() => api.queried('get_history')).toBe(3)
  api.failQuery('get_history', 404)
  await api.change('User', bob.id)
  await expect(page.getByRole('dialog').getByRole('alert')).toBeVisible()
  await expect(entries(page)).toHaveCount(0)

  answerFrom(api, 170)
  await api.change('User', bob.id)

  await expect(entries(page)).toHaveCount(100)
  await expect(loadMore(page)).toBeEnabled()
})

type Chain = QueryResult<'get_history_chain'>

const chain = '0199a000-0000-7000-8000-0000000000c1'

/** A change that a handler made in reply to entry 1, which a user made. */
const handled = (n: number): Entry => ({
  ...entry(n),
  channel: 'in_process',
  correlationId: chain,
  chainChanges: 3,
  causationId: 1,
  cause: {
    kind: 'event',
    basis: 'recorded',
    name: 'role-mailer',
    reference: null,
    dueAt: null,
  },
  causedBy: {
    id: 1,
    hidden: false,
    eventType: 'user.registered',
    aggregateType: 'User',
    aggregateId: bob.id,
    recordName: 'bob',
    occurredAt: '2026-01-02T03:04:05Z',
  },
  setOffBy: {
    userId: '0199a000-0000-7000-8000-00000000000a',
    userName: 'alice',
    agentName: null,
  },
})

const executionOf = (n: number) => `0199a000-0000-7000-8000-0000000001${String(n).padStart(2, '0')}`

/** Change `n` of the chain, set off by change `causedBy`. Without an entry it is one the user may not see. */
const changeOf = (n: number, causedBy: number | null, change: Entry | null): Chain['changes'][number] => ({
  id: n,
  executionId: executionOf(n),
  causedBy: causedBy === null ? null : executionOf(causedBy),
  occurredAt: '2026-01-02T03:04:05Z',
  hidden: change === null,
  hiddenEntries: change === null ? 1 : 0,
  entries: change ? [{ aggregateType: 'User', aggregateId: bob.id, recordName: 'bob', change }] : [],
  steps: [],
})

test('shows the cause of a change and who set it off', async ({ page, api }) => {
  api.onQuery('get_history', [
    {
      ...handled(2),
      step: {
        process: 'onboarding',
        version: 3,
        step: 'welcome',
        instance: null,
      },
      reason: 'Welcome mail',
      settingsUsed: [
        {
          name: 'note.open_limit',
          value: '5',
          unit: 'notes',
          level: 'standard',
          scopeId: null,
          entryId: null,
          startsAt: null,
          isDefault: true,
          clamped: false,
        },
      ],
    },
  ])

  await openHistory(page, api)

  const first = entries(page).first()
  await expect(first).toContainText('set off by alice')
  await expect(first).toContainText('Event: Registered')
  await expect(first).toContainText('onboarding v3, step "welcome"')
  await expect(first).toContainText('Welcome mail (given by the caller)')
  await expect(first).toContainText('note.open_limit: 5 notes')
})

test('says a stated cause is stated, and that an old change has none', async ({ page, api }) => {
  api.onQuery('get_history', [
    {
      ...entry(2),
      channel: 'in_process',
      cause: {
        kind: 'job',
        basis: 'stated',
        name: 'nightly-import',
        reference: null,
        dueAt: null,
      },
    },
    entry(1),
  ])

  await openHistory(page, api)

  await expect(entries(page).first()).toContainText('Job: nightly-import (stated by the app)')
  const notRecorded = entries(page).nth(1).getByText('Cause not recorded')
  await expect(notRecorded).toBeHidden()
  await entries(page).nth(1).getByText('Technical details').click()
  await expect(notRecorded).toBeVisible()
})

test('shows a planned change with its purpose and the date it was due', async ({ page, api }) => {
  api.onQuery('get_history', [
    {
      ...entry(2),
      channel: 'in_process',
      cause: { kind: 'schedule', basis: 'recorded', name: 'remind-after-a-week', reference: null, dueAt: '2026-01-12T09:00:00Z' },
    },
  ])

  await openHistory(page, api)

  await expect(entries(page).first()).toContainText('Planned: Remind after a week, due Jan 12, 2026, 9:00 AM')
})

test('offers the chain only of a change that is not alone in it, or that planned a run', async ({ page, api }) => {
  api.onQuery('get_history', [
    { ...entry(3), correlationId: '0199a000-0000-7000-8000-0000000000c3' },
    { ...entry(2), correlationId: chain, chainChanges: 2 },
    { ...entry(1), correlationId: '0199a000-0000-7000-8000-0000000000c2', chainPlanned: 1 },
  ])
  await openHistory(page, api)

  await expect(entries(page)).toHaveCount(3)
  await expect(entries(page).first().getByRole('button', { name: /^Show chain/ })).toHaveCount(0)
  await expect(entries(page).nth(1).getByRole('button', { name: 'Show chain of Changed' })).toBeVisible()
  await expect(entries(page).nth(2).getByRole('button', { name: 'Show chain of Changed' })).toBeVisible()
})

test('opens the chain of a change and goes back', async ({ page, api }) => {
  api.onQuery('get_history', [handled(2), { ...entry(1), correlationId: chain, chainChanges: 3 }])
  api.onQuery('get_history_chain', {
    status: null,
    changes: [
      changeOf(1, null, { ...entry(1), correlationId: chain, chainChanges: 3 }),
      changeOf(2, 1, handled(2)),
      changeOf(3, 2, { ...handled(3), causationId: 2 }),
    ],
  })
  await openHistory(page, api)

  await entries(page).first().getByRole('button', { name: 'Show chain of Changed' }).click()

  await expect(entries(page)).toHaveCount(3)
  expect(api.inputs('get_history_chain').at(-1)?.correlationId).toBe(chain)
  await page.getByRole('button', { name: 'Back' }).click()
  await expect(entries(page)).toHaveCount(2)
})

test('shows a step of the chain that the user may not see as a placeholder', async ({ page, api }) => {
  api.onQuery('get_history', [handled(2)])
  api.onQuery('get_history_chain', { status: null, changes: [changeOf(1, null, null), changeOf(2, 1, handled(2))] })
  await openHistory(page, api)

  await entries(page).first().getByRole('button', { name: 'Show chain of Changed' }).click()

  await expect(entries(page)).toHaveCount(2)
  await expect(entries(page).first()).toHaveText("A change you don't have access to")
  await expectAccessible(page)
})

test('says so when nothing of a chain can be shown, and goes back', async ({ page, api }) => {
  api.onQuery('get_history', [handled(2)])
  api.onQuery('get_history_chain', { status: null, changes: [] })
  await openHistory(page, api)

  await entries(page).first().getByRole('button', { name: 'Show chain of Changed' }).click()

  await expect(page.getByRole('dialog')).toContainText('No changes of this chain to show.')
  await page.getByRole('button', { name: 'Back' }).click()
  await expect(entries(page)).toHaveCount(1)
})
