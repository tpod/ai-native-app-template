import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, test, type MockApi } from './fixtures'
import { run } from './schedule-mocks'
import { limit } from './setting-mocks'

const buildingId = '0199a000-0000-7000-8000-000000000101'
const homeId = '0199a000-0000-7000-8000-000000000201'
const priyaId = '0199a000-0000-7000-8000-000000000301'
const tomId = '0199a000-0000-7000-8000-000000000302'
const repairId = '0199a000-0000-7000-8000-000000000501'

const priya = {
  id: priyaId,
  name: 'priya',
  roles: ['officer' as const],
  permissions: [
    'buildings.read', 'buildings.settings', 'contractors.read', 'history.read', 'homes.manage', 'homes.read', 'repairs.manage', 'repairs.read',
    'repairs.report', 'rules.read', 'schedule.manage', 'schedule.read', 'settings.change', 'settings.read', 'work_orders.manage', 'work_orders.read', 'work_orders.work',
  ],
}

const tom = { id: tomId, name: 'tom', roles: ['tenant' as const], permissions: ['homes.own', 'repairs.read', 'repairs.report'] }

type Repair = QueryResult<'get_repair'>
type Summary = QueryResult<'list_repairs'>['items'][number]

/** Reported on Monday 5 January 2026, and found to be a significant hazard the next day. */
const repair: Repair = {
  id: repairId,
  homeId,
  homeLabel: 'Flat 12',
  buildingId,
  buildingName: 'Mill House',
  tenantId: tomId,
  tenantName: 'tom',
  category: 'damp_and_mould',
  description: 'Black spots by the bedroom window since November.',
  healthRisk: true,
  immediateDanger: false,
  inspectionRequested: true,
  status: 'assessed',
  urgency: 'possible_hazard',
  reportedAt: '2026-01-05T09:00:00Z',
  countsFrom: '2026-01-05T09:00:00Z',
  dueFor: 'make_safe',
  dueAt: '2026-01-14T00:00:00Z',
  dueOn: '2026-01-13',
  investigation: {
    outcome: 'significant_hazard',
    physicalInspection: true,
    findings: 'Mould behind the wardrobe. We will repair the vent.',
    concludedOn: '2026-01-06',
    dueAt: '2026-01-10T00:00:00Z',
    sentAt: null,
  },
  openWorkOrders: 0,
  nextVisitAt: null,
  confirmed: false,
  canManage: true,
  version: 4,
}

const reported: Repair = {
  ...repair,
  status: 'reported',
  urgency: null,
  dueFor: 'investigate',
  dueAt: '2026-01-20T00:00:00Z',
  dueOn: '2026-01-19',
  investigation: null,
}

const summary: Summary = {
  id: repairId,
  category: 'damp_and_mould',
  homeLabel: 'Flat 12',
  buildingName: 'Mill House',
  status: 'assessed',
  urgency: 'possible_hazard',
  reportedAt: repair.reportedAt,
  dueFor: 'make_safe',
  dueAt: repair.dueAt,
  dueOn: repair.dueOn,
  findingsDueAt: '2026-01-10T00:00:00Z',
}

function mockRepairs(api: MockApi, shown: Repair = repair) {
  api.timeZone('Europe/London')
  api.onQuery('list_repairs', pageOf([summary]))
  api.onQuery('get_repair', shown)
  api.onQuery('get_history', [])
  api.onQuery('list_my_homes', [{ id: homeId, label: 'Flat 12', buildingName: 'Mill House', address: '1 Mill Lane, Leeds' }])
}

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })
const dialog = (page: Page) => page.getByRole('dialog')
const breadcrumb = (page: Page) => page.getByRole('navigation', { name: 'breadcrumb' })
const menu = (page: Page) => page.getByRole('navigation', { name: 'Main' }).getByRole('link')
const choose = async (page: Page, item: string) => {
  await button(page, 'Actions for Damp and mould').click()
  await page.getByRole('menuitem', { name: item, exact: true }).click()
}

test.beforeEach(({ page }) => page.clock.setFixedTime(new Date('2026-01-07T12:00:00Z')))

test('an officer starts at the repairs, with the deadlines in days', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api)

  await page.goto('/')

  await expect(page).toHaveURL('/repairs')
  await expect(menu(page)).toHaveText(['Repairs', 'Jobs', 'Buildings', 'Contractors', 'Activity', 'Schedule', 'Rules', 'Settings'])
  await expect(page.getByRole('cell', { name: 'Flat 12, Mill House' })).toBeVisible()
  await expect(page.getByText('Make safe by Jan 13, 2026, end of day')).toBeVisible()
  await expect(page.getByText('Send findings by Jan 9, 2026, end of day')).toBeVisible()
  await expect(page.getByText('overdue')).toHaveCount(0)
})

test('says what is overdue, and shows an emergency by the hour', async ({ page, api }) => {
  mockRepairs(api)
  api.onQuery('list_repairs', pageOf([{ ...summary, urgency: 'emergency', dueAt: '2026-01-07T11:30:00Z', dueOn: null, findingsDueAt: null }]))

  await page.goto('/repairs')

  await expect(page.getByText('Make safe by Jan 7, 2026, 11:30 AM')).toBeVisible()
  await expect(page.getByText('overdue', { exact: true })).toBeVisible()
})

test('a deadline becomes overdue while the page is open', async ({ page, api }) => {
  await page.clock.install({ time: new Date('2026-01-07T11:29:00Z') })
  mockRepairs(api)
  api.onQuery('list_repairs', pageOf([{ ...summary, dueAt: '2026-01-07T11:30:00Z', dueOn: null, findingsDueAt: null }]))
  await page.goto('/repairs')
  await expect(page.getByText('Make safe by Jan 7, 2026, 11:30 AM')).toBeVisible()
  await expect(page.getByText('overdue', { exact: true })).toHaveCount(0)

  await page.clock.runFor('02:00')

  await expect(page.getByText('overdue', { exact: true })).toBeVisible()
})

test('leads from the list to a repair and back', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api)
  await page.goto('/repairs?urgency=possible_hazard')

  await page.getByRole('link', { name: 'Damp and mould' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Damp and mould' })).toBeVisible()
  await expect(page.getByRole('list', { name: 'Progress' }).locator('[aria-current=step]')).toContainText('Work done')
  await expect(page.getByText('Mould behind the wardrobe.')).toBeVisible()
  await expect(page.getByText('The app sends no email or letter.')).toBeVisible()

  await breadcrumb(page).getByRole('link', { name: 'Repairs' }).click()
  await expect(page).toHaveURL('/repairs?urgency=possible_hazard')
})

test('assesses a repair', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api, reported)
  api.onAction('assess_repair', {
    preview: { changes: [{ entity: 'Repair', id: repairId, field: 'urgency', op: 'modified', before: null, after: 'possible_hazard' }] },
  })
  await page.goto(`/repairs/${repairId}`)
  await expect(page.getByText('Investigate by Jan 19, 2026, end of day')).toBeVisible()

  await choose(page, 'Assess')
  await dialog(page).getByLabel('Urgency').selectOption('possible_hazard')
  await button(page, 'Review').click()
  await expect(dialog(page).getByText('Possible hazard')).toBeVisible()
  await button(page, 'Assess repair').click()

  await expect(page.getByText('Repair assessed')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { repairId, urgency: 'possible_hazard' } })
})

test('records an investigation, concluded today unless another day is chosen', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api, { ...repair, investigation: null })
  api.onAction('record_investigation')
  await page.goto(`/repairs/${repairId}`)

  await choose(page, 'Record investigation')
  await expect(dialog(page).getByText('The tenant asked for an inspection.')).toBeVisible()
  await expect(dialog(page).getByLabel('Concluded on')).toHaveValue('2026-01-07')
  await dialog(page).getByLabel('Outcome').selectOption('no_hazard')
  await expect(button(page, 'Review')).toBeDisabled()
  await dialog(page).getByLabel('Findings').fill('Condensation only.')
  await dialog(page).getByLabel('Someone inspected the home').check()
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: 'Record investigation' }).click()

  await expect(page.getByText('Investigation recorded')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({
    phase: 'execute',
    body: { repairId, outcome: 'no_hazard', physicalInspection: true, findings: 'Condensation only.', concludedOn: '2026-01-07' },
  })
})

test('says why an action is not possible now', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api, reported)
  await page.goto(`/repairs/${repairId}`)

  await button(page, 'Actions for Damp and mould').click()

  for (const name of [
    'Record investigation Assess it first.',
    'Findings were sent There is no investigation yet.',
    'Work is done Assess it first.',
    'Close repair The work is not done yet.',
  ])
    await expect(page.getByRole('menuitem', { name })).toHaveAttribute('aria-disabled', 'true')
  await expect(page.getByRole('menuitem', { name: 'Assess', exact: true })).not.toHaveAttribute('aria-disabled', 'true')
})

test('a tenant starts at their own repairs, and reports one', async ({ page, api }) => {
  api.signInAs(tom)
  mockRepairs(api)
  api.onAction('report_repair')

  await page.goto('/')

  await expect(page).toHaveURL('/my-repairs')
  await expect(menu(page)).toHaveText(['My repairs'])
  for (const input of api.inputs('list_repairs')) expect(input).toMatchObject({ mine: true })
  await button(page, 'Report repair').click()
  await expect(dialog(page).getByLabel('Home')).toHaveCount(0)
  await dialog(page).getByLabel('Kind of problem').selectOption('heating')
  await dialog(page).getByLabel('What is wrong').fill('The radiator is cold.')
  await dialog(page).getByLabel("It harms someone's health, or may do so").check()
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: 'Report repair' }).click()

  await expect(page.getByText('Repair reported')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({
    phase: 'execute',
    body: { homeId, category: 'heating', description: 'The radiator is cold.', healthRisk: true, immediateDanger: false, tenantId: null },
  })
})

test('a tenant without a home is told why they cannot report', async ({ page, api }) => {
  api.signInAs(tom)
  mockRepairs(api)
  api.onQuery('list_my_homes', [])

  await page.goto('/my-repairs')

  await expect(page.getByText('You have no home here now')).toBeVisible()
  await expect(button(page, 'Report repair')).toHaveCount(0)
})

test('a tenant is told when their homes could not be loaded, and can try again', async ({ page, api }) => {
  api.signInAs(tom)
  mockRepairs(api)
  api.failQuery('list_my_homes', 500, 'internal.unexpected')
  await page.goto('/my-repairs')
  await expect(page.getByText('Your homes could not be loaded')).toBeVisible()
  await expect(button(page, 'Report repair')).toHaveCount(0)

  api.onQuery('list_my_homes', [{ id: homeId, label: 'Flat 12', buildingName: 'Mill House', address: '1 Mill Lane, Leeds' }])
  await button(page, 'Try again').click()

  await expect(button(page, 'Report repair')).toBeVisible()
  await expect(page.getByText('Your homes could not be loaded')).toHaveCount(0)
})

test('a tenant says whether the problem is solved, and sees nothing of the staff', async ({ page, api }) => {
  api.signInAs(tom)
  mockRepairs(api, { ...repair, status: 'work_done', dueFor: null, dueAt: null, dueOn: null, investigation: null, canManage: false })
  api.onAction('reopen_repair')
  await page.goto(`/repairs/${repairId}`)
  await expect(breadcrumb(page).getByRole('link', { name: 'My repairs' })).toBeVisible()
  await expect(button(page, 'Actions for Damp and mould')).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Latest changes' })).toHaveCount(0)
  await expect(page.getByRole('main').getByRole('link')).toHaveCount(0)
  await expect(button(page, 'Problem is solved')).toBeVisible()

  await button(page, 'Problem is still there').click()
  await dialog(page).getByRole('button', { name: 'Problem is still there' }).click()

  await expect(page.getByText('Repair opened again')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ name: 'reopen_repair', phase: 'execute', body: { repairId } })
})

test('a tenant can still say that the problem is back after they confirmed the repair', async ({ page, api }) => {
  api.signInAs(tom)
  mockRepairs(api, { ...repair, status: 'work_done', dueFor: null, dueAt: null, dueOn: null, confirmed: true, canManage: false })
  await page.goto(`/repairs/${repairId}`)

  await expect(page.getByText('You said that the problem is solved.')).toBeVisible()
  await expect(button(page, 'Problem is solved')).toHaveCount(0)
  await expect(button(page, 'Problem is still there')).toBeVisible()
})

const closing = {
  ...run,
  subjectType: 'Repair',
  subjectId: repairId,
  subjectName: 'Damp and mould',
  action: 'close_repair',
  purpose: 'close-unanswered-repair',
  why: 'Nobody said that the problem is still there',
  dueAt: '2126-01-21T00:00:00Z',
  dueRule: '14 days after the work was done',
}
// A change of what is planned is a change of the repair.
const changed = { aggregates: [{ type: 'Repair', id: repairId, version: 5 }] }
const planned = (page: Page) => page.getByRole('region', { name: 'Planned' })
const schedule = (pausedAt: string | null, canManage = true) => ({ subjectType: 'Repair', subjectId: repairId, pausedAt, canManage })

test('shows what is planned for the repair, and cancels it', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api, { ...repair, status: 'work_done' })
  api.onQuery('get_schedule_status', schedule(null))
  api.onQuery('list_scheduled_runs', pageOf([closing]))
  api.onAction('cancel_scheduled_run', { execute: changed })
  await page.goto(`/repairs/${repairId}`)
  await expect(planned(page)).toContainText('Close the repair')
  await expect(planned(page)).toContainText('Jan 21, 2126, 12:00 AM')
  await expect(planned(page)).toContainText('14 days after the work was done')
  await expect(planned(page)).toContainText('Nobody said that the problem is still there')
  expect(api.inputs('list_scheduled_runs')[0]).toMatchObject({ subjectType: 'Repair', subjectId: repairId })

  await button(page, 'Actions for “Close the repair”').click()
  await page.getByRole('menuitem', { name: 'Cancel' }).click()
  await expect(dialog(page)).toContainText('Preview of cancel_scheduled_run')
  api.onQuery('list_scheduled_runs', pageOf([]))
  await dialog(page).getByRole('button', { name: /^Cancel “/ }).click()

  await expect(planned(page)).toContainText('Nothing is planned.')
})

test('pauses a repair that has nothing planned, and resumes it with the new dates', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api)
  api.onQuery('get_schedule_status', schedule(null))
  api.onAction('pause_schedule', { execute: changed })
  api.onAction('resume_schedule', { preview: { summary: 'Resume. Close repair moves to 4 Feb 2026.' } })
  await page.goto(`/repairs/${repairId}`)
  await expect(planned(page)).toContainText('Nothing is planned.')

  await button(page, 'Pause the schedule of Damp and mould').click()
  await expect(dialog(page)).toContainText('Preview of pause_schedule')
  api.onQuery('get_schedule_status', schedule('2026-01-07T12:00:00Z'))
  await dialog(page).getByRole('button', { name: 'Pause the schedule of Damp and mould' }).click()
  await expect(planned(page)).toContainText('Paused since Jan 7, 2026, 12:00 PM')
  await page.reload()

  await button(page, 'Resume the schedule of Damp and mould').click()
  await expect(dialog(page)).toContainText('Close repair moves to 4 Feb 2026.')
  expect(api.calls.at(-1)).toMatchObject({ name: 'resume_schedule', body: { subjectType: 'Repair', subjectId: repairId } })
})

test('offers no change of a schedule that the user may not manage', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api)
  api.onQuery('get_schedule_status', schedule(null, false))
  api.onQuery('list_scheduled_runs', pageOf([{ ...closing, canManage: false }]))
  await page.goto(`/repairs/${repairId}`)

  await expect(planned(page)).toContainText('Close the repair')
  await expect(planned(page).getByRole('button')).toHaveCount(0)
})

test('a repair that is over, and a tenant, have no plans on the page', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api, { ...repair, status: 'closed' })
  await page.goto(`/repairs/${repairId}`)
  await expect(page.getByRole('heading', { name: 'Latest changes' })).toBeVisible()
  await expect(planned(page)).toHaveCount(0)

  // Off the page first: it may still load lists ahead, and an answer for another user makes it reload itself.
  await page.goto('about:blank')
  api.signInAs(tom)
  mockRepairs(api, { ...repair, canManage: false })
  await page.goto(`/repairs/${repairId}`)
  await expect(page.getByText('Mould behind the wardrobe.').first()).toBeVisible()
  await expect(planned(page)).toHaveCount(0)
})

test('a possible hazard still needs its investigation after the work is done', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api, { ...repair, status: 'work_done', urgency: 'possible_hazard', dueFor: null, dueAt: null, dueOn: null, investigation: null })
  await page.goto(`/repairs/${repairId}`)

  await expect(page.getByRole('list', { name: 'Progress' }).getByRole('listitem').filter({ hasText: 'Investigated' })).toHaveAttribute('aria-current', 'step')
})

const home: QueryResult<'get_home'> = {
  id: homeId,
  label: 'Flat 12',
  buildingId,
  buildingName: 'Mill House',
  buildingArchived: false,
  canManage: true,
  version: 2,
  tenancies: [
    { id: 't1', tenantId: tomId, tenantName: 'tom', from: '2025-01-01', to: null },
    { id: 't2', tenantId: priyaId, tenantName: 'tara', from: '2023-02-01', to: null },
    { id: 't3', tenantId: priyaId, tenantName: 'tim', from: '2020-02-01', to: '2022-12-31' },
  ],
}

test('a home shows its repairs, and an officer reports one for a tenant', async ({ page, api }) => {
  api.signInAs(priya)
  mockRepairs(api)
  api.onQuery('get_home', home)
  api.onAction('report_repair')
  await page.goto(`/homes/${homeId}?repairs.search=mould`)

  await expect(page.getByRole('link', { name: 'Damp and mould' })).toBeVisible()
  // Each list has a search of its own.
  await expect(page.getByRole('cell', { name: 'tara', exact: true })).toBeVisible()
  expect(api.inputs('list_repairs')).toContainEqual(expect.objectContaining({ homeId, search: 'mould' }))
  await button(page, 'Report repair').click()
  await expect(dialog(page).getByLabel('Reported by').getByRole('option')).toHaveText(['Choose…', 'tom', 'tara'])
  await dialog(page).getByLabel('Reported by').selectOption('tom')
  await dialog(page).getByLabel('Kind of problem').selectOption('gas')
  await dialog(page).getByLabel('What is wrong').fill('Smells of gas.')
  await dialog(page).getByLabel('Someone may be hurt within hours').check()
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: 'Report repair' }).click()

  await expect(page.getByText('Repair reported')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { homeId, tenantId: tomId, category: 'gas', immediateDanger: true } })
})

const days = {
  ...limit,
  name: 'repair.make_safe_days',
  label: 'Make a significant hazard safe within',
  unit: 'working days',
  levels: ['standard', 'building'],
  inForce: { ...limit.inForce, value: '5' },
  upcoming: [],
  canChange: { standard: false, scope: true },
}

function mockBuilding(api: MockApi) {
  mockRepairs(api)
  api.onQuery('list_homes', pageOf([]))
  api.onQuery('get_building', {
    id: buildingId, name: 'Mill House', address: '1 Mill Lane, Leeds', status: 'active', version: 3, officers: [{ id: priyaId, name: 'priya' }], homeCount: 0,
  })
}

test('an officer sees the planned change of a building, and withdraws it', async ({ page, api }) => {
  api.signInAs(priya)
  mockBuilding(api)
  const ownId = '0199a000-0000-7000-8000-0000000000a2'
  const ownEntry = '0199a000-0000-7000-8000-0000000000b2'
  const planned = { startsAt: '2030-04-01T00:00:00Z', recordedAt: '2026-01-02T00:00:00Z', withdrawnAt: null }
  api.onQuery('list_settings', [{
    ...days,
    upcoming: [
      { ...planned, entryId: ownEntry, value: '3', settingId: ownId, level: 'building' },
      { ...planned, entryId: '0199a000-0000-7000-8000-0000000000b3', value: '4', settingId: limit.records[0].settingId, level: 'standard' },
    ],
    records: [...limit.records, { settingId: ownId, level: 'building', scopeId: buildingId }],
  }])
  api.onAction('withdraw_setting_change')
  await page.goto(`/buildings/${buildingId}`)

  await expect(page.getByText(/^3 working days from/)).toBeVisible()
  await expect(page.getByText(/^4 working days from/)).toHaveCount(0)
  await button(page, `Actions for ${days.label}`).click()
  await expect(page.getByRole('menuitem', { name: 'Business history' })).toBeVisible()
  await page.getByRole('menuitem', { name: /^Withdraw/ }).click()
  await dialog(page).getByRole('button', { name: /^Withdraw/ }).click()

  await expect(page.getByText('Change withdrawn')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { settingId: ownId, entryId: ownEntry } })
})

test('a building says when its settings could not be loaded', async ({ page, api }) => {
  api.signInAs(priya)
  mockBuilding(api)
  api.failQuery('list_settings', 500, 'internal.unexpected')
  await page.goto(`/buildings/${buildingId}`)

  const settings = page.getByRole('region', { name: 'Settings' })
  await expect(settings.getByRole('button', { name: 'Try again' })).toBeVisible()
})

test('an officer gives a building a stricter period of its own', async ({ page, api }) => {
  api.signInAs(priya)
  mockBuilding(api)
  api.onQuery('list_settings', [limit, days])
  api.onAction('change_setting')
  await page.goto(`/buildings/${buildingId}`)
  await expect(page.getByText('5 working days, the standard value')).toBeVisible()
  await expect(page.getByText(limit.label)).toHaveCount(0)

  await button(page, `Actions for ${days.label}`).click()
  await expect(page.getByRole('menuitem', { name: 'Use the standard value' })).toHaveCount(0)
  await page.getByRole('menuitem', { name: 'Change' }).click()
  await dialog(page).getByLabel('Value (working days)').fill('3')
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: /^Change/ }).click()

  await expect(page.getByText('Setting changed')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { name: days.name, level: 'building', scopeId: buildingId, value: '3' } })
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    for (const [name, user, address, text] of [
      ['the list', priya, '/repairs', 'Flat 12, Mill House'],
      ['a repair for an officer', priya, `/repairs/${repairId}`, 'Mould behind the wardrobe.'],
      ['the list of a tenant', tom, '/my-repairs', 'Flat 12, Mill House'],
      ['a repair for a tenant', tom, `/repairs/${repairId}`, 'Is the problem solved?'],
    ] as const) {
      test(`${name} is accessible, and fits a phone`, async ({ page, api }) => {
        api.signInAs(user)
        mockRepairs(api, user === tom ? { ...repair, status: 'work_done', canManage: false } : repair)
        await page.goto(address)
        await expect(page.getByText(text).first()).toBeVisible()
        await expectAccessible(page)

        await page.setViewportSize(phone)
        await expectNoSidewaysScroll(page)
        await expectAccessible(page)
      })
    }
  })
}
