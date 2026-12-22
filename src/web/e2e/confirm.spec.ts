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
  await expect(button(page, 'Grant viewer')).not.toHaveAttribute('aria-busy')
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

test('always asks before something destructive in a text field', async ({ page, api }) => {
  api.onAction('register_user')
  await page.getByRole('textbox', { name: 'Risky user' }).fill('Alpha')

  await button(page, 'Risk it').click()

  await expect(dialog(page).getByText('Preview of register_user')).toBeVisible()
  expect(phases(api)).toEqual(['preview register_user'])
})

test('gives each button its own preview, also for the same action and input', async ({ page, api }) => {
  api.onAction('grant_role', { previewDelayMs: 1500 })

  await button(page, 'Grant viewer').click()
  await button(page, 'Grant viewer too').click()

  await expect(page.getByText('Viewer granted', { exact: true })).toBeVisible()
  await expect(page.getByText('Viewer granted too')).toBeVisible()
  const tokens = api.calls.filter(({ phase }) => phase === 'execute').map(({ body }) => body.previewToken)
  expect(tokens).toEqual(['token-1', 'token-2'])
})

test('frees the button when a lost permission takes its dialog away', async ({ page, api }) => {
  api.onAction('grant_role', { executeDelayMs: 1000 })
  await button(page, 'Grant viewer').click()
  await expect(button(page, 'Grant viewer')).toHaveAttribute('aria-busy', 'true')

  api.signInAs({ permissions: ['users.read', 'users.manage'] })
  await page.evaluate(() => window.dispatchEvent(new Event('visibilitychange')))

  await expect(page.getByText('Viewer granted')).toBeVisible()
  await expect(button(page, 'Grant viewer')).not.toHaveAttribute('aria-busy')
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
  api.onAction('register_user')
  const field = page.getByRole('textbox', { name: 'New user' })
  await field.fill('One')
  await button(page, 'Add').click()
  await expect(page.getByText('User added')).toBeVisible()
  await expect(field).toHaveValue('')
  await expect(field).toBeFocused()

  api.onAction('register_user', { executeDelayMs: 1000 })
  await field.fill('Two')
  await field.press('Enter')
  await field.fill('Three')

  await expect(page.getByText('User added')).toHaveCount(2)
  await expect(field).toHaveValue('Three')
})

test('puts a refusal at the text it is about, not at what was typed meanwhile', async ({ page, api }) => {
  const refusal = problem(422, 'validation.failed', { fields: [{ field: 'name', code: 'x', message: 'Too short.', suggestion: '' }] })
  api.onAction('register_user', { execute: refusal, executeDelayMs: 1000 })
  const field = page.getByRole('textbox', { name: 'New user' })
  await field.fill('One')
  await field.press('Enter')
  await field.fill('Two')
  await expect(dialog(page).getByText('Too short.')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(dialog(page)).toBeHidden()
  await expect(field).toBeFocused()
  await expect(page.getByText('Too short.')).toHaveCount(0)

  await field.press('Enter')
  await expect(dialog(page).getByText('Too short.')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(dialog(page)).toBeHidden()
  await expect(page.getByText('Too short.')).toBeVisible()
})

test.describe('in a form', () => {
  const field = (page: Page) => dialog(page).getByRole('textbox', { name: 'Name' })

  async function submit(page: Page) {
    await button(page, 'Open form').click()
    await field(page).fill('Alpha')
    await dialog(page).getByRole('button', { name: 'Register user' }).click()
  }

  test('has one step', async ({ page, api }) => {
    api.onAction('register_user', { executeDelayMs: 1000 })

    await submit(page)

    await expect(dialog(page).getByRole('button', { name: 'Register user' })).toHaveAttribute('aria-busy', 'true')
    await expect(field(page)).toBeDisabled() // what was submitted is what runs
    await page.keyboard.press('Escape') // closing would hide what comes of it
    await expect(page.getByText('User registered')).toBeVisible()
    await expect(dialog(page)).toBeHidden()
    expect(phases(api)).toEqual(['preview register_user', 'execute register_user'])
  })

  test('has two steps for something destructive', async ({ page, api }) => {
    api.onAction('register_user')
    await button(page, 'Open risky form').click()

    await dialog(page).getByRole('button', { name: 'Review' }).click()

    await expect(dialog(page).getByText('Preview of register_user')).toBeVisible()
    expect(phases(api)).toEqual(['preview register_user'])
  })

  test('puts a validation error at its field', async ({ page, api }) => {
    api.onAction('register_user', {
      preview: problem(422, 'validation.failed', { fields: [{ field: 'name', code: 'x', message: 'Too short.', suggestion: '' }] }),
    })

    await submit(page)

    await expect(dialog(page).getByText('Too short.')).toBeVisible()
    await expect(field(page)).toBeFocused()
  })

  test('goes to the review when there is a warning', async ({ page, api }) => {
    api.onAction('register_user', { preview: { warnings: [warning] } })

    await submit(page)

    await expect(dialog(page).getByText('This is unusual.')).toBeVisible()
    await expect(dialog(page).getByRole('heading', { name: 'Register user' })).toBeFocused()
    await dialog(page).getByRole('button', { name: 'Back' }).click()
    await expect(field(page)).toHaveValue('Alpha')
    await expect(field(page)).toBeFocused()
  })
})
