import type { Page } from '@playwright/test'
import { expect, problem, test, type MockApi } from './fixtures'

/** `confirm="when-needed"`, on a page of its own: every page of the template keeps the dialog on. */

const warning = { code: 'thing.unusual', message: 'This is unusual.' }
const brokenRule = {
  id: 'user.two_admins',
  strength: 'soft' as const,
  statement: 'At least two people are administrators.',
  message: 'Only one would be left.',
  owner: 'IT',
  suggestion: 'Grant admin to someone else first.',
  retryAfter: null,
  sources: [],
}

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })
const dialog = (page: Page) => page.getByRole('dialog')
const phases = (api: MockApi) => api.calls.map(({ name, phase }) => `${phase} ${name}`)

test.beforeEach(async ({ page }) => {
  await page.goto('/e2e/harness/index.html')
  await expect(page.getByRole('heading', { name: 'Buttons' })).toBeVisible()
})

/** Fails when a dialog is on screen at any time from now on, however short. */
async function watchDialogs(page: Page) {
  await page.evaluate(() => {
    const seen = window as unknown as { dialogs: number }
    seen.dialogs = 0
    new MutationObserver(() => {
      if (document.querySelector('[role=dialog]')) seen.dialogs++
    }).observe(document.body, { childList: true, subtree: true })
  })
  return () => page.evaluate(() => (window as unknown as { dialogs: number }).dialogs)
}

test('previews and executes with the token, without a dialog', async ({ page, api }) => {
  api.onAction('grant_role')
  const dialogs = await watchDialogs(page)

  await button(page, 'Grant viewer').click()

  await expect(page.getByText('Viewer granted')).toBeVisible()
  expect(phases(api)).toEqual(['preview grant_role', 'execute grant_role'])
  expect(api.calls[1].body.previewToken).toBe('token-1')
  expect(await dialogs()).toBe(0)
  await expect(button(page, 'Grant viewer')).toBeFocused()
})

test('ignores a second press while it runs, and shows that it works', async ({ page, api }) => {
  api.onAction('grant_role', { executeDelayMs: 1000 })

  await button(page, 'Grant viewer').click()
  await expect(button(page, 'Grant viewer')).toHaveAttribute('aria-busy', 'true')
  await button(page, 'Grant viewer').press('Enter')

  await expect(page.getByText('Viewer granted')).toBeVisible()
  await expect(button(page, 'Grant viewer')).toHaveAttribute('aria-busy', 'false')
  expect(phases(api)).toEqual(['preview grant_role', 'execute grant_role'])
})

test('asks when a rule is broken', async ({ page, api }) => {
  api.onAction('grant_role', { preview: { warnings: [{ code: 'rule.broken', message: 'Only one would be left.', rule: brokenRule }] } })

  await button(page, 'Grant viewer').click()

  await expect(dialog(page).getByText(brokenRule.statement)).toBeVisible()
  await expect(dialog(page).getByRole('heading', { name: 'Grant viewer' })).toBeFocused()
  await expect(dialog(page).getByRole('button', { name: 'Grant viewer' })).toBeDisabled()
  expect(phases(api)).toEqual(['preview grant_role'])
  await page.keyboard.press('Escape')
  await expect(dialog(page)).toBeHidden()
  await expect(button(page, 'Grant viewer')).toBeFocused()
})

test('asks when there is another warning', async ({ page, api }) => {
  api.onAction('grant_role', { preview: { warnings: [warning] } })

  await button(page, 'Grant viewer').click()
  await expect(dialog(page).getByText('This is unusual.')).toBeVisible()
  await dialog(page).getByRole('button', { name: 'Grant viewer' }).click()

  await expect(page.getByText('Viewer granted')).toBeVisible()
  expect(phases(api)).toEqual(['preview grant_role', 'execute grant_role'])
})

test('says so when nothing would change', async ({ page, api }) => {
  api.onAction('grant_role', { preview: { changes: [] } })

  await button(page, 'Grant viewer').click()

  await expect(dialog(page).getByText('Nothing would change')).toBeVisible()
  expect(phases(api)).toEqual(['preview grant_role'])
})

test('shows the problem when the preview or the execute is refused', async ({ page, api }) => {
  api.onAction('grant_role', { preview: problem(409, 'rule.blocked') })
  await button(page, 'Grant viewer').click()
  await expect(dialog(page).getByRole('alert')).toContainText('rule.blocked')
  await page.keyboard.press('Escape')
  await expect(dialog(page)).toBeHidden()

  api.onAction('grant_role', { execute: problem(409, 'preview.stale') })
  await button(page, 'Grant viewer').click()

  await expect(dialog(page).getByRole('alert')).toContainText('preview.stale')
  await dialog(page).getByRole('button', { name: 'Re-preview' }).click()
  // From here on it asks: the user has seen that something was wrong.
  await expect(dialog(page).getByText('Preview of grant_role')).toBeVisible()
  expect(phases(api).filter((phase) => phase.startsWith('execute'))).toHaveLength(1)
})

test('always asks before something destructive', async ({ page, api }) => {
  api.onAction('revoke_role')

  await button(page, 'Revoke viewer').click()

  await expect(dialog(page).getByText('Preview of revoke_role')).toBeVisible()
  expect(phases(api)).toEqual(['preview revoke_role'])
})

test('runs from a menu, next to another one, and returns focus to the menu button', async ({ page, api }) => {
  api.onAction('grant_role', { executeDelayMs: 2000 })
  await button(page, 'Grant viewer').click()

  await button(page, 'Actions for bob').click()
  await page.getByRole('menuitem', { name: 'Grant member' }).click()
  await expect(button(page, 'Actions for bob')).toBeFocused()
  await expect(button(page, 'Actions for bob')).toHaveAttribute('aria-busy', 'true')
  await expect(page.getByRole('menu')).toHaveCount(0) // its closing animation is over
  await button(page, 'Actions for bob').click()
  await expect(page.getByRole('menuitem', { name: 'Grant member' })).toHaveAttribute('aria-disabled', 'true')
  await page.keyboard.press('Escape')

  await expect(page.getByText('Viewer granted')).toBeVisible()
  await expect(page.getByText('Member granted')).toBeVisible()
  expect(phases(api).filter((phase) => phase.startsWith('execute'))).toHaveLength(2)
})

test('is not lost on another page, and can still ask there', async ({ page, api }) => {
  api.onAction('grant_role', { execute: problem(409, 'preview.stale'), executeDelayMs: 1000 })
  await button(page, 'Grant viewer').click()

  await page.getByRole('link', { name: 'Other page' }).click()

  await expect(page.getByRole('heading', { name: 'Other' })).toBeVisible()
  await expect(dialog(page).getByRole('alert')).toContainText('preview.stale')
})

test('empties a text field, but not what was typed meanwhile', async ({ page, api }) => {
  api.onAction('create_project')
  const field = page.getByRole('textbox', { name: 'New project' })
  await field.fill('One')
  await button(page, 'Add').click()
  await expect(page.getByText('Project added')).toBeVisible()
  await expect(field).toHaveValue('')
  await expect(field).toBeFocused()

  api.onAction('create_project', { executeDelayMs: 1000 })
  await field.fill('Two')
  await field.press('Enter')
  await field.fill('Three')

  await expect(page.getByText('Project added')).toHaveCount(2)
  await expect(field).toHaveValue('Three')
})

test.describe('in a form', () => {
  const field = (page: Page) => dialog(page).getByRole('textbox', { name: 'Name' })

  async function submit(page: Page) {
    await button(page, 'Open form').click()
    await field(page).fill('Alpha')
    await dialog(page).getByRole('button', { name: 'Create project' }).click()
  }

  test('has one step', async ({ page, api }) => {
    api.onAction('create_project', { executeDelayMs: 1000 })

    await submit(page)

    await expect(dialog(page).getByRole('button', { name: 'Create project' })).toHaveAttribute('aria-busy', 'true')
    await expect(field(page)).toBeVisible()
    await page.keyboard.press('Escape') // closing would hide what comes of it
    await expect(page.getByText('Project created')).toBeVisible()
    await expect(dialog(page)).toBeHidden()
    expect(phases(api)).toEqual(['preview create_project', 'execute create_project'])
  })

  test('puts a validation error at its field', async ({ page, api }) => {
    api.onAction('create_project', {
      preview: problem(422, 'validation.failed', { fields: [{ field: 'name', code: 'x', message: 'Too short.', suggestion: '' }] }),
    })

    await submit(page)

    await expect(dialog(page).getByText('Too short.')).toBeVisible()
    await expect(field(page)).toBeFocused()
  })

  test('goes to the review when there is a warning', async ({ page, api }) => {
    api.onAction('create_project', { preview: { warnings: [warning] } })

    await submit(page)

    await expect(dialog(page).getByText('This is unusual.')).toBeVisible()
    await expect(dialog(page).getByRole('heading', { name: 'Create project' })).toBeFocused()
    await dialog(page).getByRole('button', { name: 'Back' }).click()
    await expect(field(page)).toHaveValue('Alpha')
    await expect(field(page)).toBeFocused()
  })
})
