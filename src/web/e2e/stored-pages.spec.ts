import type { Page } from '@playwright/test'
import { expect, pageOf, test, withoutStream } from './fixtures'

const user = (name: string) => ({ id: '0199a000-0000-7000-8000-00000000000b', name, roles: ['member' as const] })
const cell = (page: Page, name: string) => page.getByRole('cell', { name, exact: true })

/** Every value in the browser's database, with bytes as text. */
const stored = (page: Page) =>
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

/** Opens a page and waits until it is stored: one entry with its data, and one with what is known about it. */
async function visit(page: Page, url = '/admin/users') {
  await page.goto(url)
  await expect(cell(page, 'bob')).toBeVisible()
  await expect.poll(async () => (await stored(page)).length).toBe(2)
}

test.beforeEach(async ({ page, api }) => {
  // The page reads everything again once it follows the stream, which these tests would have to count.
  await withoutStream(page)
  api.cacheKey('one')
  api.onQuery('list_users', pageOf([user('bob')]))
})

test('shows the page from last time while the request is held back, then the new one', async ({ page, api }) => {
  await visit(page)
  api.onQuery('list_users', pageOf([user('robert')]), { delayMs: 3000 })

  await page.reload()

  await expect(cell(page, 'bob')).toBeVisible({ timeout: 2500 })
  await expect(cell(page, 'robert')).toBeHidden()
  await expect(cell(page, 'robert')).toBeVisible()
  await expect(cell(page, 'bob')).toBeHidden()
})

test('shows an earlier search at once', async ({ page, api }) => {
  await visit(page, '/admin/users?search=bob')
  api.onQuery('list_users', pageOf([user('robert')]), { delayMs: 3000 })

  await page.reload()

  await expect(cell(page, 'bob')).toBeVisible({ timeout: 2500 })
  await expect(cell(page, 'robert')).toBeVisible()
})

test('another key shows nothing of it', async ({ page, api }) => {
  await visit(page)
  api.cacheKey('two')
  api.signInAs({ id: '0199a000-0000-7000-8000-00000000000c', name: 'carol' })
  api.onQuery('list_users', pageOf([user('robert')]), { delayMs: 1500 })

  await page.reload()
  await expect(page.locator('[data-slot="skeleton"]').first()).toBeAttached()

  await expect(cell(page, 'bob')).toBeHidden()
  await expect(cell(page, 'robert')).toBeVisible()
})

test('signing out and in again keeps it', async ({ page, api }) => {
  await visit(page)
  await page.route('**/api/auth/sign-out', (route) => route.fulfill({ status: 204 }))
  await page.getByRole('button', { name: /alice/ }).click()
  await page.getByRole('menuitem', { name: 'Sign out' }).click()
  await page.waitForURL((url) => url.pathname === '/')
  await expect(page.getByRole('heading', { name: 'Projects', level: 1 })).toBeVisible()
  api.onQuery('list_users', pageOf([user('robert')]), { delayMs: 3000 })

  await page.goto('/admin/users')

  await expect(cell(page, 'bob')).toBeVisible({ timeout: 2500 })
  await expect(cell(page, 'robert')).toBeVisible()
})

test('a refused page leaves the screen and the store', async ({ page, api }) => {
  await visit(page)
  api.failQuery('list_users', 403, 'auth.forbidden')

  await page.reload()
  await expect(page.getByText('auth.forbidden').or(page.locator('[data-slot="empty"]')).first()).toBeVisible()
  await expect(cell(page, 'bob')).toBeHidden()
  await expect.poll(() => stored(page)).toEqual([])

  api.onQuery('list_users', pageOf([user('robert')]), { delayMs: 1500 })
  await page.reload()
  await expect(page.locator('[data-slot="skeleton"]').first()).toBeAttached()
  await expect(cell(page, 'bob')).toBeHidden()
  await expect(cell(page, 'robert')).toBeVisible()
})

test('stores nothing readable', async ({ page }) => {
  await visit(page, '/admin/users?search=bob')

  const values = await stored(page)

  expect(values).toHaveLength(2)
  for (const value of values) expect(value).not.toMatch(/bob|list_users/)
})

test('stores nothing without a key', async ({ page, api }) => {
  api.cacheKey(null)

  await page.goto('/admin/users')
  await expect(cell(page, 'bob')).toBeVisible()
  await page.waitForTimeout(1500)

  expect(await stored(page)).toEqual([])
})

test('works when the database cannot be opened', async ({ page }) => {
  await page.addInitScript(() => {
    IDBFactory.prototype.open = () => {
      throw new DOMException('Refused', 'SecurityError')
    }
  })

  await page.goto('/admin/users')

  await expect(cell(page, 'bob')).toBeVisible()
})
