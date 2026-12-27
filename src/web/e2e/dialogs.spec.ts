import type { Page } from '@playwright/test'
import { expect, expectAccessible, pageOf, problem, settled, test, type MockApi } from './fixtures'

const aliceId = '0199a000-0000-7000-8000-00000000000a'
const bobId = '0199a000-0000-7000-8000-00000000000b'
const alice = { id: aliceId, name: 'alice', roles: ['admin' as const] }
const bob = { id: bobId, name: 'bob', roles: ['member' as const] }
const hook = { id: '0199a000-0000-7000-8000-0000000000c1', url: 'https://hooks.example.com/a', events: ['*'], createdAt: '2026-01-02T03:04:05Z' }

const menuButton = (page: Page, name: string) => page.getByRole('button', { name: `Actions for ${name}` })
const dialog = (page: Page) => page.getByRole('dialog')
const confirm = (page: Page, title: string) => dialog(page).getByRole('button', { name: title, exact: true })

async function openUsers(page: Page, api: MockApi) {
  api.onQuery('list_users', pageOf([alice, bob]))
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

test('closes only once the page shows what the action changed', async ({ page, api }) => {
  api.onAction('grant_role', { execute: { aggregates: [{ type: 'User', id: bobId, version: 2 }] } })
  await openUsers(page, api)
  await api.connected()
  await expect.poll(() => api.queried('list_users')).toBe(2) // the first load, and the refetch on connecting
  await menuButton(page, 'bob').click()
  await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
  api.onQuery('list_users', pageOf([alice, { ...bob, name: 'robert' }]), { delayMs: 1000 })

  await confirm(page, 'Grant Admin to bob').click()

  await expect.poll(() => api.queried('list_users')).toBe(3)
  await expect(dialog(page)).toBeVisible()
  await expect(dialog(page)).toBeHidden()
  // Not waited for: it has to be there by now.
  expect(await menuButton(page, 'robert').count()).toBe(1)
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
  await expect(page.getByRole('menuitem', { name: 'Grant Admin' })).toBeFocused()
  await page.keyboard.press('ArrowDown')
  await expect(page.getByRole('menuitem', { name: 'Grant Viewer' })).toBeFocused()
  await page.keyboard.press('Enter')
  await expect(dialog(page).getByRole('heading', { name: 'Grant Viewer to bob' })).toBeVisible()
  await page.keyboard.press('Escape')

  await expect(dialog(page)).toBeHidden()
  await expect(button).toBeFocused()
})

test('does nothing when Enter is pressed twice on a menu item', async ({ page, api }) => {
  api.onAction('grant_role')
  await openUsers(page, api)
  await menuButton(page, 'bob').focus()
  await page.keyboard.press('Enter')
  await page.keyboard.press('ArrowDown')
  await expect(page.getByRole('menuitem', { name: 'Grant Viewer' })).toBeFocused()

  await page.keyboard.press('Enter')
  await expect(dialog(page).getByRole('heading', { name: 'Grant Viewer to bob' })).toBeFocused()
  await page.keyboard.press('Enter')

  await expect(dialog(page).getByText('Preview of grant_role')).toBeVisible()
  await expect(dialog(page)).toBeVisible()
  expect(api.calls.map(({ phase }) => phase)).toEqual(['preview'])
})

test('keeps its record when the list changes', async ({ page, api }) => {
  api.onAction('grant_role')
  await openUsers(page, api)
  await api.connected()
  // The first load, and the refetch on connecting.
  await expect.poll(() => api.queried('list_users')).toBe(2)
  await menuButton(page, 'bob').click()
  await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
  await expect(dialog(page).getByText('Preview of grant_role')).toBeVisible()

  api.onQuery('list_users', pageOf([alice]))
  await api.change('User', bobId)
  // includeHidden: the open dialog hides the rest of the page from the accessibility tree.
  await expect(page.getByRole('cell', { name: 'bob', exact: true, includeHidden: true })).toHaveCount(0)

  await expect(dialog(page).getByRole('heading', { name: 'Grant Admin to bob' })).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(dialog(page)).toBeHidden()
  // The dialog returns focus a moment after it is gone.
  const focus = () => page.evaluate(() => (document.activeElement?.closest('[data-focus-fallback]') ? 'table' : document.activeElement?.tagName))
  await expect.poll(focus).toBe('table')
})

test('closes when the user goes back to another page', async ({ page, api }) => {
  api.onAction('grant_role')
  api.onQuery('list_rules', [])
  api.onQuery('list_users', pageOf([alice, bob]))
  await page.goto('/rules')
  await page.getByRole('link', { name: 'Users' }).click()
  await menuButton(page, 'bob').click()
  await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
  await expect(dialog(page).getByText('Preview of grant_role')).toBeVisible()

  await page.goBack()

  await expect(page).toHaveURL('/rules')
  await expect(dialog(page)).toBeHidden()
  await expect(page.getByRole('heading', { level: 1, name: 'Business rules' })).toBeVisible()
})

test('is not closed by an earlier dialog that finishes late', async ({ page, api }) => {
  api.onAction('grant_role', { executeDelayMs: 2000 })
  api.onAction('delete_webhook_subscription')
  api.onQuery('list_webhook_subscriptions', [hook])
  // Before the page opens: it loads the menu's lists ahead.
  api.onQuery('list_users', pageOf([alice, bob]))
  await page.goto('/admin/webhooks')
  await expect(menuButton(page, hook.url)).toBeVisible()
  await page.getByRole('link', { name: 'Users' }).click()
  await menuButton(page, 'bob').click()
  await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
  await confirm(page, 'Grant Admin to bob').click()
  await page.goBack()
  await menuButton(page, hook.url).click()
  await page.getByRole('menuitem', { name: 'Delete' }).click()
  await expect(dialog(page).getByRole('heading', { name: 'Delete webhook' })).toBeVisible()

  await expect(page.getByText('Admin granted to bob')).toBeVisible()
  await settled(page)

  await expect(dialog(page).getByRole('heading', { name: 'Delete webhook' })).toBeVisible()
})

test('closes a panel when the user loses the permission for it', async ({ page, api }) => {
  api.onQuery('list_webhook_subscriptions', [hook])
  api.onQuery('list_outbox_deliveries', [])
  await page.goto('/admin/webhooks')
  await api.connected()
  await menuButton(page, hook.url).click()
  await page.getByRole('menuitem', { name: 'Deliveries' }).click()
  await expect(dialog(page).getByText('No deliveries yet.')).toBeVisible()

  api.signInAs({ roles: ['viewer'], permissions: ['rules.read'] })
  await api.change('User', aliceId)

  await expect(page.getByRole('heading', { name: 'No access', includeHidden: true })).toBeVisible()
  await expect(dialog(page)).toBeHidden()
})

test('stays open while it executes', async ({ page, api }) => {
  api.onAction('grant_role', { executeDelayMs: 1500 })
  await openUsers(page, api)
  await menuButton(page, 'bob').click()
  await page.getByRole('menuitem', { name: 'Grant Admin' }).click()
  const button = confirm(page, 'Grant Admin to bob')
  await expect(button).toBeEnabled()
  await settled(page)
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
      await expect(page.getByRole('dialog')).toHaveCount(0)

      await menuButton(page, 'bob').click()
      await page.getByRole('menuitem', { name: 'Business history' }).click()
      await expect(dialog(page).getByRole('heading', { name: 'Business history' })).toBeVisible()
      await expectAccessible(page)
    })
  })
}

test.describe('a two-step dialog', () => {
  const url = 'https://hooks.example.com/b'
  const urlField = (page: Page) => dialog(page).getByRole('textbox', { name: 'URL' })
  const title = (page: Page) => dialog(page).getByRole('heading', { name: 'Create webhook' })

  async function fillIn(page: Page, api: MockApi) {
    api.onQuery('list_webhook_subscriptions', [])
    api.onQuery('list_webhook_events', ['project.created'])
    await page.goto('/admin/webhooks')
    await page.getByRole('button', { name: 'New webhook' }).first().click()
    await expect(dialog(page)).toContainText('Step 1 of 2')
    await urlField(page).fill(url)
  }

  test('goes back from the review with the form intact', async ({ page, api }) => {
    api.onAction('create_webhook_subscription')
    await fillIn(page, api)

    await dialog(page).getByRole('button', { name: 'Review' }).click()
    await expect(dialog(page)).toContainText('Step 2 of 2')
    await expect(title(page)).toBeFocused()
    await dialog(page).getByRole('button', { name: 'Back' }).click()

    await expect(urlField(page)).toHaveValue(url)
    await expect(urlField(page)).toBeFocused()
    expect(api.calls).toEqual([{ name: 'create_webhook_subscription', phase: 'preview', body: { url, events: ['*'] } }])
  })

  test('returns to the form on a validation error, with focus on the field', async ({ page, api }) => {
    api.onAction('create_webhook_subscription', {
      preview: problem(422, 'validation.failed', {
        fields: [{ field: 'url', code: 'webhook_url.invalid', message: 'Use https.', suggestion: '' }],
      }),
    })
    await fillIn(page, api)

    await dialog(page).getByRole('button', { name: 'Review' }).click()

    await expect(dialog(page).getByText('Use https.')).toBeVisible()
    await expect(urlField(page)).toHaveAttribute('aria-invalid', 'true')
    await expect(urlField(page)).toBeFocused()
    await urlField(page).press('End')
    await urlField(page).pressSequentially('x')
    await expect(dialog(page).getByText('Use https.')).toBeHidden()
  })

  test('puts focus on the events when they are refused, and clears the message on a change', async ({ page, api }) => {
    api.onAction('create_webhook_subscription', {
      preview: problem(422, 'validation.failed', {
        fields: [{ field: 'events[0]', code: 'webhook_event.unknown', message: 'Unknown event.', suggestion: '' }],
      }),
    })
    await fillIn(page, api)

    await dialog(page).getByRole('button', { name: 'Review' }).click()

    await expect(dialog(page).getByText('Unknown event.')).toBeVisible()
    const every = dialog(page).getByRole('checkbox', { name: 'Every event' })
    await expect(every).toBeFocused()
    await every.click()
    await expect(dialog(page).getByText('Unknown event.')).toBeHidden()
  })

  test('stays on the form when loading the events is tried again', async ({ page, api }) => {
    await fillIn(page, api)
    await api.connected()
    await dialog(page).getByRole('checkbox', { name: 'Every event' }).click()
    await dialog(page).getByRole('checkbox', { name: 'project.created' }).click()
    api.failQuery('list_webhook_events', 0)
    await api.reset()
    const retry = dialog(page).getByRole('button', { name: 'Try again' })
    await expect(retry).toBeVisible()

    api.onQuery('list_webhook_events', ['project.created'])
    await retry.click()

    await expect(dialog(page).getByRole('checkbox', { name: 'project.created' })).toBeChecked()
    await expect(dialog(page)).toContainText('Step 1 of 2')
  })

  test('stays on the review for any other problem', async ({ page, api }) => {
    api.onAction('create_webhook_subscription', { preview: problem(422, 'webhook.host_not_allowed') })
    await fillIn(page, api)

    await dialog(page).getByRole('button', { name: 'Review' }).click()

    await expect(dialog(page).getByRole('alert')).toContainText('Failed with 422')
    await expect(dialog(page).getByRole('button', { name: 'Back' })).toBeVisible()
  })

  test('does not confirm when Enter is pressed twice', async ({ page, api }) => {
    api.onAction('create_webhook_subscription')
    await fillIn(page, api)

    await urlField(page).press('Enter')
    await expect(dialog(page).getByText('Preview of create_webhook_subscription')).toBeVisible()
    await page.keyboard.press('Enter')

    await expect(dialog(page).getByRole('button', { name: 'Create webhook' })).not.toBeFocused()
    expect(await page.evaluate(() => !!document.activeElement?.closest('[role=dialog]'))).toBe(true)
    expect(api.calls.filter((c) => c.phase === 'execute')).toEqual([])
  })

  test('starts empty after it was closed', async ({ page, api }) => {
    await fillIn(page, api)

    await page.keyboard.press('Escape')
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await page.getByRole('button', { name: 'New webhook' }).first().click()

    await expect(urlField(page)).toHaveValue('')
  })

  test('shows the secret after creating', async ({ page, api }) => {
    api.onAction('create_webhook_subscription', { execute: { result: { secret: 'whsec_abc' } } })
    await fillIn(page, api)

    await dialog(page).getByRole('button', { name: 'Review' }).click()
    await dialog(page).getByRole('button', { name: 'Create webhook' }).click()

    await expect(page.getByRole('dialog').getByRole('textbox')).toHaveValue('whsec_abc')
  })
})
