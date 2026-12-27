import type { Page } from '@playwright/test'
import { expect, expectAccessible, pageOf, test, type MockApi } from './fixtures'

/** What a review says: the changes in words, who is told, and the rest folded away. */

const bob = { id: '0199a000-0000-7000-8000-00000000000b', name: 'bob', roles: ['member' as const] }
const hook = (n: number) => ({ id: `0199a000-0000-7000-8000-0000000000c${n}`, url: `https://hooks${n}.example.com/key-${n}`, events: ['*'], createdAt: '2026-01-02T03:04:05Z' })

const preview = {
  changes: [{ entity: 'UserRole', id: '7', op: 'added', field: 'role', before: null, after: 'Admin' }],
  sideEffects: [
    { event: 'UserRoleGranted', eventType: 'user.role_granted', payload: { role: 'Admin' }, subscribers: [`webhook:${hook(1).id}`, `webhook:${hook(2).id}`, 'handler:welcome-mail'] },
  ],
}

const dialog = (page: Page) => page.getByRole('dialog')

async function review(page: Page, api: MockApi) {
  api.onQuery('list_users', pageOf([bob]))
  api.onAction('grant_role', { preview })
  await page.goto('/admin/users')
  await page.getByRole('button', { name: 'Actions for bob' }).click()
  await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
  await expect(dialog(page).getByText('Preview of grant_role')).toBeVisible()
}

test('says what changes and who is told, without the path of a webhook', async ({ page, api }) => {
  api.onQuery('list_webhook_subscriptions', [hook(1), hook(2)])

  await review(page, api)

  await expect(dialog(page).getByRole('definition')).toHaveText(['Admin'])
  await expect(dialog(page).getByText('Also notifies hooks1.example.com and hooks2.example.com')).toBeVisible()
  await expect(dialog(page)).not.toContainText('key-1')
  await expect(dialog(page).getByText('handler:welcome-mail')).toBeHidden()

  await dialog(page).getByText('Technical details').click()

  await expect(dialog(page).getByText('handler:welcome-mail')).toBeVisible()
  await expect(dialog(page).getByText('user.role_granted')).toBeVisible()
  await expectAccessible(page)
})

test('counts the webhooks for someone who may not see them', async ({ page, api }) => {
  api.signInAs({ permissions: ['users.read', 'users.manage'] })

  await review(page, api)

  await expect(dialog(page).getByText('Also notifies 2 webhooks')).toBeVisible()
  expect(api.queried('list_webhook_subscriptions')).toBe(0)
})
