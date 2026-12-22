import type { Page } from '@playwright/test'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, test, type MockApi } from './fixtures'

const people = [
  { id: '0199a000-0000-7000-8000-00000000000a', name: 'alice', roles: ['admin' as const] },
  { id: '0199a000-0000-7000-8000-00000000000b', name: 'bob', roles: ['member' as const] },
  { id: '0199a000-0000-7000-8000-00000000000c', name: 'carol', roles: [] },
]

const nameCells = (page: Page) => page.locator('tbody tr td:first-child')
const shown = (page: Page) => page.getByRole('status').filter({ hasText: / of / })
const search = (page: Page) => page.getByRole('searchbox', { name: 'Search users' })

async function openUsers(page: Page, api: MockApi, query = '') {
  api.onQuery('list_users', pageOf(people))
  await page.goto(`/admin/users${query}`)
  await expect(nameCells(page).first()).toBeVisible()
}

test('filters by the options of one filter, and counts them', async ({ page, api }) => {
  await openUsers(page, api)

  await page.getByRole('button', { name: 'Role' }).click()
  const options = page.getByRole('dialog')
  await expect(options.getByRole('checkbox', { name: 'Admin 1' })).toBeVisible()
  await expect(options.getByRole('checkbox', { name: 'Viewer 0' })).toBeVisible()
  await options.getByRole('checkbox', { name: 'Member 1' }).click()
  await options.getByRole('checkbox', { name: 'No role 1' }).click()

  await expect(page).toHaveURL(/role=member%2Cnone$/)
  await expect(nameCells(page)).toHaveText(['bob', 'carol'])
  await expect(shown(page)).toHaveText('2 of 3')
})

test('keeps search, filters and sort after a reload', async ({ page, api }) => {
  await openUsers(page, api, '?search=o&role=member,none&sort=-name')

  await page.reload()

  await expect(search(page)).toHaveValue('o')
  await expect(nameCells(page)).toHaveText(['carol', 'bob'])
})

test('says that nothing matches, and clears the filters', async ({ page, api }) => {
  await openUsers(page, api)

  await search(page).fill('zzz')
  await expect(page.getByRole('heading', { name: 'No users match' })).toBeVisible()
  await page.getByRole('button', { name: 'Clear filters' }).click()

  await expect(nameCells(page)).toHaveCount(3)
  await expect(search(page)).toBeFocused()
  await expect(page).toHaveURL('/admin/users')
})

test('sorts ascending, descending and back to the default', async ({ page, api }) => {
  await openUsers(page, api)
  const header = page.getByRole('columnheader', { name: 'Name' })
  const sortButton = header.getByRole('button')

  await sortButton.click()
  await expect(header).toHaveAttribute('aria-sort', 'ascending')
  await expect(page).toHaveURL(/sort=name$/)
  await sortButton.click()
  await expect(header).toHaveAttribute('aria-sort', 'descending')
  await expect(nameCells(page)).toHaveText(['carol', 'bob', 'alice'])
  await sortButton.click()

  await expect(header).not.toHaveAttribute('aria-sort')
  await expect(page).toHaveURL('/admin/users')
})

test('remembers a hidden column, and never hides the first one', async ({ page, api }) => {
  api.onQuery('list_webhook_subscriptions', [
    { id: people[0].id, url: 'https://hooks.example.com/a', events: ['*'], createdAt: '2026-01-02T03:04:05Z' },
  ])
  await page.goto('/admin/webhooks')

  await page.getByRole('button', { name: 'Columns' }).click()
  await expect(page.getByRole('menuitemcheckbox', { name: 'URL' })).toHaveCount(0)
  await page.getByRole('menuitemcheckbox', { name: 'Events' }).click()
  await page.reload()

  await expect(page.getByRole('cell', { name: 'https://hooks.example.com/a', exact: true })).toBeVisible()
  await expect(page.getByRole('columnheader', { name: 'Events' })).toHaveCount(0)
})

test('shows the whole value of a shortened cell when it gets focus', async ({ page, api }) => {
  const url = `https://hooks.example.com/${'a'.repeat(120)}`
  api.onQuery('list_webhook_subscriptions', [{ id: people[0].id, url, events: ['*'], createdAt: '2026-01-02T03:04:05Z' }])
  await page.goto('/admin/webhooks')

  await page.getByRole('cell', { name: url, exact: true }).getByText(url).focus()
  await expect(page.getByRole('tooltip', { name: url })).toBeVisible()
  await page.getByRole('cell').getByText(/ago$/).focus()

  const exact = await page.evaluate(() => new Date('2026-01-02T03:04:05Z').toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'medium' }))
  await expect(page.getByRole('tooltip', { name: exact })).toBeVisible()
})

test('keeps what is searched among webhooks out of the address', async ({ page, api }) => {
  const webhook = (n: number, url: string) => ({ id: `0199a000-0000-7000-8000-0000000000d${n}`, url, events: ['*'], createdAt: '2026-01-02T03:04:05Z' })
  api.onQuery('list_webhook_subscriptions', [webhook(1, 'https://a.example.com/key-1'), webhook(2, 'https://b.example.com/key-2')])
  await page.goto('/admin/webhooks')

  await page.getByRole('searchbox', { name: 'Search webhooks' }).fill('key-2')

  await expect(page.getByText('1 of 2')).toBeVisible()
  await expect(page).toHaveURL('/admin/webhooks')
  await page.getByRole('button', { name: 'Reset' }).click()
  await expect(page.getByText('2 of 2')).toBeVisible()
})

test('works with the keyboard', async ({ page, api }) => {
  await openUsers(page, api)
  const role = page.getByRole('button', { name: 'Role' })

  await role.focus()
  await page.keyboard.press('Enter')
  await expect(page.getByRole('dialog').getByRole('checkbox').first()).toBeFocused()
  await page.keyboard.press('Space')
  await page.keyboard.press('Escape')

  await expect(role).toBeFocused()
  await expect(page).toHaveURL(/role=admin/)
})

for (const colorScheme of ['light', 'dark'] as const) {
  test(`fits a phone in ${colorScheme}`, async ({ page, api }) => {
    await page.emulateMedia({ colorScheme })
    await page.setViewportSize(phone)
    await openUsers(page, api)

    await expect(search(page)).toBeVisible()
    await expect(page.getByRole('button', { name: 'Role' })).toBeVisible()
    await expect(page.getByRole('columnheader', { name: 'Name' }).getByRole('button')).toBeVisible()
    await expectNoSidewaysScroll(page)
    await expectAccessible(page)
  })
}

test('finds a rule by its id and its source', async ({ page, api }) => {
  api.onQuery('list_rules', [
    {
      id: 'user.two_admins',
      strength: 'soft',
      statement: 'At least two people are administrators.',
      owner: 'IT',
      validFrom: '2026-01-01T00:00:00Z',
      validTo: null,
      inForce: true,
      sources: [{ type: 'internal_decision', weight: 'binding', reference: 'Access policy, section 2', establishes: 'Two.', link: null }],
      actions: ['revoke_role'],
    },
    {
      id: 'user.no_self_grant',
      strength: 'hard',
      statement: 'Nobody grants a role to themselves.',
      owner: 'IT',
      validFrom: '2026-01-01T00:00:00Z',
      validTo: null,
      inForce: true,
      sources: [{ type: 'internal_decision', weight: 'binding', reference: 'Separation of duties', establishes: 'No self-service.', link: null }],
      actions: ['grant_role'],
    },
  ])

  await page.goto('/rules?search=two_admins')
  await expect(page.getByText('At least two people are administrators.')).toBeVisible()
  await expect(page.getByText('Nobody grants a role to themselves.')).toBeHidden()

  await page.getByRole('searchbox', { name: 'Search rules' }).fill('separation')

  await expect(page.getByText('Nobody grants a role to themselves.')).toBeVisible()
  await expect(page.getByText('At least two people are administrators.')).toBeHidden()

  await page.goto('/rules?search=no%20self-service')
  await expect(page.getByText('Nobody grants a role to themselves.')).toBeVisible()
  await expect(page.getByText('At least two people are administrators.')).toBeHidden()
})
