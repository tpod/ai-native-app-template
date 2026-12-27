import type { Page } from '@playwright/test'
import { expect, expectAccessible, test, type MockApi } from './fixtures'
import { entryId, limit, standardId, type Setting } from './setting-mocks'

const dialog = (page: Page) => page.getByRole('dialog')

async function openSettings(page: Page, api: MockApi, rows: Setting[] = [limit]) {
  api.onQuery('list_settings', rows)
  await page.goto('/settings')
  await expect(page.getByRole('heading', { level: 1, name: 'Settings' })).toBeVisible()
}

const menu = (page: Page) => page.getByRole('button', { name: 'Actions for Open tasks per project' })

test('lists each setting with its value, unit, range and the rule that sets an end', async ({ page, api }) => {
  await openSettings(page, api)

  const row = page.getByRole('row', { name: /Open tasks per project/ })
  await expect(row.getByText('project.open_task_limit')).toBeVisible()
  await expect(row.getByText('10 tasks', { exact: true })).toBeVisible()
  await expect(row.getByText('A project needs room for one task.')).toBeVisible()
  await expect(row.getByRole('link', { name: 'project.open_tasks_cap' })).toHaveAttribute('href', '/rules?search=project.open_tasks_cap')
  await expect(row.getByText('8 tasks from')).toBeVisible()
  await expect(row.getByText('Smaller teams this spring')).toBeVisible()
})

test('a viewer sees the settings but cannot change them', async ({ page, api }) => {
  api.signInAs({ roles: ['viewer'], permissions: ['settings.read', 'rules.read', 'projects.read'] })
  await openSettings(page, api, [{ ...limit, canChange: { standard: false, scope: null } }])

  await expect(page.getByText('10 tasks', { exact: true })).toBeVisible()
  await expect(menu(page)).toHaveCount(0)
})

test('a member cannot change a standard value they have no permission for', async ({ page, api }) => {
  api.signInAs({ roles: ['member'], permissions: ['settings.read', 'settings.change', 'history.read'] })
  await openSettings(page, api, [{ ...limit, canChange: { standard: false, scope: null } }])
  await menu(page).click()

  await expect(page.getByRole('menuitem', { name: /history/i })).toBeVisible()
  await expect(page.getByRole('menuitem')).toHaveCount(1)
})

test('a user who may change this one value gets its actions', async ({ page, api }) => {
  api.signInAs({ roles: ['member'], permissions: ['settings.read', 'settings.change'] })
  await openSettings(page, api)
  await menu(page).click()

  await expect(page.getByRole('menuitem', { name: 'Change' })).toBeVisible()
  await expect(page.getByRole('menuitem', { name: /^Withdraw/ })).toBeVisible()
})

test('the settings page filters by topic and by what I may change', async ({ page, api }) => {
  const other = (n: number): Setting => ({
    ...limit,
    name: `billing.fee_${n}`,
    label: `Fee ${n}`,
    topic: { id: 'billing', label: 'Billing' },
    canChange: { standard: n <= 2, scope: null },
  })
  await openSettings(page, api, [{ ...limit, canChange: { standard: false, scope: null } }, ...Array.from({ length: 10 }, (_, i) => other(i + 1))])
  const rows = page.locator('tbody tr')
  await expect(rows).toHaveCount(11)

  await page.getByRole('button', { name: 'Topic' }).click()
  await page.getByRole('dialog').getByRole('checkbox', { name: 'Projects 1' }).click()
  await expect(page).toHaveURL(/topic=projects$/)
  await expect(rows).toHaveCount(1)
  await expect(rows.first()).toContainText('Open tasks per project')

  await page.goto('/settings')
  await page.getByRole('button', { name: 'You can change' }).click()
  await page.getByRole('dialog').getByRole('checkbox', { name: 'You can change 2' }).click()
  await expect(page).toHaveURL(/canChange=yes$/)
  await expect(rows).toHaveCount(2)
  await expect(rows.first()).toContainText('Fee 1')
})

test('a change from tomorrow shows the planned change it comes before', async ({ page, api }) => {
  api.onAction('change_setting', {
    preview: {
      summary: "Change 'Open tasks per project' to 12 tasks. 1 active project already has more than 12 open tasks.",
      warnings: [{ code: 'setting.change_planned', message: '8 tasks is planned from 1 March 2030 UTC and will replace this value.', rule: null }],
    },
  })
  await openSettings(page, api)
  await menu(page).click()
  await page.getByRole('menuitem', { name: 'Change' }).click()
  await dialog(page).getByLabel(/^Value/).fill('12')
  await dialog(page).getByLabel(/Starts on/).fill('2030-01-02')
  await dialog(page).getByRole('button', { name: 'Review' }).click()

  await expect(dialog(page).getByText('1 active project already has more than 12 open tasks.')).toBeVisible()
  await expect(dialog(page).getByText('8 tasks is planned from 1 March 2030 UTC and will replace this value.')).toBeVisible()
  expect(api.calls[0].body).toMatchObject({ name: 'project.open_task_limit', value: '12', level: 'standard', startsOn: '2030-01-02' })
})

test('withdraws a planned change', async ({ page, api }) => {
  api.onAction('withdraw_setting_change')
  await openSettings(page, api)
  await menu(page).click()
  await page.getByRole('menuitem', { name: /^Withdraw/ }).click()
  await dialog(page).getByRole('button', { name: /^Withdraw/ }).click()

  await expect(page.getByText('Change withdrawn')).toBeVisible()
  expect(api.calls.map((c) => [c.phase, c.body.settingId, c.body.entryId])).toEqual([
    ['preview', standardId, entryId],
    ['execute', standardId, entryId],
  ])
})

test('the rules page shows the value in force of each setting a rule reads', async ({ page, api }) => {
  api.onQuery('list_rules', [
    {
      id: 'project.open_tasks_limit',
      strength: 'soft',
      statement: 'A project has at most 10 open tasks.',
      owner: 'Project office',
      topic: { id: 'projects', label: 'Projects' },
      concernsMe: true,
      validFrom: '2026-01-01T00:00:00Z',
      validTo: null,
      inForce: true,
      sources: [],
      actions: ['add_task'],
      settings: [{ name: 'project.open_task_limit', value: '10', unit: 'tasks', level: 'standard', startsAt: '2026-01-01T00:00:00Z' }],
    },
  ])
  await page.goto('/rules')
  await page.getByText('Details').click()

  await expect(page.getByRole('link', { name: 'project.open_task_limit' })).toHaveAttribute('href', '/settings?search=project.open_task_limit')
  await expect(page.getByText('10 tasks', { exact: true })).toBeVisible()
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    test('the settings page is accessible', async ({ page, api }) => {
      await openSettings(page, api, [{ ...limit, inForce: { ...limit.inForce, clamped: true } }])
      await expect(page.getByText('Clamped')).toBeVisible()

      await expectAccessible(page)
    })
  })
}
