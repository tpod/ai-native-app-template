import type { Page } from '@playwright/test'
import { expect, expectAccessible, pageOf, test, withoutStream } from './fixtures'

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

/**
 * Opens a page and waits until it is stored: one entry with its data, and one with what is known about it. Without the
 * stream, because the page reads everything again once it follows that, and a test would have to count the requests.
 */
async function visit(page: Page, url = '/admin/users') {
  await withoutStream(page)
  await page.goto(url)
  await expect(cell(page, 'bob')).toBeVisible()
  await expect.poll(async () => (await stored(page)).length).toBe(2)
}

test.beforeEach(({ api }) => {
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

for (const refused of [false, true]) {
  test(`${refused ? 'a refusal' : 'an answer'} meant for someone who signed in in another tab leaves it alone`, async ({ page, api }) => {
    const signedIn = (name: string) => page.getByRole('button', { name: `Account: ${name}` })
    await visit(page)
    if (refused) api.failQuery('list_users', 403, 'auth.forbidden', { delayMs: 2000 })
    else api.onQuery('list_users', pageOf([user('robert')]), { delayMs: 2000 })
    await page.reload()
    await expect(cell(page, 'bob')).toBeVisible()

    // Both tabs send the same cookie, so the request that is on its way is answered for carol.
    api.signInAs({ id: '0199a000-0000-7000-8000-00000000000c', name: 'carol' })
    api.cacheKey('two')
    await expect(cell(page, 'bob')).toBeHidden()
    await expect(signedIn('carol')).toBeVisible()
    await expect(refused ? page.getByRole('heading', { name: 'No access' }) : cell(page, 'robert')).toBeVisible()
    if (!refused) await expect.poll(async () => (await stored(page)).length).toBe(4)

    api.signInAs({ id: '0199a000-0000-7000-8000-00000000000a', name: 'alice' })
    api.cacheKey('one')
    api.onQuery('list_users', pageOf([user('later')]), { delayMs: 3000 })
    await page.reload()
    await expect(cell(page, 'bob')).toBeVisible({ timeout: 2500 })
    await expect(cell(page, 'later')).toBeVisible()
  })
}

test('signing out and in again keeps it', async ({ page, api }) => {
  await visit(page)
  await page.route('**/api/auth/sign-out', (route) => route.fulfill({ status: 204 }))
  await page.getByRole('button', { name: /alice/ }).click()
  await page.getByRole('menuitem', { name: 'Sign out' }).click()
  await page.waitForURL((url) => url.pathname === '/')
  await expect(page.getByRole('button', { name: 'Account: alice' })).toBeVisible()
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

test.describe('while a page shows what is stored', () => {
  const updating = (page: Page) => page.getByText('Updating…')

  test('says "Updating…" until the answer is there', async ({ page, api }) => {
    await visit(page)
    api.onQuery('list_users', pageOf([user('robert')]), { delayMs: 3000 })

    await page.reload()

    await expect(cell(page, 'bob')).toBeVisible()
    await expect(updating(page)).toBeVisible()
    await expect(cell(page, 'robert')).toBeVisible()
    await expect(updating(page)).toBeHidden()
  })

  test('says nothing during a normal refetch', async ({ page, api }) => {
    await page.goto('/admin/users')
    await api.connected()
    await expect(cell(page, 'bob')).toBeVisible()
    await page.evaluate(() => {
      new MutationObserver(() => {
        if (document.body.textContent?.includes('Updating')) document.documentElement.dataset.updatingSeen = 'yes'
      }).observe(document.body, { childList: true, subtree: true, characterData: true })
    })
    api.onQuery('list_users', pageOf([user('robert')]), { delayMs: 500 })

    await api.change('User', user('bob').id)

    await expect(cell(page, 'robert')).toBeVisible()
    await expect(page.locator('html')).not.toHaveAttribute('data-updating-seen')
  })

  test('keeps the data when there is no answer, with the error and its age', async ({ page, api }) => {
    await visit(page)
    api.failQuery('list_users', 0)

    await page.reload()

    await expect(page.getByText('Could not reach the server')).toBeVisible()
    await expect(cell(page, 'bob')).toBeVisible()
    await expect(page.getByText(/^From \d+ seconds? ago$/)).toBeVisible()
    await expect(updating(page)).toBeHidden()

    api.onQuery('list_users', pageOf([user('robert')]))
    await page.getByRole('button', { name: 'Try again' }).click()
    await expect(cell(page, 'robert')).toBeVisible()
    await expect(page.getByText('Could not reach the server')).toBeHidden()
    await expect(page.getByText(/^From/)).toBeHidden()
  })

  for (const colorScheme of ['light', 'dark'] as const) {
    test(`is accessible in the ${colorScheme} theme`, async ({ page, api }) => {
      // The check waits for every animation to end, and a spinner turns for as long as it shows.
      await page.emulateMedia({ colorScheme, reducedMotion: 'reduce' })
      await visit(page)
      api.onQuery('list_users', pageOf([user('bob')]), { delayMs: 10_000 })

      await page.reload()
      await expect(updating(page)).toBeVisible()

      await expectAccessible(page)
      await expect(updating(page)).toBeVisible()
    })
  }

  test('does not highlight rows that changed since the last visit', async ({ page, api }) => {
    await page.addInitScript(() => {
      new MutationObserver(() => {
        if (document.querySelector('tr[data-marked]')) document.documentElement.dataset.markSeen = 'yes'
      }).observe(document, { subtree: true, childList: true, attributes: true, attributeFilter: ['data-marked'] })
    })
    const webhook = (host: string) => ({
      id: '0199a000-0000-7000-8000-0000000000ab',
      url: `https://${host}.example.com/`,
      events: ['*'],
      createdAt: '2026-01-02T03:04:05Z',
    })
    api.onQuery('list_webhook_subscriptions', [webhook('old')])
    await visit(page)
    await page.goto('/admin/webhooks')
    await expect(page.getByText('old.example.com')).toBeVisible()
    await expect.poll(async () => (await stored(page)).length).toBe(4)

    api.onQuery('list_users', pageOf([user('robert')]), { delayMs: 1500 })
    api.onQuery('list_webhook_subscriptions', [webhook('new')], { delayMs: 1500 })
    await page.reload()
    await expect(page.getByText('old.example.com')).toBeVisible()
    await expect(page.getByText('new.example.com')).toBeVisible()
    await expect(page.locator('html')).not.toHaveAttribute('data-mark-seen')

    await page.goto('/admin/users')
    await expect(cell(page, 'bob')).toBeVisible()
    await expect(cell(page, 'robert')).toBeVisible()
    await expect(page.locator('html')).not.toHaveAttribute('data-mark-seen')
  })

  test('does not leave a page of the list on old numbers', async ({ page, api }) => {
    const third = (name: string, total: number) => ({ items: total > 50 ? [user(name)] : [], total, counts: null })
    api.onQuery('list_users', third('bob', 51))
    await visit(page, '/admin/users?page=3')
    // The same page is asked for again after the list got shorter, and that answer is stored.
    api.onQuery('list_users', ({ page: asked }) => (asked === 3 ? third('bob', 50) : { ...third('bob', 50), items: [user('second')] }))
    await page.reload()
    await expect(page).toHaveURL('/admin/users?page=2')
    await expect.poll(async () => (await stored(page)).length).toBe(4)

    api.onQuery('list_users', third('robert', 51), { delayMs: 1500 })
    await page.goto('/admin/users?page=3')
    await expect(cell(page, 'robert')).toBeVisible()

    await expect(page).toHaveURL('/admin/users?page=3')
  })
})

test('loads what was viewed last, so it opens at once', async ({ page, api }) => {
  // The menu loads the whole list by itself, but not a search. A short list has no search.
  const list = (name: string) => ({ ...pageOf([user(name)]), total: 20 })
  const searches = () => api.inputs('list_users').filter(({ search }) => search === 'bob').length
  api.onQuery('list_rules', [])
  api.onQuery('list_users', list('bob'))
  await page.goto('/admin/users?search=bob')
  await expect(cell(page, 'bob')).toBeVisible()
  await expect.poll(async () => (await stored(page)).length).toBe(2)
  await api.connected()
  await expect.poll(searches).toBe(2) // the first load, and the refetch on connecting

  api.onQuery('list_users', list('robert'))
  await page.goto('/rules')
  await expect.poll(searches).toBe(3)
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Users' }).click()
  await expect(cell(page, 'robert')).toBeVisible()
  api.onQuery('list_users', list('asked again'))
  await page.getByRole('searchbox', { name: 'Search users' }).fill('bob')

  await expect(page).toHaveURL(/search=bob/)
  await expect(cell(page, 'robert')).toBeVisible()
  await expect(page.getByText('Updating…')).toBeHidden()
  // Long enough for a request to have gone out.
  await page.waitForTimeout(500)
  expect(searches()).toBe(3)
})

test('deletes what nobody viewed for a week, also without the change stream', async ({ page, api }) => {
  api.onQuery('list_rules', [])
  await visit(page)
  const id = await page.evaluate(
    () =>
      new Promise<string>((resolve) => {
        indexedDB.open('app-cache').onsuccess = function () {
          const db = this.result
          const transaction = db.transaction('info', 'readwrite')
          const infos = transaction.objectStore('info')
          infos.getAll().onsuccess = function () {
            const [info] = this.result as { id: string }[]
            infos.put({ ...info, viewedAt: 1 })
            transaction.oncomplete = () => {
              db.close()
              resolve(info.id)
            }
          }
        }
      }),
  )
  const found = async () => (await stored(page)).filter((row) => row.includes(id)).length
  expect(await found()).toBe(2)

  await page.goto('/rules')

  await expect.poll(found).toBe(0)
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
