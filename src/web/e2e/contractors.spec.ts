import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, test, type MockApi } from './fixtures'

const contractorId = '0199a000-0000-7000-8000-000000000401'
const colinId = '0199a000-0000-7000-8000-000000000501'

const contractor: QueryResult<'get_contractor'> = {
  id: contractorId,
  name: 'Bright Plumbing',
  status: 'active',
  version: 4,
  certificates: [
    { id: 'c1', kind: 'gas_registration', reference: 'GSR 555 111', validUntil: '2026-03-31' },
    { id: 'c2', kind: 'liability_insurance', reference: 'PL-2025-9', validUntil: '2026-01-01' },
  ],
  users: [{ id: colinId, name: 'colin' }],
  openJobs: 2,
}

function mockContractors(api: MockApi) {
  api.onQuery('list_contractors', pageOf([
    { id: contractorId, name: 'Bright Plumbing', status: 'active', gasRegisteredUntil: '2026-03-31', insuredUntil: '2026-01-01', openJobs: 2 },
    { id: 'other', name: 'Old Roofers', status: 'suspended', gasRegisteredUntil: null, insuredUntil: null, openJobs: 0 },
  ]))
  api.onQuery('get_contractor', contractor)
  api.onQuery('get_history', [])
}

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })
const dialog = (page: Page) => page.getByRole('dialog')
const row = (page: Page, text: string) => page.getByRole('row').filter({ hasText: text })

test.beforeEach(async ({ page, api }) => {
  api.timeZone('Europe/London')
  await page.clock.setFixedTime(new Date('2026-01-02T12:00:00Z'))
})

test('the list says which cover has run out, and leads to a contractor', async ({ page, api }) => {
  mockContractors(api)
  await page.goto('/contractors')

  await expect(row(page, 'Bright Plumbing').getByText('expired')).toHaveCount(1)
  await expect(row(page, 'Old Roofers').getByText('None')).toHaveCount(2)
  await page.getByRole('link', { name: 'Bright Plumbing' }).click()

  await expect(page.getByRole('heading', { level: 1, name: 'Bright Plumbing' })).toBeVisible()
  await expect(row(page, 'PL-2025-9').getByText('expired')).toBeVisible()
  await expect(row(page, 'GSR 555 111').getByText('expired')).toHaveCount(0)
})

test('a certificate is valid through its last day', async ({ page, api }) => {
  await page.clock.setFixedTime(new Date('2026-01-01T23:30:00Z'))
  mockContractors(api)

  await page.goto(`/contractors/${contractorId}`)

  await expect(row(page, 'PL-2025-9')).toBeVisible()
  await expect(page.getByText('expired')).toHaveCount(0)
})

test('adds a contractor', async ({ page, api }) => {
  api.onAction('create_contractor')
  await page.goto('/contractors')

  await page.locator('[data-slot="empty"]').getByRole('button', { name: 'New contractor' }).click()
  await dialog(page).getByLabel('Name').fill('Bright Plumbing')
  await button(page, 'Review').click()
  await button(page, 'Add contractor').click()

  await expect(page.getByText('Contractor added')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { name: 'Bright Plumbing' } })
})

test('adds a certificate', async ({ page, api }) => {
  mockContractors(api)
  api.onAction('add_certificate')
  await page.goto(`/contractors/${contractorId}`)

  await button(page, 'Add certificate').click()
  await dialog(page).getByLabel('Kind').selectOption('Liability insurance')
  await dialog(page).getByLabel('Reference').fill('PL-2026-1')
  await expect(button(page, 'Review')).toBeDisabled()
  await dialog(page).getByLabel('Last valid day').fill('2027-01-01')
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: 'Add certificate' }).click()

  await expect(page.getByText('Certificate added')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({
    phase: 'execute',
    body: { contractorId, kind: 'liability_insurance', reference: 'PL-2026-1', validUntil: '2027-01-01' },
  })
})

test('removes a certificate', async ({ page, api }) => {
  mockContractors(api)
  api.onAction('remove_certificate')
  await page.goto(`/contractors/${contractorId}`)

  await button(page, 'Remove Liability insurance PL-2025-9').click()
  await dialog(page).getByRole('button', { name: 'Remove certificate' }).click()

  await expect(page.getByText('Certificate removed')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { contractorId, certificateId: 'c2' } })
})

test('shows the history of one certificate, also to who may not change it', async ({ page, api }) => {
  api.signInAs({ permissions: ['contractors.read', 'history.read'] })
  mockContractors(api)
  const entry = (id: number, eventType: string, certificateId: string): QueryResult<'get_history'>[number] => ({
    id,
    occurredAt: '2026-01-02T03:04:05Z',
    eventType,
    eventVersion: 1,
    payload: { contractorId, certificateId },
    action: 'add_certificate',
    channel: 'http',
    client: null,
    executionId: '0199a000-0000-7000-8000-0000000000e1',
    userId: null,
    userName: null,
    agentConnectionId: null,
    agentName: null,
    reason: null,
    traceId: null,
    aggregateVersion: id,
    overriddenRules: [],
    correlationId: null,
    causationId: null,
    cause: null,
    causedBy: null,
    setOffBy: null,
    step: null,
    settingsUsed: [],
    chainChanges: 1,
    chainUnfinished: 0,
  })
  api.onQuery('get_history', [entry(2, 'contractor.certificate_removed', 'c1'), entry(1, 'contractor.certificate_added', 'c2')])
  await page.goto(`/contractors/${contractorId}`)

  await expect(page.getByRole('button', { name: /^Remove/ })).toHaveCount(0)
  await button(page, 'Business history of Liability insurance PL-2025-9').click()

  await expect(dialog(page).getByText('Certificate added')).toBeVisible()
  await expect(dialog(page).getByText('Certificate removed')).toHaveCount(0)
})

test('adds a person among those with the role, and removes one', async ({ page, api }) => {
  mockContractors(api)
  api.onQuery('list_users', pageOf([{ id: 'u2', name: 'carla', roles: ['contractor'] }]))
  api.onAction('add_contractor_user')
  api.onAction('remove_contractor_user')
  await page.goto(`/contractors/${contractorId}`)

  await button(page, 'Add person').click()
  await dialog(page).getByRole('combobox', { name: 'User' }).click()
  await page.getByRole('option', { name: 'carla' }).click()
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: 'Add person' }).click()
  await expect(page.getByText('Person added')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { contractorId, userId: 'u2' } })
  expect(api.inputs('list_users').at(-1)).toMatchObject({ role: ['contractor'] })

  await button(page, 'Remove colin').click()
  await dialog(page).getByRole('button', { name: 'Remove colin' }).click()
  await expect(page.getByText('Person removed')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { contractorId, userId: colinId } })
})

test('suspends a contractor, and reinstates one that is suspended', async ({ page, api }) => {
  mockContractors(api)
  api.onAction('suspend_contractor')
  api.onAction('reinstate_contractor')
  await page.goto('/contractors')

  await button(page, 'Actions for Bright Plumbing').click()
  await page.getByRole('menuitem', { name: 'Suspend' }).click()
  await button(page, 'Suspend Bright Plumbing').click()
  await expect(page.getByText('Contractor suspended')).toBeVisible()

  api.onQuery('get_contractor', { ...contractor, status: 'suspended' })
  await page.goto(`/contractors/${contractorId}`)
  await expect(page.getByText('This contractor is suspended, so it gets no new jobs.')).toBeVisible()
  await button(page, 'Actions for Bright Plumbing').click()
  await page.getByRole('menuitem', { name: 'Reinstate' }).click()
  await button(page, 'Reinstate Bright Plumbing').click()
  await expect(page.getByText('Contractor reinstated')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { contractorId } })
})

test('an officer reads the contractors and changes nothing', async ({ page, api }) => {
  api.signInAs({ name: 'priya', roles: ['officer'], permissions: ['contractors.read'] })
  mockContractors(api)

  await page.goto('/contractors')
  await expect(page.getByRole('link', { name: 'Bright Plumbing' })).toBeVisible()
  await expect(button(page, 'New contractor')).toHaveCount(0)
  await page.getByRole('link', { name: 'Bright Plumbing' }).click()

  await expect(page.getByText('colin')).toBeVisible()
  await expect(page.getByRole('button', { name: /^(Add|Remove|Actions)/ })).toHaveCount(0)
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    for (const [name, address, text] of [
      ['the list', '/contractors', 'Old Roofers'],
      ['a contractor', `/contractors/${contractorId}`, 'GSR 555 111'],
    ] as const) {
      test(`${name} is accessible, and fits a phone`, async ({ page, api }) => {
        mockContractors(api)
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
