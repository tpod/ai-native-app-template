import type { Page } from '@playwright/test'
import { expect, expectAccessible, phone, test } from './fixtures'

const id = '0199a000-0000-7000-8000-000000000001'

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    async function check(page: Page, address: string, row: string) {
      await page.goto(address)
      await expect(page.getByText(row).first()).toBeVisible()
      await expectAccessible(page)
    }

    test('the user menu in the drawer on a phone', async ({ page, api }) => {
      api.onQuery('list_rules', [])
      await page.setViewportSize(phone)
      await page.goto('/rules')
      await page.getByRole('button', { name: 'Toggle Sidebar' }).click()
      await page.getByRole('button', { name: 'Account: alice' }).click()

      await expect(page.getByRole('menuitem', { name: 'Sign out' })).toBeVisible()
      await expectAccessible(page)
      await page.keyboard.press('ArrowDown')
      await expect(page.getByRole('menuitemradio', { name: 'System' })).toBeFocused()
    })

    test('users and the user menu', async ({ page, api }) => {
      // More than one page, so the pager is checked too, with a button that is off.
      api.onQuery('list_users', { items: [{ id, name: 'bob', roles: ['member'] }], total: 60, counts: null })

      await check(page, '/admin/users', 'Page 1 of 3')
      await page.getByRole('button', { name: 'Account: alice' }).click()

      await expect(page.getByRole('menu')).toBeVisible()
      await expectAccessible(page)
    })

    test('webhooks', async ({ page, api }) => {
      api.onQuery('list_webhook_subscriptions', [
        { id, url: 'https://hooks.example.com/orders', events: ['user.role_granted'], createdAt: '2026-01-02T03:04:05Z' },
      ])

      await check(page, '/admin/webhooks', 'https://hooks.example.com/orders')
    })

    test('an address without a page', async ({ page }) => {
      await check(page, '/no/such/page', 'There is no page at this address.')
    })

    test('rules', async ({ page, api }) => {
      api.onQuery('list_rules', [
        {
          id: 'user.two_admins',
          strength: 'soft',
          statement: 'At least two people are administrators.',
          owner: 'IT',
          topic: { id: 'users', label: 'Users' },
          concernsMe: true,
          validFrom: '2026-01-01T00:00:00Z',
          validTo: null,
          inForce: false,
          sources: [
            {
              type: 'internal_decision',
              weight: 'binding',
              reference: 'Access policy, section 2',
              establishes: 'Two administrators.',
              link: 'https://example.com/policy',
            },
          ],
          actions: ['revoke_role'],
          settings: [],
        },
      ])

      await check(page, '/rules', 'At least two people are administrators.')
    })
  })
}
