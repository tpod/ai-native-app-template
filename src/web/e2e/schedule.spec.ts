import type { Page } from '@playwright/test'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, problem, test } from './fixtures'
import { group, noteId, run } from './schedule-mocks'

const rows = (page: Page) => page.getByRole('table').getByRole('row')
const cell = (page: Page, text: string) => page.getByRole('cell').filter({ hasText: text })
const menuOf = (page: Page) => page.getByRole('button', { name: 'Actions for “Send reminder” of User bob' })
const dialog = (page: Page) => page.getByRole('dialog')
const choose = async (page: Page, item: string) => {
  await menuOf(page).click()
  await page.getByRole('menuitem', { name: item }).click()
}

test.beforeEach(({ page }) => page.clock.setFixedTime(new Date('2026-01-07T12:00:00Z')))

test('lists what is planned and still open, with when and why', async ({ page, api }) => {
  api.onQuery('list_scheduled_runs', pageOf([run]))

  await page.goto('/schedule')

  await expect(page.getByRole('heading', { level: 1, name: 'Schedule' })).toBeVisible()
  await expect(cell(page, 'User bob')).toBeVisible()
  await expect(cell(page, 'Send reminder')).toContainText('Nobody has answered yet')
  await expect(cell(page, 'Jan 12, 2026, 9:00 AM')).toContainText('7 days after the question')
  await expect(rows(page).getByText('Planned', { exact: true })).toBeVisible()
  expect(api.inputs('list_scheduled_runs')[0].state).toEqual(['planned', 'paused', 'needs_attention'])
})

test('filters by state, date and group, and keeps that in the address', async ({ page, api }) => {
  api.onQuery('list_schedule_groups', [group, { ...group, name: 'closing', label: 'Closing' }])
  api.onQuery('list_scheduled_runs', ({ state }) => pageOf(state?.includes('done') ? [{ ...run, state: 'done' as const }] : []))
  await page.goto('/schedule?due=overdue&group=closing')
  await expect(page.getByText('No planned actions match')).toBeVisible()
  expect(api.inputs('list_scheduled_runs')[0]).toMatchObject({ due: ['overdue'], group: ['closing'] })

  await page.getByRole('button', { name: 'State' }).click()
  await page.getByRole('checkbox', { name: 'Done' }).click()

  await expect(page).toHaveURL('/schedule?due=overdue&group=closing&state=done')
  expect(api.inputs('list_scheduled_runs').at(-1)).toMatchObject({ state: ['done'], due: ['overdue'], group: ['closing'] })
  await expect(cell(page, 'Send reminder')).toHaveCount(1)
})

test('offers the filters also when nothing is open, or nobody would find the finished runs', async ({ page }) => {
  await page.goto('/schedule')

  await expect(page.getByText('Nothing is planned')).toBeVisible()
  await expect(page.getByRole('button', { name: 'State' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Group' })).toHaveCount(0)
})

test('a run becomes overdue while the page is open', async ({ page, api }) => {
  await page.clock.install({ time: new Date('2026-01-12T08:59:00Z') })
  api.onQuery('list_scheduled_runs', pageOf([run]))
  await page.goto('/schedule')
  await expect(rows(page).getByText('Planned', { exact: true })).toBeVisible()

  await page.clock.runFor('02:00')

  await expect(rows(page).getByText('Overdue', { exact: true })).toBeVisible()
})

test('a record without a page or a name is readable and has no link', async ({ page, api }) => {
  api.onQuery('list_scheduled_runs', pageOf([{ ...run, subjectType: 'SupportTicket', subjectName: null }]))

  await page.goto('/schedule')

  await expect(cell(page, 'Support ticket without a name')).toBeVisible()
  await expect(rows(page).getByRole('link')).toHaveCount(0)
})

test('shows what stopped a run, and leads to the rules', async ({ page, api }) => {
  api.onQuery('list_scheduled_runs', pageOf([{ ...run, state: 'needs_attention', lastErrorCode: 'rule.blocked', lastError: 'A question is still open.' }]))

  await page.goto('/schedule')

  await expect(cell(page, 'Needs attention')).toContainText('A question is still open.')
  await expect(page.getByRole('link', { name: 'See the rules' })).toHaveAttribute('href', '/rules')
})

test('a change of any record reads the schedule again', async ({ page, api }) => {
  api.onQuery('list_scheduled_runs', pageOf([run]))
  await page.goto('/schedule')
  await api.connected()
  await expect(cell(page, 'Send reminder')).toBeVisible()
  api.onQuery('list_scheduled_runs', pageOf([]))

  await api.change('SupportTicket', noteId)

  await expect(page.getByText('Nothing is planned')).toBeVisible()
})

test('a user who may only read sees no way to change a run, and one without the permission no page', async ({ page, api }) => {
  api.signInAs({ permissions: ['schedule.read', 'rules.read'] })
  api.onQuery('list_scheduled_runs', pageOf([{ ...run, canManage: false }]))
  await page.goto('/schedule')
  await expect(cell(page, 'Send reminder')).toBeVisible()
  await expect(page.getByRole('button', { name: /^Actions for/ })).toHaveCount(0)

  api.signInAs({ permissions: ['rules.read'] })
  await page.goto('/schedule')

  await expect(page.getByRole('heading', { name: 'No access' })).toBeVisible()
  await expect(page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Schedule' })).toHaveCount(0)
})

test('cancels a run after a review', async ({ page, api }) => {
  api.onQuery('list_scheduled_runs', pageOf([run]))
  api.onAction('cancel_scheduled_run')
  await page.goto('/schedule')
  await choose(page, 'Cancel')
  await expect(dialog(page)).toContainText('Preview of cancel_scheduled_run')
  api.onQuery('list_scheduled_runs', pageOf([]))
  // What the server answers names the record, and any record refetches the schedule.
  api.onAction('cancel_scheduled_run', { execute: { aggregates: [{ type: 'User', id: noteId, version: 9 }] } })

  await dialog(page).getByRole('button', { name: 'Cancel “Send reminder”' }).click()

  await expect(page.getByText('Planned action cancelled')).toBeVisible()
  await expect(page.getByText('Nothing is planned')).toBeVisible()
})

test('changes the date in the time zone of the app', async ({ page, api }) => {
  api.timeZone('Asia/Tokyo')
  api.onQuery('list_scheduled_runs', pageOf([run]))
  api.onAction('move_scheduled_run')
  await page.goto('/schedule')
  await choose(page, 'Change the date')
  await expect(page.getByLabel('New date')).toHaveValue('2026-01-12T18:00')

  await page.getByLabel('New date').fill('2026-02-01T09:00')
  await dialog(page).getByRole('button', { name: 'Review' }).click()

  await expect(dialog(page)).toContainText('Preview of move_scheduled_run')
  expect(api.calls.at(-1)?.body).toEqual({ runId: run.id, dueAt: '2026-02-01T00:00:00.000Z' })
})

test('runs one as soon as possible, without a date', async ({ page, api }) => {
  api.onQuery('list_scheduled_runs', pageOf([run]))
  api.onAction('move_scheduled_run')
  await page.goto('/schedule')

  await choose(page, 'Run as soon as possible')

  await expect(dialog(page)).toContainText('Preview of move_scheduled_run')
  expect(api.calls.at(-1)?.body).toEqual({ runId: run.id })
})

test('offers to try again only a run that needs attention', async ({ page, api }) => {
  api.onQuery('list_scheduled_runs', pageOf([run]))
  await page.goto('/schedule')
  await menuOf(page).click()
  await expect(page.getByRole('menuitem', { name: 'Change the date' })).toBeVisible()
  await expect(page.getByRole('menuitem', { name: 'Try again' })).toHaveCount(0)

  api.onQuery('list_scheduled_runs', pageOf([{ ...run, state: 'needs_attention', canRun: false, lastErrorCode: 'schedule.cannot_run', lastError: 'Gone.' }]))
  await page.goto('/schedule')
  await menuOf(page).click()

  await expect(page.getByRole('menuitem', { name: 'Try again' })).toContainText('This version of the app cannot run it.')
})

test('says so when the run finished while its review was open', async ({ page, api }) => {
  api.onQuery('list_scheduled_runs', pageOf([run]))
  api.onAction('cancel_scheduled_run', { execute: problem(409, 'preview.stale', { reason: 'domain_error' }) })
  await page.goto('/schedule')
  await choose(page, 'Cancel')
  await dialog(page).getByRole('button', { name: 'Cancel “Send reminder”' }).click()
  await expect(dialog(page).getByRole('alert')).toContainText('preview.stale')
  api.onAction('cancel_scheduled_run', { preview: problem(409, 'schedule.run_state') })

  await dialog(page).getByRole('button', { name: 'Re-preview' }).click()

  await expect(dialog(page).getByRole('alert')).toContainText('schedule.run_state')
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    test('is accessible, and long texts fit a phone', async ({ page, api }) => {
      const long = 'https://example.com/' + 'a-very-long-address/'.repeat(8)
      api.onQuery('list_scheduled_runs', pageOf([{ ...run, why: long, state: 'needs_attention', lastErrorCode: 'x.y', lastError: long }]))
      await page.goto('/schedule')
      await expect(cell(page, 'Send reminder')).toBeVisible()
      await expectAccessible(page)

      await page.setViewportSize(phone)

      await expectNoSidewaysScroll(page)
      await expectAccessible(page)
    })
  })
}
