import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, test, type MockApi } from './fixtures'

const jobId = '0199a000-0000-7000-8000-000000000601'
const repairId = '0199a000-0000-7000-8000-000000000501'
const contractorId = '0199a000-0000-7000-8000-000000000401'

const rob = { id: '0199a000-0000-7000-8000-000000000303', name: 'rob', roles: ['contractor' as const], permissions: ['work_orders.read', 'work_orders.work'] }

const job: QueryResult<'get_work_order'> = {
  id: jobId,
  repairId,
  homeId: '0199a000-0000-7000-8000-000000000201',
  homeLabel: 'Flat 12',
  buildingId: '0199a000-0000-7000-8000-000000000101',
  buildingName: 'Mill House',
  address: '1 Mill Lane, Leeds',
  contractorId,
  contractorName: 'Dampco Ltd',
  instructions: 'Treat the mould and seal the window.',
  status: 'assigned',
  gasWork: false,
  estimate: 420,
  dueAt: '2026-07-14T23:00:00Z',
  dueOn: '2026-07-14',
  visitAt: null,
  canManage: false,
  version: 1,
}

const summary: QueryResult<'list_work_orders'>['items'][number] = {
  id: jobId,
  repairId,
  homeLabel: 'Flat 12',
  buildingName: 'Mill House',
  contractorId,
  contractorName: 'Dampco Ltd',
  status: 'assigned',
  gasWork: false,
  estimate: 420,
  dueAt: job.dueAt,
  dueOn: job.dueOn,
  visitAt: null,
}

function mockJobs(api: MockApi, shown = job) {
  api.timeZone('Europe/London')
  api.onQuery('list_work_orders', pageOf([summary]))
  api.onQuery('get_work_order', shown)
  api.onQuery('get_history', [])
}

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })
const dialog = (page: Page) => page.getByRole('dialog')
const choose = async (page: Page, item: string) => {
  await button(page, 'Actions for Job in Flat 12, Mill House').click()
  await page.getByRole('menuitem', { name: item }).click()
}

test.beforeEach(({ page }) => page.clock.setFixedTime(new Date('2026-07-07T12:00:00Z')))

test('a contractor starts at the jobs, and plans a visit in London time', async ({ page, api }) => {
  api.signInAs(rob)
  mockJobs(api)
  api.onAction('plan_visit')

  await page.goto('/')

  await expect(page).toHaveURL('/jobs')
  await expect(page.getByRole('navigation', { name: 'Main' }).getByRole('link')).toHaveText(['Jobs'])
  await expect(page.getByText('Finish by Jul 14, 2026, end of day')).toBeVisible()
  await page.getByRole('link', { name: 'Flat 12, Mill House' }).click()
  await expect(page.getByText('Treat the mould and seal the window.')).toBeVisible()
  await expect(page.getByText('Flat 12, 1 Mill Lane, Leeds')).toBeVisible()
  // The contractor may open neither the repair nor the page of a firm.
  await expect(page.getByRole('main').getByRole('link')).toHaveCount(0)

  await choose(page, 'Plan visit')
  await expect(button(page, 'Review')).toBeDisabled()
  await dialog(page).getByLabel('Visit').fill('2026-07-09T10:00')
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: 'Plan visit' }).click()

  await expect(page.getByText('Visit planned')).toBeVisible()
  // Ten in the morning in London is nine in UTC, in summer.
  const sent = api.calls.at(-1)!
  expect(sent).toMatchObject({ name: 'plan_visit', phase: 'execute', body: { workOrderId: jobId, tenantAgreed: false } })
  expect(new Date((sent.body as { visitAt: string }).visitAt).toISOString()).toBe('2026-07-09T09:00:00.000Z')
})

test('a contractor marks a job as done, and cannot cancel it', async ({ page, api }) => {
  api.signInAs(rob)
  mockJobs(api, { ...job, status: 'planned', visitAt: '2026-07-07T09:00:00Z' })
  api.onAction('complete_work_order')
  await page.goto(`/jobs/${jobId}`)
  await expect(page.getByText('Jul 7, 2026, 10:00 AM')).toBeVisible()

  await button(page, 'Actions for Job in Flat 12, Mill House').click()
  await expect(page.getByRole('menuitem')).toHaveText(['Move visit', 'Job is done'])
  await page.getByRole('menuitem', { name: 'Job is done' }).click()
  await dialog(page).getByRole('button', { name: 'Job is done' }).click()

  await expect(page.getByText('Job marked as done')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ name: 'complete_work_order', phase: 'execute', body: { workOrderId: jobId } })
})

test('a finished job has no deadline any more, and says why nothing changes', async ({ page, api }) => {
  api.signInAs(rob)
  mockJobs(api, { ...job, status: 'done' })
  await page.goto(`/jobs/${jobId}`)

  await button(page, 'Actions for Job in Flat 12, Mill House').click()

  await expect(page.getByRole('menuitem', { name: 'Plan visit This job is done.' })).toHaveAttribute('aria-disabled', 'true')
  await expect(page.getByText('Finish by')).toHaveCount(0)
})

const repair: QueryResult<'get_repair'> = {
  id: repairId,
  homeId: job.homeId,
  homeLabel: 'Flat 12',
  buildingId: job.buildingId,
  buildingName: 'Mill House',
  tenantId: '0199a000-0000-7000-8000-000000000302',
  tenantName: 'tom',
  category: 'gas',
  description: 'Smell of gas in the kitchen.',
  healthRisk: false,
  immediateDanger: true,
  inspectionRequested: false,
  status: 'assessed',
  urgency: 'emergency',
  reportedAt: '2026-07-07T09:00:00Z',
  countsFrom: '2026-07-07T09:00:00Z',
  dueFor: 'make_safe',
  dueAt: '2026-07-08T09:00:00Z',
  dueOn: null,
  investigation: null,
  openWorkOrders: 1,
  nextVisitAt: '2026-07-07T15:00:00Z',
  confirmed: false,
  canManage: true,
  version: 3,
}

test('an officer gives a contractor a job, and sees who may do gas work', async ({ page, api }) => {
  mockJobs(api)
  api.onQuery('get_repair', repair)
  api.onQuery('list_contractors', pageOf([
    { id: contractorId, name: 'Dampco Ltd', status: 'active', gasRegisteredUntil: '2026-12-31', insuredUntil: '2027-03-31', openJobs: 1 },
    { id: 'c2', name: 'Sparks Ltd', status: 'active', gasRegisteredUntil: null, insuredUntil: '2027-03-31', openJobs: 0 },
  ]))
  api.onAction('create_work_order')
  await page.goto(`/repairs/${repairId}`)
  await expect(page.getByRole('link', { name: 'Dampco Ltd' })).toHaveAttribute('href', `/jobs/${jobId}`)
  // The menu loads its own list of jobs at about the same time.
  expect(api.inputs('list_work_orders')).toContainEqual(expect.objectContaining({ repairId }))

  await button(page, 'New job').click()
  await expect(dialog(page).getByText('the contractor needs a gas registration')).toBeVisible()
  await dialog(page).getByLabel('Contractor').click()
  await expect(page.getByRole('option', { name: 'Sparks Ltd No gas registration, insured until Mar 31, 2027, 0 open jobs' })).toBeVisible()
  await page.getByRole('option', { name: 'Dampco Ltd' }).click()
  await dialog(page).getByLabel('Instructions').fill('Find the leak and make it safe.')
  await dialog(page).getByLabel('Estimate in pounds').fill('1,250.50')
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: 'New job' }).click()

  await expect(page.getByText('Job created')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({
    name: 'create_work_order',
    phase: 'execute',
    body: { repairId, contractorId, instructions: 'Find the leak and make it safe.', estimate: 1250.5, gasWork: true },
  })
})

test('a repair with an open job says why its work is not done', async ({ page, api }) => {
  mockJobs(api)
  api.onQuery('get_repair', repair)
  await page.goto(`/repairs/${repairId}`)

  await button(page, 'Actions for Gas').click()

  await expect(page.getByRole('menuitem', { name: 'Work is done A job is still open.' })).toHaveAttribute('aria-disabled', 'true')
  await expect(page.getByRole('menuitem', { name: 'Cancel repair A job is still open.' })).toHaveAttribute('aria-disabled', 'true')
})

test('a tenant sees when the contractor comes, and nothing of the job', async ({ page, api }) => {
  api.signInAs({ id: repair.tenantId, name: 'tom', roles: ['tenant'], permissions: ['homes.own', 'repairs.read', 'repairs.report'] })
  api.timeZone('Europe/London')
  api.onQuery('get_repair', { ...repair, canManage: false })

  await page.goto(`/repairs/${repairId}`)

  await expect(page.getByText('A contractor visits you on Jul 7, 2026, 4:00 PM')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Jobs' })).toHaveCount(0)
  expect(api.inputs('list_work_orders')).toEqual([])
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    for (const [name, address, text] of [
      ['the list of jobs', '/jobs', 'Flat 12, Mill House'],
      ['a job', `/jobs/${jobId}`, 'Treat the mould and seal the window.'],
    ] as const) {
      test(`${name} is accessible, and fits a phone`, async ({ page, api }) => {
        api.signInAs(rob)
        mockJobs(api)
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
