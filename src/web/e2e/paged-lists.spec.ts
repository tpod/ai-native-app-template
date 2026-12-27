import type { Page } from '@playwright/test'
import { expect, pageOf, phone, test, type MockApi } from './fixtures'

const counts = { role: { admin: 1, member: 59, viewer: 0, none: 4 } }

const people = Array.from({ length: 60 }, (_, i) => {
  const number = String(i + 1).padStart(2, '0')
  return { id: `0199a000-0000-7000-8000-0000000000${number}`, name: `user ${number}`, roles: ['member' as const] }
})

/** Answers with the page that was asked for, as the Api does. A search that is not part of any name finds nothing. */
function answerFrom(api: MockApi, all: typeof people, options?: { delayMs: number }) {
  api.onQuery(
    'list_users',
    ({ page, pageSize, search }) => {
      const found = all.filter((user) => user.name.includes(search ?? ''))
      const start = (Number(page) - 1) * Number(pageSize)
      return { items: found.slice(start, start + Number(pageSize)), total: found.length, counts }
    },
    options,
  )
}

const nameCells = (page: Page) => page.locator('tbody tr td:first-child')
const range = (page: Page) => page.getByRole('status').filter({ hasText: / of / })
const search = (page: Page) => page.getByRole('searchbox', { name: 'Search users' })
const pager = (page: Page) => page.getByRole('navigation', { name: 'Pages' })
const next = (page: Page) => pager(page).getByRole('button', { name: 'Next' })

/** How often this page of the list was asked for. Other pages may load ahead of the user. */
const askedFor = (api: MockApi, number: number) => api.inputs('list_users').filter((input) => Number(input.page) === number).length

async function openUsers(page: Page, query = '') {
  await page.goto(`/admin/users${query}`)
  await expect(nameCells(page).first()).toBeVisible()
}

test('pages through the list and keeps the page after a reload', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page)
  await expect(range(page)).toHaveText('1–25 of 60')
  await expect(pager(page)).toContainText('Page 1 of 3')

  await next(page).click()

  await expect(nameCells(page).first()).toHaveText('user 26')
  await expect(page).toHaveURL('/admin/users?page=2')
  await expect(range(page)).toHaveText('26–50 of 60')
  await page.reload()
  await expect(nameCells(page).first()).toHaveText('user 26')

  await pager(page).getByRole('button', { name: 'Previous' }).click()
  await expect(nameCells(page).first()).toHaveText('user 01')
  await expect(page).toHaveURL('/admin/users')
})

test('keeps focus on Next at the last page', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page)

  await next(page).click()
  await expect(nameCells(page).first()).toHaveText('user 26')
  await next(page).click()
  await expect(nameCells(page).first()).toHaveText('user 51')

  await expect(pager(page)).toContainText('Page 3 of 3')
  await expect(next(page)).toBeFocused()
  await expect(next(page)).toHaveAttribute('aria-disabled', 'true')
  await page.keyboard.press('Enter')
  // Once another page has loaded, a request that Enter sent would have been seen.
  await pager(page).getByRole('button', { name: 'Previous' }).click()
  await expect(nameCells(page).first()).toHaveText('user 26')
  expect(new Set(api.inputs('list_users').map((input) => input.page))).toEqual(new Set([1, 2, 3]))
})

test('starts the next page at its top on a phone', async ({ page, api }) => {
  answerFrom(api, people)
  await page.setViewportSize(phone)
  await openUsers(page)
  await next(page).scrollIntoViewIfNeeded()
  await expect(search(page)).not.toBeInViewport()

  await next(page).click()

  await expect(nameCells(page).first()).toHaveText('user 26')
  await expect(search(page)).toBeInViewport({ ratio: 1 })
})

const narrowings: [string, (page: Page) => Promise<void>][] = [
  ['the search', (page) => search(page).fill('user')],
  [
    'a filter',
    async (page) => {
      await page.getByRole('button', { name: 'Role' }).click()
      await page.getByRole('checkbox', { name: 'Member 59' }).click()
    },
  ],
  ['the sort', (page) => page.getByRole('columnheader', { name: 'Name' }).getByRole('button').click()],
]

for (const [what, change] of narrowings) {
  test(`returns to the first page when ${what} changes`, async ({ page, api }) => {
    answerFrom(api, people)
    await openUsers(page, '?page=3')
    await expect(nameCells(page).first()).toHaveText('user 51')

    await change(page)

    await expect(nameCells(page).first()).toHaveText('user 01')
    await expect(page).not.toHaveURL(/page=/)
    // The third page was only asked for as it was: never with the change.
    const third = api.inputs('list_users').filter((input) => Number(input.page) === 3)
    expect(new Set(third.map((input) => JSON.stringify(input))).size).toBe(1)
  })
}

test('asks again after a change to what it shows, and not after another one', async ({ page, api }) => {
  answerFrom(api, people.slice(0, 20))
  await openUsers(page)
  await api.connected()
  await expect.poll(() => api.queried('list_users')).toBe(2) // the first load, and the refetch on connecting

  await api.change('WebhookSubscription', people[0].id)
  await page.waitForTimeout(1000) // longer than changes wait to be merged
  expect(api.queried('list_users')).toBe(2)

  await api.change('User', people[0].id)
  await expect.poll(() => api.queried('list_users')).toBe(3)
})

test('is there at once on the way back, without asking again', async ({ page, api }) => {
  api.onQuery('list_rules', [])
  answerFrom(api, people.slice(0, 20))
  await openUsers(page)
  await api.connected()
  await expect.poll(() => api.queried('list_users')).toBe(2) // the first load, and the refetch on connecting
  await page.getByRole('link', { name: 'Rules' }).click()
  await expect(page.getByRole('heading', { name: 'Business rules', level: 1 })).toBeVisible()

  await page.goBack()

  await expect(page.locator('tbody tr').first()).toBeVisible()
  expect(api.queried('list_users')).toBe(2)
})

test('sends the filter and shows the counts of the server', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page)

  await page.getByRole('button', { name: 'Role' }).click()
  await expect(page.getByRole('checkbox', { name: 'Admin 1' })).toBeVisible()
  await expect(page.getByRole('checkbox', { name: 'Viewer 0' })).toBeVisible()
  await page.getByRole('checkbox', { name: 'No role 4' }).click()

  await expect.poll(() => api.inputs('list_users').at(-1)?.role).toEqual(['none'])
  await expect(page).toHaveURL('/admin/users?role=none')
})

test('sends the sort and keeps the order of the server', async ({ page, api }) => {
  const inServerOrder = ['b', 'a', 'C'].map((name, i) => ({ ...people[i], name }))
  api.onQuery('list_users', pageOf(inServerOrder))
  await openUsers(page)
  const header = page.getByRole('columnheader', { name: 'Name' })

  await header.getByRole('button').click()

  await expect(header).toHaveAttribute('aria-sort', 'ascending')
  await expect.poll(() => api.inputs('list_users').at(-1)).toMatchObject({ sort: 'name', descending: false })
  await expect(nameCells(page)).toHaveText(['b', 'a', 'C'])
})

test('sends one request for a word typed at once', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page)

  await search(page).pressSequentially('user', { delay: 20 })

  const searches = () => [...new Set(api.inputs('list_users').flatMap((input) => input.search ?? []))]
  await expect.poll(() => searches().at(-1)).toBe('user')
  expect(searches()).toEqual(['user'])
})

test('marks the rows as old from the first key of a search', async ({ page, api }) => {
  answerFrom(api, people)
  await page.clock.install()
  await openUsers(page)
  await expect(page.locator('[aria-busy=false]')).toBeVisible()
  await page.clock.pauseAt(Date.now() + 60_000) // the search now waits for as long as the test wants

  await search(page).fill('user')

  await expect(page.locator('[aria-busy=true]')).toBeVisible()
  expect(api.inputs('list_users').filter((input) => input.search)).toEqual([])
})

test('goes to the last page when the page no longer exists', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page, '?page=3')
  await api.connected()
  await expect.poll(() => askedFor(api, 3)).toBe(2) // the first load, and the refetch on connecting

  answerFrom(api, people.slice(0, 50))
  await api.change('User', people[59].id)

  await expect(page).toHaveURL('/admin/users?page=2')
  await expect(pager(page)).toContainText('Page 2 of 2')
  await expect(nameCells(page).first()).toHaveText('user 26')
})

test('keeps the search when it matches nothing, and does not flash the empty list on the way back', async ({ page, api }) => {
  answerFrom(api, people)
  // Straight to the search, so the list without it still has to load.
  await page.goto('/admin/users?search=zzz')
  await expect(page.getByRole('heading', { name: 'No users match' })).toBeVisible()
  await expect(search(page)).toHaveValue('zzz')

  answerFrom(api, people, { delayMs: 1000 })
  const before = api.queried('list_users')
  await page.getByRole('button', { name: 'Clear filters' }).click()

  await expect(search(page)).toBeFocused()
  await expect.poll(() => api.queried('list_users')).toBeGreaterThan(before)
  expect(await page.getByText('No users yet').count()).toBe(0)
  await expect(nameCells(page).first()).toHaveText('user 01')
})

test('keeps the search box when the server stops answering', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page)
  api.failQuery('list_users', 0)

  await search(page).pressSequentially('a')

  await expect(page.getByRole('heading', { name: 'Could not reach the server' })).toBeVisible()
  await expect(search(page)).toBeVisible()
  await expect(search(page)).toBeFocused()
  await expect(search(page)).toHaveValue('a')
})

test('keeps the search box while a search that the server refused is cleared', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page)
  api.failQuery('list_users', 500, 'internal.unexpected')
  await search(page).pressSequentially('a')
  await expect(page.getByRole('alert')).toBeVisible()

  answerFrom(api, people)
  await page.keyboard.press('Backspace')

  await expect(search(page)).toBeFocused()
  await expect(nameCells(page).first()).toHaveText('user 01')
  await expect(search(page)).toBeFocused()
})

test('keeps the search box while it is cleared before the first answer', async ({ page, api }) => {
  answerFrom(api, people, { delayMs: 1500 })
  await page.goto('/admin/users?search=user')
  await expect(search(page)).toHaveValue('user')

  await search(page).fill('')

  await expect(page).toHaveURL('/admin/users')
  await expect(search(page)).toBeFocused()
  await expect(nameCells(page).first()).toHaveText('user 01')
  await expect(search(page)).toBeFocused()
})

test('goes to a page that has come back', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page, '?page=3')
  await api.connected()
  await expect.poll(() => askedFor(api, 3)).toBe(2) // the first load, and the refetch on connecting
  answerFrom(api, people.slice(0, 50))
  await api.change('User', people[59].id)
  await expect(pager(page)).toContainText('Page 2 of 2')

  answerFrom(api, people, { delayMs: 300 })
  await api.change('User', people[59].id)
  await expect(pager(page)).toContainText('Page 2 of 3')
  await next(page).click()

  await expect(nameCells(page).first()).toHaveText('user 51')
  await expect(page).toHaveURL('/admin/users?page=3')
})

test('goes back to the page of an earlier visit, also from a search with fewer pages', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page, '?page=3')
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Users' }).click()
  await expect(nameCells(page).first()).toHaveText('user 01')
  await search(page).fill('user 0')
  await expect(range(page)).toHaveText('1–9 of 9')

  await page.goBack()

  await expect(nameCells(page).first()).toHaveText('user 51')
  await expect(page).toHaveURL('/admin/users?page=3')
})

test('asks for nothing else when a search is typed on a later page', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page, '?page=3')

  await search(page).pressSequentially('user', { delay: 20 })

  await expect(nameCells(page).first()).toHaveText('user 01')
  const searches = api.inputs('list_users').flatMap((input) => (input.search ? `${input.page} ${input.search}` : []))
  // On a slow machine the pause between two keys is long enough for a search of its own.
  expect(searches).toContain('1 user')
  // The page the reader was on. Page 2 may be there: the next page of a list loads ahead.
  expect(searches.filter((asked) => asked.startsWith('3 '))).toEqual([])
})

test('keeps the rows on screen until the last page has loaded', async ({ page, api }) => {
  answerFrom(api, people)
  await openUsers(page, '?page=3')
  await api.connected()
  await expect.poll(() => askedFor(api, 3)).toBe(2) // the first load, and the refetch on connecting

  answerFrom(api, people.slice(0, 50), { delayMs: 1000 })
  await api.change('User', people[59].id)
  await expect.poll(() => askedFor(api, 2)).toBe(1) // once page 3 turned out to be gone

  expect(await nameCells(page).first().textContent({ timeout: 500 })).toBe('user 51')
  await expect(nameCells(page).first()).toHaveText('user 26')
})

test('shows the empty state without a toolbar when there are no users', async ({ page, api }) => {
  answerFrom(api, [])
  await page.goto('/admin/users')

  await expect(page.getByRole('heading', { name: 'No users yet' })).toBeVisible()
  await expect(page.getByRole('searchbox')).toHaveCount(0)
  await expect(pager(page)).toHaveCount(0)
})

test('has a toolbar above ten rows, or when the address holds a filter', async ({ page, api }) => {
  answerFrom(api, people.slice(0, 10))
  await openUsers(page)
  await expect(search(page)).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Role' })).toHaveCount(0)

  await openUsers(page, '?role=member')
  await expect(search(page)).toBeVisible()

  answerFrom(api, people.slice(0, 11))
  await openUsers(page)
  await expect(search(page)).toBeVisible()
})

test('keeps keyboard focus in the list when the next page does not load', async ({ page, api }) => {
  answerFrom(api, people)
  // Without the change stream nothing loads ahead, so the next page is not there yet.
  await page.route('**/api/changes', () => {})
  await openUsers(page)
  await next(page).focus()
  api.failQuery('list_users', 0)

  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'Could not reach the server' })).toBeVisible()

  await expect.poll(() => page.evaluate(() => document.activeElement?.tagName)).not.toBe('BODY')
  const retry = page.getByRole('button', { name: 'Try again' })
  for (let i = 0; i < 8 && !(await retry.evaluate((button) => button === document.activeElement)); i++) await page.keyboard.press('Tab')
  await expect(retry).toBeFocused()
})
