import type { Page } from '@playwright/test'
import { expect, expectAccessible, pageOf, test, type MockApi } from './fixtures'

/** Menu items that cannot be used now, and what the icon buttons say. */

const bob = { id: '0199a000-0000-7000-8000-00000000000b', name: 'bob', roles: ['member' as const] }

const state = (id: string, strength: 'hard' | 'soft', state: 'broken' | 'ok', message: string | null) => ({
  id,
  strength,
  statement: `Statement of ${id}.`,
  state,
  message,
  suggestion: null,
  retryAfter: null,
  sources: [],
})

const item = (page: Page, name: string) => page.getByRole('menuitem', { name, exact: true })

async function openMenu(page: Page, api: MockApi) {
  api.onQuery('list_users', pageOf([bob]))
  await page.goto('/admin/users')
  await page.getByRole('button', { name: 'Actions for bob' }).click()
}

for (const colorScheme of ['light', 'dark'] as const) {
  test(`says why a hard rule blocks an item in ${colorScheme}`, async ({ page, api }) => {
    await page.emulateMedia({ colorScheme })
    api.onQuery('check_rules', {
      checkedAt: '2026-01-02T03:04:05Z',
      actions: [
        { action: 'grant_role', rules: [state('user.no_self_grant', 'hard', 'broken', 'You cannot grant yourself a role.')] },
        { action: 'revoke_role', rules: [state('user.two_admins', 'soft', 'broken', 'One would be left.')] },
      ],
    })

    await openMenu(page, api)

    await expect(item(page, 'Grant Admin You cannot grant yourself a role.')).toHaveAttribute('aria-disabled', 'true')
    // A soft rule asks for a reason; it does not block.
    await expect(item(page, 'Revoke Member')).not.toHaveAttribute('aria-disabled')
    expect(api.inputs('check_rules')[0]).toEqual({ aggregateType: 'User', aggregateId: bob.id })
    await expectAccessible(page)
  })
}

test('reaches a blocked item with the keyboard, and does nothing there', async ({ page, api }) => {
  api.onQuery('check_rules', {
    checkedAt: '2026-01-02T03:04:05Z',
    actions: [{ action: 'grant_role', rules: [state('user.no_self_grant', 'hard', 'broken', null)] }],
  })
  await openMenu(page, api)
  const blocked = item(page, 'Grant Admin Statement of user.no_self_grant.')
  await expect(blocked).toBeVisible()

  await page.keyboard.press('ArrowDown')
  await expect(blocked).toBeFocused()
  await page.keyboard.press('Enter')

  await expect(page.getByRole('menu')).toBeVisible()
  await expect(page.getByRole('dialog')).toHaveCount(0)
  expect(api.calls).toEqual([])
})

test('asks for no rules without the permission, and again each time a menu opens with it', async ({ page, api }) => {
  await openMenu(page, api)
  await expect.poll(() => api.queried('check_rules')).toBe(1)
  await page.keyboard.press('Escape')
  await expect(page.getByRole('menu')).toHaveCount(0)
  await page.getByRole('button', { name: 'Actions for bob' }).click()
  await expect.poll(() => api.queried('check_rules')).toBe(2)

  api.signInAs({ permissions: ['users.read', 'users.manage'] })
  await openMenu(page, api)
  await expect(item(page, 'Grant Admin')).toBeVisible()
  await page.waitForTimeout(300)
  expect(api.queried('check_rules')).toBe(2)
})

test('names the buttons that have only an icon', async ({ page, api }) => {
  api.onQuery('list_users', pageOf([bob]))
  await page.goto('/admin/users')

  await page.getByRole('button', { name: 'Actions for bob' }).hover()
  await expect(page.getByRole('tooltip', { name: 'Actions' })).toBeVisible()
  await page.mouse.move(600, 600, { steps: 5 }) // on the way from one tooltip to the next, neither opens
  await expect(page.getByRole('tooltip')).toHaveCount(0)
  await page.getByRole('button', { name: 'Toggle Sidebar' }).hover()
  await expect(page.getByRole('tooltip', { name: 'Toggle sidebar Ctrl B' })).toBeVisible()
})

test('shows no tooltip when a menu closed with the mouse gives focus back', async ({ page, api }) => {
  await openMenu(page, api)
  await page.mouse.click(5, 700)

  await expect(page.getByRole('menu')).toHaveCount(0)
  await page.waitForTimeout(300)
  await expect(page.getByRole('tooltip')).toHaveCount(0)
})

test('offers to create the first webhook in the empty list', async ({ page, api }) => {
  api.onQuery('list_webhook_events', [])
  await page.goto('/admin/webhooks')

  await page.locator('[data-slot="empty"]').getByRole('button', { name: 'New webhook' }).click()
  await expect(page.getByRole('dialog').getByRole('heading', { name: 'Create webhook' })).toBeVisible()

  api.signInAs({ permissions: ['webhooks.read'] })
  await page.reload()
  await expect(page.getByRole('heading', { name: 'No webhooks yet' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'New webhook' })).toHaveCount(0)
})
