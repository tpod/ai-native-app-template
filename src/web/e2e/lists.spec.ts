import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, expectNoSidewaysScroll, phone, test, type MockApi } from './fixtures'

/** Lists that are loaded in full, on the pages of rules and webhooks. Those that the server pages: paged-lists.spec.ts. */

type Rule = QueryResult<'list_rules'>[number]

const rule = (id: string, strength: 'hard' | 'soft', statement: string, source: { reference: string; establishes: string }): Rule => ({
  id,
  strength,
  statement,
  owner: 'IT',
  topic: { id: 'other', label: 'Other' },
  validFrom: '2026-01-01T00:00:00Z',
  validTo: null,
  inForce: true,
  sources: [{ type: 'internal_decision', weight: 'binding', ...source, link: null }],
  actions: [strength === 'hard' ? 'grant_role' : 'revoke_role'],
  settings: [],
  concernsMe: false,
})

const twoAdmins = 'At least two people are administrators.'
const noSelfGrant = 'Nobody grants a role to themselves.'
const adminByAdmin = 'Only an administrator grants admin.'

const rules = [
  rule('user.two_admins', 'soft', twoAdmins, { reference: 'Access policy, section 2', establishes: 'Two.' }),
  rule('user.no_self_grant', 'hard', noSelfGrant, { reference: 'Separation of duties', establishes: 'No self-service.' }),
  rule('user.admin_by_admin', 'hard', adminByAdmin, { reference: 'Access policy, section 3', establishes: 'Who appoints.' }),
  // A short list has no search and no filters.
  ...Array.from({ length: 8 }, (_, i) => rule(`other.rule_${i}`, 'soft', `Another rule, number ${i}.`, { reference: 'Handbook', establishes: 'It.' })),
]

const webhookId = '0199a000-0000-7000-8000-00000000000a'

const webhook = (n: number) => ({ id: `0199a000-0000-7000-8000-0000000000${n + 10}`, url: `https://${n}.example.com/key-${n}`, events: ['*'], createdAt: '2026-01-02T03:04:05Z' })
const webhooks = (count: number) => Array.from({ length: count }, (_, i) => webhook(i + 1))

const statements = (page: Page) => page.locator('tbody tr td:first-child p')
const shown = (page: Page) => page.getByRole('status').filter({ hasText: / of / })
const search = (page: Page) => page.getByRole('searchbox', { name: 'Search rules' })
/** The filter, not the sort header of the same name. */
const strength = (page: Page) => page.getByRole('button', { name: 'If broken' }).and(page.locator('[aria-haspopup=dialog]'))

async function openRules(page: Page, api: MockApi, query = '') {
  api.onQuery('list_rules', rules)
  await page.goto(`/rules${query}`)
  await expect(statements(page).first()).toBeVisible()
}

test('filters by the options of one filter, and counts them', async ({ page, api }) => {
  await openRules(page, api)

  await page.getByRole('button', { name: 'In force' }).click()
  await expect(page.getByRole('dialog').getByRole('checkbox', { name: 'Not in force 0' })).toBeVisible()
  await page.keyboard.press('Escape')
  // One that is still closing takes the focus back, which closes the next.
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await strength(page).click()
  const options = page.getByRole('dialog')
  await expect(options.getByRole('checkbox', { name: 'Needs a reason 9' })).toBeVisible()
  await options.getByRole('checkbox', { name: 'Blocked 2' }).click()

  await expect(page).toHaveURL(/strength=hard$/)
  await expect(statements(page)).toHaveText([noSelfGrant, adminByAdmin])
  await expect(shown(page)).toHaveText('2 of 11')

  // A row matches any of the chosen options.
  await options.getByRole('checkbox', { name: 'Needs a reason 9' }).click()
  await expect(page).toHaveURL(/strength=hard%2Csoft$/)
  await expect(shown(page)).toHaveText('11 of 11')
})

test('the rules page filters by topic, source and what concerns me', async ({ page, api }) => {
  const law = (id: string, statement: string, weight: 'binding' | 'background'): Rule => ({
    ...rule(id, 'hard', statement, { reference: 'The Act', establishes: 'It.' }),
    sources: [{ type: 'law', weight, reference: 'The Act', establishes: 'It.', link: null }],
  })
  api.onQuery('list_rules', [
    { ...rules[0], topic: { id: 'users', label: 'Users' }, concernsMe: true },
    law('other.by_law', 'The law decides.', 'binding'),
    law('other.near_law', 'The law is background only.', 'background'),
    ...rules.slice(3),
  ])
  await page.goto('/rules')
  await expect(statements(page)).toHaveCount(11)
  const choose = async (filter: string, option: string) => {
    await page.goto('/rules')
    await page.getByRole('button', { name: filter }).and(page.locator('[aria-haspopup=dialog]')).click()
    await page.getByRole('dialog').getByRole('checkbox', { name: option }).click()
  }

  await choose('Topic', 'Users 1')
  await expect(page).toHaveURL(/topic=users$/)
  await expect(statements(page)).toHaveText([twoAdmins])

  await choose('Source', 'Law 1')
  await expect(page).toHaveURL(/source=law$/)
  await expect(statements(page)).toHaveText(['The law decides.'])

  await choose('Concerns me', 'Concerns me 1')
  await expect(page).toHaveURL(/concernsMe=yes$/)
  await expect(statements(page)).toHaveText([twoAdmins])
})

test('keeps search, filters and sort after a reload', async ({ page, api }) => {
  await openRules(page, api, '?search=grants&strength=hard,soft&sort=-statement')

  await page.reload()

  await expect(search(page)).toHaveValue('grants')
  await expect(statements(page)).toHaveText([adminByAdmin, noSelfGrant])
})

test('says that nothing matches, and clears the filters', async ({ page, api }) => {
  await openRules(page, api)

  await search(page).fill('zzz')
  await expect(page.getByRole('heading', { name: 'No rules match' })).toBeVisible()
  await page.getByRole('button', { name: 'Clear filters' }).click()

  await expect(statements(page)).toHaveCount(11)
  await expect(search(page)).toBeFocused()
  await expect(page).toHaveURL('/rules')
})

test('sorts ascending, descending and back to the default', async ({ page, api }) => {
  await openRules(page, api)
  const header = page.getByRole('columnheader', { name: 'Rule' })
  const sortButton = header.getByRole('button')

  await sortButton.click()
  await expect(header).toHaveAttribute('aria-sort', 'ascending')
  await expect(page).toHaveURL(/sort=statement$/)
  await sortButton.click()
  await expect(header).toHaveAttribute('aria-sort', 'descending')
  await expect(statements(page)).toHaveText(rules.map(({ statement }) => statement).sort().reverse())
  await sortButton.click()

  await expect(header).not.toHaveAttribute('aria-sort')
  await expect(page).toHaveURL('/rules')
})

test('remembers a hidden column, and never hides the first one', async ({ page, api }) => {
  api.onQuery('list_webhook_subscriptions', webhooks(11))
  await page.goto('/admin/webhooks')

  await page.getByRole('button', { name: 'Columns' }).click()
  await expect(page.getByRole('menuitemcheckbox', { name: 'URL' })).toHaveCount(0)
  await page.getByRole('menuitemcheckbox', { name: 'Events' }).click()
  await page.reload()

  await expect(page.getByRole('cell', { name: webhook(1).url, exact: true })).toBeVisible()
  await expect(page.getByRole('columnheader', { name: 'Events' })).toHaveCount(0)
})

test('shows the whole value of a shortened cell when it gets focus', async ({ page, api }) => {
  const url = `https://hooks.example.com/${'a'.repeat(120)}`
  api.onQuery('list_webhook_subscriptions', [{ id: webhookId, url, events: ['*'], createdAt: '2026-01-02T03:04:05Z' }])
  await page.goto('/admin/webhooks')

  await page.getByRole('cell', { name: url, exact: true }).getByText(url).focus()
  await expect(page.getByRole('tooltip', { name: url })).toBeVisible()
  await page.getByRole('cell').getByText(/ago$/).focus()

  const exact = await page.evaluate(() => new Date('2026-01-02T03:04:05Z').toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'medium', timeZone: 'UTC' }))
  await expect(page.getByRole('tooltip', { name: exact })).toBeVisible()
})

test('keeps what is searched among webhooks out of the address', async ({ page, api }) => {
  api.onQuery('list_webhook_subscriptions', webhooks(11))
  await page.goto('/admin/webhooks')

  await page.getByRole('searchbox', { name: 'Search webhooks' }).fill('key-2')

  await expect(page.getByText('1 of 11')).toBeVisible()
  await expect(page).toHaveURL('/admin/webhooks')
  await page.getByRole('button', { name: 'Reset' }).click()
  await expect(page.getByText('11 of 11')).toBeVisible()
})

test('works with the keyboard', async ({ page, api }) => {
  await openRules(page, api)

  await strength(page).focus()
  await page.keyboard.press('Enter')
  await expect(page.getByRole('dialog').getByRole('checkbox').first()).toBeFocused()
  await page.keyboard.press('Space')
  await page.keyboard.press('Escape')

  await expect(strength(page)).toBeFocused()
  await expect(page).toHaveURL(/strength=hard/)
})

for (const colorScheme of ['light', 'dark'] as const) {
  test(`fits a phone in ${colorScheme}`, async ({ page, api }) => {
    await page.emulateMedia({ colorScheme })
    await page.setViewportSize(phone)
    await openRules(page, api)

    await expect(search(page)).toBeVisible()
    await expect(strength(page)).toBeVisible()
    await expect(page.getByRole('columnheader', { name: 'Rule' }).getByRole('button')).toBeVisible()
    await expectNoSidewaysScroll(page)
    await expectAccessible(page)
  })
}

test('finds a rule by its id and its source', async ({ page, api }) => {
  await openRules(page, api, '?search=two_admins')
  await expect(statements(page)).toHaveText([twoAdmins])

  await search(page).fill('separation')
  await expect(statements(page)).toHaveText([noSelfGrant])

  await page.goto('/rules?search=no%20self-service')
  await expect(statements(page)).toHaveText([noSelfGrant])
})

test.describe('when a live update removes a row', () => {
  const menuButton = (page: Page, n: number) => page.getByRole('button', { name: `Actions for ${webhook(n).url}` })

  /** Opens the webhooks and waits for the refetch on connecting, so that the next answer counts as a change. */
  async function openWebhooks(page: Page, api: MockApi, count: number) {
    api.onQuery('list_webhook_subscriptions', webhooks(count))
    await page.goto('/admin/webhooks')
    await api.connected()
    await expect.poll(() => api.queried('list_webhook_subscriptions')).toBe(2)
    await expect(menuButton(page, 1)).toBeVisible()
  }

  test('moves focus from its button to the list', async ({ page, api }) => {
    await openWebhooks(page, api, 2)
    await menuButton(page, 1).focus()

    api.onQuery('list_webhook_subscriptions', [webhook(2)])
    await api.change('WebhookSubscription', webhook(1).id)
    await expect(menuButton(page, 1)).toHaveCount(0)

    await expect(page.locator('[data-focus-fallback]')).toBeFocused()
  })

  test('moves focus to the page when it was the last row', async ({ page, api }) => {
    await openWebhooks(page, api, 1)
    await menuButton(page, 1).focus()

    api.onQuery('list_webhook_subscriptions', [])
    await api.change('WebhookSubscription', webhook(1).id)
    await expect(page.getByText('No webhooks yet')).toBeVisible()

    await expect(page.getByRole('main')).toBeFocused()
  })

  test('leaves focus where it is outside the row', async ({ page, api }) => {
    await openWebhooks(page, api, 11)
    await menuButton(page, 1).focus()
    await page.getByRole('searchbox', { name: 'Search webhooks' }).focus()

    api.onQuery('list_webhook_subscriptions', webhooks(11).slice(1)) // short now, but the toolbar stays
    await api.change('WebhookSubscription', webhook(1).id)
    await expect(menuButton(page, 1)).toHaveCount(0)

    await expect(page.getByRole('searchbox', { name: 'Search webhooks' })).toBeFocused()
  })
})

test.describe('a list of ten', () => {
  const toolbar = (page: Page) => page.getByRole('searchbox').or(page.getByRole('button', { name: 'Columns' }))

  test('has no toolbar', async ({ page, api }) => {
    api.onQuery('list_rules', rules.slice(0, 10))
    await page.goto('/rules')

    await expect(statements(page)).toHaveCount(10)
    await expect(toolbar(page)).toHaveCount(0)
  })

  test('has one when the address holds a search, also once it is cleared', async ({ page, api }) => {
    api.onQuery('list_rules', rules.slice(0, 10))
    await page.goto('/rules?search=grants')
    await expect(statements(page)).toHaveCount(2)

    await page.getByRole('button', { name: 'Reset' }).click()

    await expect(statements(page)).toHaveCount(10)
    await expect(search(page)).toBeFocused()
  })
})
