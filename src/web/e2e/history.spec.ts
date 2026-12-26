import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, pageOf, test, type MockApi } from './fixtures'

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
})

/** Answers as the Api does: at most 50, newest first, before the id that was asked for. */
function answerFrom(api: MockApi, total: number) {
  api.onQuery('get_history', ({ beforeId }) => {
    const newest = beforeId ? Number(beforeId) - 1 : total
    return Array.from({ length: Math.min(50, newest) }, (_, i) => entry(newest - i))
  })
}

const entries = (page: Page) => page.getByRole('dialog').locator('ol > li')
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
