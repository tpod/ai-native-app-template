import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, stored, test, withoutStream, type MockApi } from './fixtures'

type Entry = QueryResult<'list_activity'>[number]

const bobId = '0199a000-0000-7000-8000-00000000000b'
const bob = { id: bobId, name: 'bob', roles: ['member' as const] }

const entry = (n: number, over: Partial<Entry> = {}, change: Partial<Entry['change']> = {}): Entry => ({
  aggregateType: 'User',
  aggregateId: bobId,
  recordName: 'bob',
  ...over,
  change: {
    id: n,
    occurredAt: new Date().toISOString(),
    eventType: 'user.role_granted',
    eventVersion: 1,
    payload: { userId: bobId, role: 'viewer' },
    action: 'grant_role',
    channel: 'mcp',
    client: 'helper',
    executionId: '0199a000-0000-7000-8000-0000000000e1',
    userId: '0199a000-0000-7000-8000-00000000000c',
    userName: 'carol',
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
    chainUnfinished: 0,
    ...change,
  },
})

const rows = (page: Page) => page.getByRole('list', { name: 'Changes' }).locator('> li')

async function open(page: Page, api: MockApi, entries: Entry[], query = '') {
  api.onQuery('list_activity', entries)
  await page.goto(`/activity${query}`)
  await expect(rows(page).first()).toBeVisible()
}

for (const colorScheme of ['light', 'dark'] as const) {
  test(`says what changed, on which record and by whom, in ${colorScheme}`, async ({ page, api }) => {
    await page.emulateMedia({ colorScheme })
    const webhook = { aggregateType: 'WebhookSubscription', aggregateId: 'w1', recordName: null }

    await open(page, api, [entry(2), entry(1, webhook, { eventType: 'webhook_subscription.deleted', channel: 'in_process', client: null, userName: null })])

    await expect(rows(page).first()).toContainText('Role granted')
    await expect(rows(page).first()).toContainText('User bob')
    await expect(rows(page).first()).toContainText('carol · AI agent (helper)')
    await expect(rows(page).last()).toContainText('Webhook')
    await expect(rows(page).last()).toContainText('The system')
    await expectAccessible(page)
    await page.setViewportSize(phone)
    await expectNoSidewaysScroll(page)
  })
}

test('names a connected agent and whom it works for', async ({ page, api }) => {
  await open(page, api, [entry(1, {}, { agentName: 'Claude Code on laptop', userName: 'Simon' })])

  await expect(rows(page).first()).toContainText('Claude Code on laptop, for Simon')
})

test('filters by who, by type and by person, and keeps that in the address', async ({ page, api }) => {
  await open(page, api, [entry(1)])
  expect(api.inputs('list_activity')[0]).toEqual({ limit: 50 })

  await page.getByRole('button', { name: 'Made by' }).click()
  await page.getByRole('checkbox', { name: 'An AI agent' }).click()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await page.getByRole('button', { name: 'Type' }).click()
  await page.getByRole('checkbox', { name: 'User' }).click()
  await page.keyboard.press('Escape')
  await page.getByRole('searchbox', { name: 'Search by person' }).fill('car')

  await expect.poll(() => api.inputs('list_activity').at(-1)).toEqual({ limit: 50, madeBy: ['agent'], aggregateType: ['User'], userName: 'car' })
  await expect(page).toHaveURL('/activity?madeBy=agent&type=User&search=car')

  api.onQuery('list_activity', [])
  await page.reload()
  await page.getByRole('button', { name: 'Clear filters' }).click()
  await expect(page.getByRole('heading', { name: 'No changes yet' })).toBeVisible()
})

test('offers only the types the user may read', async ({ page, api }) => {
  api.signInAs({ permissions: ['history.read', 'users.read'] })
  await open(page, api, [entry(1)])

  await page.getByRole('button', { name: 'Type' }).click()

  // Whoever may read users may also read the agents that work for them.
  await expect(page.getByRole('checkbox')).toHaveCount(2)
  await expect(page.getByRole('checkbox', { name: 'User' })).toBeVisible()
  await expect(page.getByRole('checkbox', { name: 'Agent' })).toBeVisible()
})

test('loads older changes from the last one on, and tries again when that fails', async ({ page, api }) => {
  await open(page, api, Array.from({ length: 50 }, (_, i) => entry(100 - i)))
  await api.connected()
  await expect.poll(() => api.queried('list_activity')).toBe(2) // the first load, and the refetch on connecting
  api.failQuery('list_activity', 0)
  await page.getByRole('button', { name: 'Load more' }).click()
  await expect(page.getByText('Could not reach the server')).toBeVisible()
  await expect(rows(page)).toHaveCount(50)

  api.onQuery('list_activity', [entry(50)])
  await page.getByRole('button', { name: 'Try again' }).click()

  await expect(rows(page)).toHaveCount(51)
  expect(api.inputs('list_activity').at(-1)?.beforeId).toBe(51)
  await expect(page.getByRole('button', { name: 'Load more' })).toHaveCount(0)
})

test('loads nothing older onto entries from the last visit', async ({ page, api }) => {
  const entries = (last: number) => Array.from({ length: 50 }, (_, i) => entry(last - i))
  const loadMore = page.getByRole('button', { name: 'Load more' })
  await withoutStream(page)
  api.cacheKey('one')
  await open(page, api, entries(100))
  await expect(loadMore).toBeVisible()
  await expect.poll(async () => (await stored(page)).length).toBe(2)

  api.failQuery('list_activity', 0, undefined, { delayMs: 3000 })
  await page.reload()
  await expect(page.getByText('Updating…')).toBeVisible()
  await expect(rows(page)).toHaveCount(50)
  await expect(loadMore).toHaveCount(0)

  // They stay on screen, and are still from the last visit, while the answer to another question loads.
  await page.getByRole('searchbox').fill('carol')
  await expect(page.locator('[aria-busy="true"]')).toBeVisible()
  await expect.poll(() => api.inputs('list_activity').at(-1)?.userName).toBe('carol')
  await expect(page.getByText('Updating…')).toBeVisible({ timeout: 500 })
  await expect(loadMore).toHaveCount(0, { timeout: 500 })
  await page.getByRole('searchbox').fill('')
  await expect(page.getByText('Could not reach the server')).toBeVisible()
  await expect(page.getByText('Updating…')).toBeHidden()
  await expect(loadMore).toHaveCount(0)

  api.onQuery('list_activity', entries(120))
  await page.getByRole('button', { name: 'Try again' }).click()
  await expect(loadMore).toBeVisible()
  await expect(rows(page)).toHaveCount(50)
})

test('shows a change to any record as it happens', async ({ page, api }) => {
  await open(page, api, [entry(1)])
  await api.connected()
  await expect.poll(() => api.queried('list_activity')).toBe(2)

  api.onQuery('list_activity', [entry(2, { aggregateType: 'Invoice', recordName: 'No. 7' }), entry(1)])
  await api.change('Invoice', 'i1')

  await expect(rows(page)).toHaveCount(2)
  await expect(rows(page).first()).toContainText('Invoice No. 7')
})

test('is not in the menu without the permission', async ({ page, api }) => {
  api.signInAs({ permissions: ['users.read'] })
  await page.goto('/activity')

  await expect(page.getByText('No access')).toBeVisible()
  await expect(page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Activity' })).toHaveCount(0)
})

test.describe('a highlighted row', () => {
  const marked = (page: Page) => page.locator('tr[data-marked]')

  async function changeBob(page: Page, api: MockApi) {
    api.onQuery('list_users', pageOf([bob]))
    await page.goto('/admin/users')
    await api.connected()
    await expect.poll(() => api.queried('list_users')).toBe(2)
    api.onQuery('list_users', pageOf([{ ...bob, roles: ['admin'] }]))
    await api.change('User', bobId)
  }

  test('says who changed it', async ({ page, api }) => {
    api.onQuery('list_activity', [entry(1)])

    await changeBob(page, api)

    await expect(marked(page)).toContainText("carol's agent")
    expect(api.inputs('list_activity')).toEqual([{ aggregateType: ['User'], limit: 50 }])
    await expect(page.getByText("carol's agent")).toHaveCount(0)
  })

  test('has no name when who made this change is not known', async ({ page, api }) => {
    api.onQuery('list_activity', [entry(1)])
    await changeBob(page, api)
    await expect(marked(page)).toContainText("carol's agent")
    await expect(marked(page)).toHaveCount(0)

    api.failQuery('list_activity', 500, 'internal.unexpected')
    api.onQuery('list_users', pageOf([{ ...bob, roles: ['viewer'] }]))
    await api.change('User', bobId)

    await expect(marked(page)).toHaveCount(1)
    expect(await marked(page).textContent()).not.toContain('carol')
  })

  test('has no name for a user who may not read history', async ({ page, api }) => {
    api.signInAs({ permissions: ['users.read'] })

    await changeBob(page, api)

    await expect(marked(page)).toHaveCount(1)
    await page.waitForTimeout(300)
    expect(api.queried('list_activity')).toBe(0)
  })
})
