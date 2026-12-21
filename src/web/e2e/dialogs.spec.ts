import type { Page } from '@playwright/test'
import { expect, expectAccessible, problem, test, type MockApi } from './fixtures'

const aliceId = '0199a000-0000-7000-8000-00000000000a'
const bobId = '0199a000-0000-7000-8000-00000000000b'
const alice = { id: aliceId, name: 'alice', roles: ['admin' as const] }
const bob = { id: bobId, name: 'bob', roles: ['member' as const] }
const hook = { id: '0199a000-0000-7000-8000-0000000000c1', url: 'https://hooks.example.com/a', events: ['*'], createdAt: '2026-01-02T03:04:05Z' }

const menuButton = (page: Page, name: string) => page.getByRole('button', { name: `Actions for ${name}` })
const dialog = (page: Page) => page.getByRole('dialog')
const confirm = (page: Page, title: string) => dialog(page).getByRole('button', { name: title, exact: true })

async function openUsers(page: Page, api: MockApi) {
  api.onQuery('list_users', [alice, bob])
  await page.goto('/admin/users')
  await expect(menuButton(page, 'bob')).toBeVisible()
}

test('grants a role from the row menu', async ({ page, api }) => {
  api.onAction('grant_role')
  await openUsers(page, api)

  await menuButton(page, 'bob').click()
  await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
  await expect(dialog(page).getByText('Preview of grant_role')).toBeVisible()
  await confirm(page, 'Grant Admin to bob').click()

  await expect(page.getByText('Admin granted to bob')).toBeVisible()
  await expect(dialog(page)).toBeHidden()
  await expect(menuButton(page, 'bob')).toBeFocused()
  expect(api.calls.map(({ phase, body }) => [phase, body])).toEqual([
    ['preview', { userId: bobId, role: 'admin' }],
    ['execute', { userId: bobId, role: 'admin', previewToken: 'token-1' }],
  ])
})

test('works with the keyboard only', async ({ page, api }) => {
  api.onAction('grant_role')
  await openUsers(page, api)
  const button = menuButton(page, 'bob')

  await button.focus()
  await page.keyboard.press('Enter')
  await expect(page.getByRole('menu')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(button).toBeFocused()

  await page.keyboard.press('Enter')
  await page.keyboard.press('ArrowDown')
  await page.keyboard.press('Enter')
  await expect(dialog(page).getByRole('heading', { name: 'Grant Viewer to bob' })).toBeVisible()
  await page.keyboard.press('Escape')

  await expect(dialog(page)).toBeHidden()
  await expect(button).toBeFocused()
})

test('keeps its record when the list changes', async ({ page, api }) => {
  api.onAction('grant_role')
  await openUsers(page, api)
  await api.connected()
  await menuButton(page, 'bob').click()
  await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
  await expect(dialog(page).getByText('Preview of grant_role')).toBeVisible()

  api.onQuery('list_users', [alice])
  await api.change('User', bobId)
  await expect(page.getByRole('cell', { name: 'bob', exact: true })).toHaveCount(0)

  await expect(dialog(page).getByRole('heading', { name: 'Grant Admin to bob' })).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(dialog(page)).toBeHidden()
  const focus = await page.evaluate(() => (document.activeElement?.closest('[data-focus-fallback]') ? 'table' : document.activeElement?.tagName))
  expect(focus).toBe('table')
})

test('stays open while it executes', async ({ page, api }) => {
  api.onAction('grant_role', { executeDelayMs: 1500 })
  await openUsers(page, api)
  await menuButton(page, 'bob').click()
  await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
  const button = confirm(page, 'Grant Admin to bob')
  await expect(button).toBeEnabled()
  const before = await button.boundingBox()

  await button.click()
  await expect(button).toHaveAttribute('aria-busy', 'true')
  await page.keyboard.press('Escape')

  await expect(dialog(page)).toBeVisible()
  expect((await button.boundingBox())!.width).toBe(before!.width)
  await expect(page.getByText('Admin granted to bob')).toBeVisible()
})

test('previews again when the preview is stale', async ({ page, api }) => {
  api.onAction('grant_role', { execute: [problem(409, 'preview.stale'), {}] })
  await openUsers(page, api)
  await menuButton(page, 'bob').click()
  await page.getByRole('menuitem', { name: 'Grant Admin' }).click()

  await confirm(page, 'Grant Admin to bob').click()
  await dialog(page).getByRole('button', { name: 'Re-preview' }).click()
  await confirm(page, 'Grant Admin to bob').click()

  await expect(page.getByText('Admin granted to bob')).toBeVisible()
  expect(api.calls.filter((c) => c.phase === 'execute').map((c) => c.body.previewToken)).toEqual(['token-1', 'token-2'])
})

test('needs a tick and a reason to override a rule', async ({ page, api }) => {
  api.onAction('revoke_role', {
    preview: {
      warnings: [
        {
          code: 'rule.warning',
          message: 'There should be two administrators.',
          rule: {
            id: 'user.two_admins',
            message: 'There should be two administrators.',
            owner: 'IT',
            retryAfter: null,
            sources: [],
            statement: 'At least two people are administrators.',
            strength: 'soft',
            suggestion: 'Grant admin to someone else first.',
          },
        },
      ],
    },
  })
  await openUsers(page, api)
  await menuButton(page, 'alice').click()
  await page.getByRole('menuitem', { name: 'Revoke Admin' }).click()
  const button = confirm(page, 'Revoke Admin from alice')

  await expect(dialog(page).getByText('At least two people are administrators.')).toBeVisible()
  await expect(button).toBeDisabled()
  await dialog(page).getByRole('checkbox', { name: 'Do it anyway' }).click()
  await expect(button).toBeDisabled()
  await dialog(page).getByLabel(/^Reason/).fill('Leaving the team')
  await button.click()

  await expect(page.getByText('Admin revoked from alice')).toBeVisible()
  const execute = api.calls.find((c) => c.phase === 'execute')!
  expect(execute.body).toMatchObject({ acknowledgedRules: ['user.two_admins'], reason: 'Leaving the team' })
})

test('puts deleting last and offers only what is allowed', async ({ page, api }) => {
  api.onQuery('list_webhook_subscriptions', [hook])
  await page.goto('/admin/webhooks')
  await menuButton(page, hook.url).click()
  await expect(page.getByRole('menuitem').last()).toHaveText('Delete')
  await page.keyboard.press('Escape')

  api.signInAs({ permissions: ['webhooks.read', 'history.read'] })
  await page.reload()
  await menuButton(page, hook.url).click()
  await expect(page.getByRole('menuitem')).toHaveText(['Business history'])
  await page.keyboard.press('Escape')

  api.signInAs({ permissions: ['webhooks.read'] })
  await page.reload()
  await expect(page.getByRole('cell', { name: hook.url, exact: true })).toBeVisible()
  await expect(menuButton(page, hook.url)).toHaveCount(0)
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    test('is accessible', async ({ page, api }) => {
      api.onAction('grant_role')
      api.onQuery('get_history', [])
      await openUsers(page, api)

      await menuButton(page, 'bob').click()
      await expectAccessible(page)
      await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
      await expect(dialog(page).getByText('Preview of grant_role')).toBeVisible()
      await expectAccessible(page)
      await page.keyboard.press('Escape')

      await menuButton(page, 'bob').click()
      await page.getByRole('menuitem', { name: 'Business history' }).click()
      await expect(dialog(page).getByRole('heading', { name: 'Business history' })).toBeVisible()
      await expectAccessible(page)
    })
  })
}
