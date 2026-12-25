import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, test, type MockApi } from './fixtures'

type Setting = QueryResult<'list_settings'>[number]

const standardId = '0199a000-0000-7000-8000-0000000000a1'
const entryId = '0199a000-0000-7000-8000-0000000000b1'

const limit: Setting = {
  name: 'project.open_task_limit',
  label: 'Open tasks per project',
  description: 'Above this many open tasks, adding a task warns.',
  type: 'int',
  unit: 'tasks',
  owner: 'Project office',
  default: '10',
  min: { value: '1', ruleId: null, ruleStatement: null, reason: 'A project needs room for one task.' },
  max: { value: '50', ruleId: 'project.open_tasks_cap', ruleStatement: 'A project never has more than 50 open tasks.', reason: null },
  levels: ['standard', 'project'],
  inForce: { value: '10', level: 'standard', scopeId: null, startsAt: '2026-01-01T00:00:00Z', isDefault: false, clamped: false },
  upcoming: [{ entryId, value: '8', startsAt: '2030-03-01T00:00:00Z', recordedAt: '2026-01-02T00:00:00Z', withdrawnAt: null }],
  lastChange: { userId: null, userName: 'carol', at: '2026-01-02T00:00:00Z', reason: 'Smaller teams this spring' },
  records: [{ settingId: standardId, level: 'standard', scopeId: '00000000-0000-0000-0000-000000000000' }],
}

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
  await openSettings(page, api)

  await expect(page.getByText('10 tasks', { exact: true })).toBeVisible()
  await expect(menu(page)).toHaveCount(0)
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
