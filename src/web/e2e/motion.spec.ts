import type { Page } from '@playwright/test'
import type { QueryName } from '@/api/actions'
import { expect, expectAccessible, pageOf, test, type MockApi } from './fixtures'

const bob = { id: '0199a000-0000-7000-8000-00000000000b', name: 'bob', roles: ['member' as const] }
const carol = { id: '0199a000-0000-7000-8000-00000000000c', name: 'carol', roles: ['member' as const] }
const promoted = <T extends typeof bob>(user: T) => ({ ...user, roles: ['admin' as const] })

const rule = (id: string, statement: string) => ({
  id,
  strength: 'hard' as const,
  statement,
  owner: 'IT',
  topic: { id: 'users', label: 'Users' },
  validFrom: '2026-01-01T00:00:00Z',
  validTo: null,
  inForce: true,
  sources: [],
  actions: ['grant_role'],
  settings: [],
  concernsMe: true,
})
const firstRule = rule('user.first', 'The first rule.')
const secondRule = rule('user.second', 'The second rule.')

const webhook = (letter: string) => ({
  id: `0199a000-0000-7000-8000-0000000000${letter}${letter}`,
  url: `https://${letter}.example.com/hook`,
  events: ['user.registered'],
  createdAt: '2026-01-01T00:00:00Z',
})

/** One page of a list that is long enough to have a search. */
const longPageOf = <T>(items: T[]) => ({ ...pageOf(items), total: 20 })

const marked = (page: Page) => page.locator('tr[data-marked]')

/** Opens a page and waits until it follows the change stream, so that the next answer counts as a change. */
async function follow(page: Page, api: MockApi, path: string, query: QueryName) {
  await page.goto(path)
  await api.connected()
  // The first load, and the refetch on connecting. After that, the next page may load ahead.
  await expect.poll(() => api.queried(query)).toBeGreaterThanOrEqual(2)
  await expect(page.locator('tbody tr').first()).toBeVisible()
}

type Recorder = { marks: string[][] }

/** Records the first cell of every marked row, each time that changes. A check from outside can miss a short mark. */
async function recordMarks(page: Page) {
  await page.addInitScript(() => {
    const recorder = window as unknown as Recorder
    recorder.marks = []
    new MutationObserver(() => {
      const names = Array.from(document.querySelectorAll('tr[data-marked]'), (row) => row.querySelector('td')?.textContent ?? '')
      if (names.length > 0) recorder.marks.push(names)
    }).observe(document, { subtree: true, childList: true, attributes: true, attributeFilter: ['data-marked'] })
  })
}

const marksSoFar = (page: Page) => page.evaluate(() => (window as unknown as Recorder).marks)

test('highlights a user that another user changed, then lets it fade', async ({ page, api }) => {
  api.onQuery('list_users', pageOf([bob, carol]))
  await follow(page, api, '/admin/users', 'list_users')

  api.onQuery('list_users', pageOf([promoted(bob), carol]))
  await api.change('User', bob.id)

  await expect(marked(page)).toHaveCount(1)
  await expect(marked(page)).toContainText('bob')
  await expect(marked(page)).toHaveCount(0)
})

test('highlights only the new row', async ({ page, api }) => {
  api.onQuery('list_webhook_subscriptions', [webhook('b'), webhook('c')])
  await follow(page, api, '/admin/webhooks', 'list_webhook_subscriptions')

  api.onQuery('list_webhook_subscriptions', [webhook('a'), webhook('b'), webhook('c')])
  await api.change('WebhookSubscription', webhook('a').id)

  await expect(marked(page)).toHaveCount(1)
  await expect(marked(page)).toContainText(webhook('a').url)
})

test('does not highlight the first load, a sort, a filter or a search', async ({ page, api }) => {
  await recordMarks(page)
  api.onQuery('list_rules', [firstRule, secondRule])
  await follow(page, api, '/rules?search=rule', 'list_rules') // a short list has a search only when one is in use
  const rows = page.locator('tbody tr')

  await page.getByRole('button', { name: 'Rule', exact: true }).click()
  await expect(page.getByRole('columnheader', { name: 'Rule', exact: true })).toHaveAttribute('aria-sort', 'ascending')
  const search = page.getByRole('searchbox', { name: 'Search rules' })
  await search.fill('second')
  await expect(rows).toHaveCount(1)
  await search.fill('')
  await expect(rows).toHaveCount(2)
  await page.getByRole('button', { name: 'If broken' }).and(page.locator('[aria-haspopup=dialog]')).click()
  await page.getByRole('checkbox', { name: 'Blocked' }).click()
  await expect(page).toHaveURL(/strength=hard/)

  expect(await marksSoFar(page)).toEqual([])
})

test('does not highlight a row again when a search is cleared', async ({ page, api }) => {
  await recordMarks(page)
  api.onQuery('list_rules', [firstRule, secondRule])
  await follow(page, api, '/rules?search=rule', 'list_rules')
  api.onQuery('list_rules', [{ ...firstRule, owner: 'HR' }, secondRule])
  await api.reset() // rules are not in the change stream
  await expect(marked(page)).toHaveCount(1)
  await expect(marked(page)).toHaveCount(0)
  const before = await marksSoFar(page)
  const rows = page.locator('tbody tr')

  const search = page.getByRole('searchbox', { name: 'Search rules' })
  await search.fill('second')
  await expect(rows).toHaveCount(1)
  await search.fill('')
  await expect(rows).toHaveCount(2)

  expect(await marksSoFar(page)).toEqual(before)
})

test('does not highlight the rows of another page', async ({ page, api }) => {
  await recordMarks(page)
  const people = Array.from({ length: 60 }, (_, i) => ({ ...bob, id: `0199a000-0000-7000-8000-0000000000${i + 10}`, name: `user ${i + 10}` }))
  api.onQuery('list_users', (input) => {
    const start = (Number(input.page) - 1) * 25
    return { items: people.slice(start, start + 25), total: people.length, counts: null }
  })
  await follow(page, api, '/admin/users', 'list_users')
  const pager = page.getByRole('navigation', { name: 'Pages' })

  await pager.getByRole('button', { name: 'Next' }).click()
  await expect(page.getByRole('cell', { name: 'user 35', exact: true })).toBeVisible()
  await pager.getByRole('button', { name: 'Previous' }).click()
  await expect(page.getByRole('cell', { name: 'user 10', exact: true })).toBeVisible()

  expect(await marksSoFar(page)).toEqual([])
})

test('lets each row fade by its own change', async ({ page, api }) => {
  await recordMarks(page)
  api.onQuery('list_users', pageOf([bob, carol]))
  await follow(page, api, '/admin/users', 'list_users')

  api.onQuery('list_users', pageOf([promoted(bob), carol]))
  await api.change('User', bob.id)
  await expect(marked(page)).toHaveCount(1)
  await page.waitForTimeout(700)
  api.onQuery('list_users', pageOf([promoted(bob), promoted(carol)]))
  await api.change('User', carol.id)

  await expect.poll(() => marksSoFar(page)).toContainEqual(['carol'])
  await expect(marked(page)).toHaveCount(0)
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    test('a highlighted row is readable', async ({ page, api }) => {
      // The check takes longer than the four seconds that a row stays marked.
      await page.addInitScript(() => {
        const original = window.setTimeout
        window.setTimeout = ((run: () => void, ms?: number) => original(run, ms === 4000 ? 60_000 : ms)) as typeof window.setTimeout
      })
      api.onQuery('list_users', pageOf([bob, { ...carol, roles: [] }]))
      await follow(page, api, '/admin/users', 'list_users')

      api.onQuery('list_users', pageOf([{ ...bob, roles: [] }, promoted(carol)]))
      await api.change('User', bob.id)

      await expect(marked(page)).toHaveCount(2)
      await expectAccessible(page)
      await expect(marked(page)).toHaveCount(2)
    })
  })
}

/** Counts how often the content of a query starts to fade in. */
async function countFades(page: Page) {
  await page.addInitScript(() => {
    const counter = window as unknown as { fades: number }
    counter.fades = 0
    document.addEventListener('animationstart', (event) => {
      if ((event.target as Element).matches('[data-slot="query-content"]')) counter.fades++
    })
  })
  return () => page.evaluate(() => (window as unknown as { fades: number }).fades)
}

test('fades content in after a skeleton, once', async ({ page, api }) => {
  const fades = await countFades(page)
  api.onQuery('list_users', pageOf([bob, carol]), { delayMs: 1000 })
  await follow(page, api, '/admin/users', 'list_users')
  await expect.poll(fades).toBe(1)

  api.onQuery('list_users', pageOf([bob]))
  await api.change('User', carol.id)
  await expect(page.locator('tbody tr')).toHaveCount(1)

  expect(await fades()).toBe(1)
})

test('does not fade a quick answer or a page from the cache', async ({ page, api }) => {
  const fades = await countFades(page)
  api.onQuery('list_users', pageOf([bob]))
  api.onQuery('list_rules', [firstRule])
  await follow(page, api, '/admin/users', 'list_users')
  const nav = page.getByRole('navigation', { name: 'Main' })

  await nav.getByRole('link', { name: 'Rules' }).click()
  await expect(page.getByText(firstRule.statement)).toBeVisible()
  await nav.getByRole('link', { name: 'Users' }).click()
  await expect(page.getByRole('cell', { name: 'bob', exact: true })).toBeVisible()

  expect(await fades()).toBe(0)
})

test.describe('with reduced motion', () => {
  test.use({ contextOptions: { reducedMotion: 'reduce' } })

  test('switches movement off, and keeps the highlight', async ({ page, api }) => {
    api.onQuery('list_users', pageOf([bob, carol]))
    api.onAction('grant_role')
    await follow(page, api, '/admin/users', 'list_users')

    await page.getByRole('button', { name: 'Actions for bob' }).click()
    await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
    const dialog = page.getByRole('dialog')
    await expect(dialog).toBeVisible()
    const seconds = await dialog.evaluate((element) => parseFloat(getComputedStyle(element).animationDuration))
    expect(seconds).toBeLessThanOrEqual(0.001)
    await page.keyboard.press('Escape')
    await expect(dialog).toHaveCount(0)

    api.onQuery('list_users', pageOf([promoted(bob), carol]))
    await api.change('User', bob.id)
    await expect(marked(page)).toHaveCount(1)
    const colours = await page.locator('tbody tr').evaluateAll((rows) => rows.map((row) => getComputedStyle(row).backgroundColor))
    expect(new Set(colours).size).toBe(2)
    await expect(marked(page)).toHaveCount(0)
  })
})

test('does not highlight an old change again when a search is cleared on a paged list', async ({ page, api }) => {
  await recordMarks(page)
  let users: { id: string; name: string; roles: ('member' | 'admin')[] }[] = [bob, carol]
  api.onQuery('list_users', ({ search }) => (search ? pageOf : longPageOf)(users.filter((user) => user.name.includes(search ?? ''))))
  await follow(page, api, '/admin/users', 'list_users')
  const rows = page.locator('tbody tr')
  const search = page.getByRole('searchbox', { name: 'Search users' })
  await search.fill('bob')
  await expect(rows).toHaveCount(1)

  users = [promoted(bob), carol]
  await api.change('User', bob.id)
  await expect(marked(page)).toHaveCount(1)
  await expect(marked(page)).toHaveCount(0)
  const before = await marksSoFar(page)
  await search.fill('')
  await expect(rows).toHaveCount(2)
  // First the rows from the cache, where bob is still a member, then the new ones.
  await expect(rows.filter({ hasText: 'bob' })).toContainText('Admin')
  expect(await marksSoFar(page)).toEqual(before)

  // From here on, a change counts again.
  users = [promoted(bob), promoted(carol)]
  await api.change('User', carol.id)
  await expect(marked(page)).toContainText('carol')
})

test('does not highlight an old change when a search that failed is cleared', async ({ page, api }) => {
  await recordMarks(page)
  api.onQuery('list_users', longPageOf([bob, carol]))
  await follow(page, api, '/admin/users', 'list_users')
  const search = page.getByRole('searchbox', { name: 'Search users' })
  api.failQuery('list_users', 422, 'validation.failed')
  await search.fill('bob')
  await expect(page.getByText('Failed with 422')).toBeVisible()

  const asked = api.queried('list_users')
  await api.change('User', bob.id)
  await expect.poll(() => api.queried('list_users')).toBeGreaterThan(asked) // the change has reached the page
  await expect(page.getByText('Failed with 422')).toBeVisible()
  api.onQuery('list_users', longPageOf([promoted(bob), carol]))
  await search.fill('')
  // First the rows from the cache, where bob is still a member, then the new ones.
  await expect(page.locator('tbody tr').filter({ hasText: 'bob' })).toContainText('Admin')
  expect(await marksSoFar(page)).toEqual([])

  // From here on, a change counts again.
  api.onQuery('list_users', longPageOf([promoted(bob), promoted(carol)]))
  await api.change('User', carol.id)
  await expect(marked(page)).toContainText('carol')
})
