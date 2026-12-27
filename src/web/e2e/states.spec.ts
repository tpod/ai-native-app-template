import type { Page } from '@playwright/test'
import { expect, expectAccessible, pageOf, test, withoutStream } from './fixtures'

const bob = { id: '0199a000-0000-7000-8000-00000000000b', name: 'bob', roles: ['member' as const] }

const skeletons = (page: Page) => page.locator('[data-slot="skeleton"]')
const empty = (page: Page) => page.locator('[data-slot="empty"]')
const bobCell = (page: Page) => page.getByRole('cell', { name: 'bob', exact: true })

test('shows nothing at first, then a skeleton, then the rows', async ({ page, api }) => {
  // Held back until the skeleton is there: how long that takes depends on the machine.
  let answer = () => {}
  const asked = new Promise<void>((resolve) => (answer = resolve))
  api.onQuery('list_users', () => asked.then(() => pageOf([bob])))
  // The page's clock moves only when this test says so: on a busy machine real time runs out before a check comes.
  await page.clock.install({ time: '2026-01-02T12:00:00Z' })
  await page.clock.pauseAt('2026-01-02T12:00:01Z')

  await page.goto('/admin/users')
  // Small steps: the page needs its timers to start, and these must not use up the wait.
  await expect(async () => {
    await page.clock.runFor(10)
    expect(await page.getByRole('heading', { level: 1, name: 'Users' }).isVisible()).toBe(true)
  }).toPass({ intervals: [50] })
  await page.clock.runFor(250)
  await expect(skeletons(page)).toHaveCount(0)
  await page.clock.runFor(100)
  await expect(skeletons(page)).not.toHaveCount(0)

  answer()
  await page.clock.resume()
  await expect(bobCell(page)).toBeVisible()
  await expect(skeletons(page)).toHaveCount(0)
})

test('shows no skeleton for a quick answer', async ({ page, api }) => {
  api.onQuery('list_users', pageOf([bob]))
  await page.addInitScript(() => {
    new MutationObserver(() => {
      if (document.querySelector('[data-slot="skeleton"]')) document.documentElement.dataset.skeletonSeen = 'yes'
    }).observe(document, { childList: true, subtree: true })
  })

  await page.goto('/admin/users')

  await expect(bobCell(page)).toBeVisible()
  await expect(page.locator('html')).not.toHaveAttribute('data-skeleton-seen')
})

test('says loading once to a screen reader', async ({ page, api }) => {
  api.onQuery('list_users', pageOf([bob]), { delayMs: 2000 })

  await page.goto('/admin/users')
  await expect(skeletons(page).first()).toBeAttached()

  await expect(page.getByRole('status').filter({ hasText: 'Loading' })).toHaveCount(1)
  await expect(page.locator('[data-slot="skeleton"]:not([aria-hidden="true"] *)')).toHaveCount(0)
})

test('offers to try again when the server does not answer', async ({ page, api }) => {
  await withoutStream(page)
  api.failQuery('list_users', 0)
  await page.goto('/admin/users')
  await expect(empty(page).getByText('Could not reach the server')).toBeVisible()

  api.onQuery('list_users', pageOf([bob]))
  await page.getByRole('button', { name: 'Try again' }).click()

  await expect(bobCell(page)).toBeVisible()
})

test('says to a screen reader that the server did not answer', async ({ page, api }) => {
  api.failQuery('list_users', 0)

  await page.goto('/admin/users')

  await expect(page.getByRole('status').filter({ hasText: 'Could not reach the server' })).toHaveCount(1)
  await expect(page.getByRole('status').filter({ hasText: 'Loading' })).toHaveCount(0)
})

test('keeps the rows when a refetch fails', async ({ page, api }) => {
  api.onQuery('list_users', pageOf([bob]))
  await page.goto('/admin/users')
  await expect(bobCell(page)).toBeVisible()
  await api.connected()
  // The first load, and the refetch on connecting.
  await expect.poll(() => api.queried('list_users')).toBe(2)

  api.failQuery('list_users', 0)
  await api.change('User', bob.id)

  await expect(page.getByText('Could not reach the server')).toBeVisible()
  await expect(bobCell(page)).toBeVisible()
})

test('shows a problem above the rows when a refetch fails with one', async ({ page, api }) => {
  api.onQuery('list_users', pageOf([bob]))
  await page.goto('/admin/users')
  await expect(bobCell(page)).toBeVisible()
  await api.connected()
  await expect.poll(() => api.queried('list_users')).toBe(2) // the first load, and the refetch on connecting

  api.failQuery('list_users', 500, 'internal.unexpected')
  await api.change('User', bob.id)

  await expect(page.getByRole('alert')).toContainText('internal.unexpected')
  await expect(bobCell(page)).toBeVisible()
})

test('replaces the rows when a refetch is refused', async ({ page, api }) => {
  api.onQuery('list_users', pageOf([bob]))
  await page.goto('/admin/users')
  await expect(bobCell(page)).toBeVisible()
  await api.connected()
  await expect.poll(() => api.queried('list_users')).toBe(2) // the first load, and the refetch on connecting

  api.failQuery('list_users', 403, 'auth.forbidden')
  await api.change('User', bob.id)

  await expect(empty(page).getByText('No access')).toBeVisible()
  await expect(bobCell(page)).toHaveCount(0)
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    for (const [name, open] of [
      ['not found', (page: Page) => page.goto('/nowhere')],
      ['no access', (page: Page) => page.goto('/admin/users')],
      ['no answer', (page: Page) => page.goto('/admin/users')],
    ] as const) {
      test(`uses the common layout for ${name}`, async ({ page, api }) => {
        if (name === 'no access') api.signInAs({ permissions: ['rules.read'] })
        if (name === 'no answer') api.failQuery('list_users', 0)

        await open(page)

        await expect(empty(page)).toBeVisible()
        await expect(page.getByRole('heading', { level: 1 })).toHaveCount(1)
        await expectAccessible(page)
      })
    }
  })
}
