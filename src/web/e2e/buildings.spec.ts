import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, test, type MockApi } from './fixtures'

const buildingId = '0199a000-0000-7000-8000-000000000101'
const homeId = '0199a000-0000-7000-8000-000000000201'
const priyaId = '0199a000-0000-7000-8000-000000000301'
const tomId = '0199a000-0000-7000-8000-000000000302'

/** An officer: no buildings.manage, and nothing of the projects or the users. */
const priya = {
  id: priyaId,
  name: 'priya',
  roles: ['officer' as const],
  permissions: ['buildings.read', 'contractors.read', 'history.read', 'homes.manage', 'homes.read', 'repairs.report', 'rules.read', 'settings.read'],
}

const building: QueryResult<'get_building'> = {
  id: buildingId,
  name: 'Mill House',
  address: '1 Mill Lane, Leeds',
  status: 'active',
  version: 3,
  officers: [{ id: priyaId, name: 'priya' }],
  homeCount: 1,
}

const home: QueryResult<'get_home'> = {
  id: homeId,
  label: 'Flat 1',
  buildingId,
  buildingName: 'Mill House',
  buildingArchived: false,
  canManage: true,
  version: 2,
  tenancies: [
    { id: 't1', tenantId: tomId, tenantName: 'tom', from: '2025-01-01', to: null },
    { id: 't2', tenantId: priyaId, tenantName: 'tara', from: '2023-02-01', to: '2024-12-31' },
  ],
}

function mockHousing(api: MockApi) {
  api.onQuery('list_buildings', pageOf([{ id: buildingId, name: 'Mill House', address: '1 Mill Lane, Leeds', status: 'active', homeCount: 1 }]))
  api.onQuery('get_building', building)
  api.onQuery('list_homes', pageOf([{ id: homeId, label: 'Flat 1', buildingId, buildingName: 'Mill House', tenants: ['tom'] }]))
  api.onQuery('get_home', home)
  api.onQuery('get_history', [])
}

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })
const dialog = (page: Page) => page.getByRole('dialog')
const breadcrumb = (page: Page) => page.getByRole('navigation', { name: 'breadcrumb' })

test('an officer starts at the buildings, and has no link to what they may not open', async ({ page, api }) => {
  api.signInAs(priya)
  mockHousing(api)

  await page.goto('/')

  await expect(page).toHaveURL('/buildings')
  await expect(page.getByRole('heading', { level: 1, name: 'Buildings' })).toBeVisible()
  await expect(page.getByRole('navigation', { name: 'Main' }).getByRole('link')).toHaveText(['Buildings', 'Contractors', 'Activity', 'Rules', 'Settings'])
  await expect(button(page, 'New building')).toHaveCount(0)
})

test('someone with no page at all is told so', async ({ page, api }) => {
  api.signInAs({ name: 'tom', roles: ['tenant'], permissions: ['repairs.report'] })

  await page.goto('/')

  await expect(page.getByRole('heading', { level: 1, name: 'No access' })).toBeVisible()
})

test('leads from the list to a building, a home and back', async ({ page, api }) => {
  mockHousing(api)
  await page.goto('/buildings')

  await page.getByRole('link', { name: 'Mill House' }).click()
  await expect(page.getByText('1 Mill Lane, Leeds')).toBeVisible()
  await page.getByRole('link', { name: 'Flat 1' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Flat 1' })).toBeVisible()
  await expect(breadcrumb(page)).toContainText('Flat 1')

  await page.getByRole('main').getByRole('link', { name: 'Mill House' }).click()
  await expect(page).toHaveURL(`/buildings/${buildingId}`)
  await breadcrumb(page).getByRole('link', { name: 'Buildings' }).click()
  await expect(page).toHaveURL('/buildings')
})

test('creates a building', async ({ page, api }) => {
  mockHousing(api)
  api.onAction('create_building')
  await page.goto('/buildings')

  await button(page, 'New building').click()
  await dialog(page).getByLabel('Name').fill('Abbey Court')
  await expect(button(page, 'Review')).toBeDisabled()
  await dialog(page).getByLabel('Address').fill('2 Abbey Road')
  await button(page, 'Review').click()
  await button(page, 'Create building').click()

  await expect(page.getByText('Building created')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { name: 'Abbey Court', address: '2 Abbey Road' } })
})

test('asks only for the homes of the building on screen, also when searching them', async ({ page, api }) => {
  mockHousing(api)

  await page.goto(`/buildings/${buildingId}?search=flat`)

  await expect(page.getByRole('link', { name: 'Flat 1' })).toBeVisible()
  await expect(page.getByRole('cell', { name: 'tom' })).toBeVisible()
  const inputs = api.inputs('list_homes')
  expect(inputs.length).toBeGreaterThan(0)
  for (const input of inputs) expect(input).toMatchObject({ buildingId, search: 'flat' })
})

test('offers the first home of a building that has none', async ({ page, api }) => {
  api.signInAs(priya)
  mockHousing(api)
  api.onQuery('list_homes', pageOf([]))
  api.onAction('add_home')
  await page.goto(`/buildings/${buildingId}`)

  await expect(page.getByText('No homes yet')).toBeVisible()
  await page.locator('[data-slot="empty"]').getByRole('button', { name: 'Add home' }).click()
  await dialog(page).getByLabel('Label').fill('Flat 1')
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: 'Add home' }).click()

  await expect(page.getByText('Home added')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { buildingId, label: 'Flat 1' } })
})

test('an officer of another building sees how many homes there are, and not which', async ({ page, api }) => {
  api.signInAs(priya)
  mockHousing(api)
  api.onQuery('get_building', { ...building, officers: [{ id: tomId, name: 'oscar' }], homeCount: 12 })

  await page.goto(`/buildings/${buildingId}`)

  await expect(page.getByText('12 homes')).toBeVisible()
  await expect(page.getByText('Only the officers of this building see its homes.')).toBeVisible()
  await expect(button(page, 'Add home')).toHaveCount(0)
  await expect(button(page, 'Add officer')).toHaveCount(0)
  await expect(button(page, 'Remove oscar')).toHaveCount(0)
  expect(api.queried('list_homes')).toBe(0)
})

test('an administrator chooses an officer among those with the role', async ({ page, api }) => {
  mockHousing(api)
  api.onQuery('list_users', pageOf([{ id: tomId, name: 'oscar', roles: ['officer'] }]))
  api.onAction('add_building_officer')
  await page.goto(`/buildings/${buildingId}`)

  await button(page, 'Add officer').click()
  await dialog(page).getByRole('combobox', { name: 'User' }).click()
  await page.getByRole('option', { name: 'oscar' }).click()
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: 'Add officer' }).click()

  await expect(page.getByText('Officer added')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { buildingId, userId: tomId } })
  expect(api.inputs('list_users').at(-1)).toMatchObject({ role: ['officer'] })
})

test('removes an officer', async ({ page, api }) => {
  mockHousing(api)
  api.onAction('remove_building_officer')
  await page.goto(`/buildings/${buildingId}`)

  await button(page, 'Remove priya').click()
  await dialog(page).getByRole('button', { name: 'Remove priya' }).click()

  await expect(page.getByText('Officer removed')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { buildingId, userId: priyaId } })
})

test('an archived building takes nothing new, and says so', async ({ page, api }) => {
  mockHousing(api)
  api.onQuery('get_building', { ...building, status: 'archived' })
  await page.goto(`/buildings/${buildingId}`)

  await expect(page.getByText('This building is archived, so no homes, tenants or officers can be added.')).toBeVisible()
  await expect(button(page, 'Add home')).toHaveCount(0)
  await expect(button(page, 'Add officer')).toHaveCount(0)
  await button(page, 'Actions for Mill House').click()
  for (const name of ['Rename', 'Archive'])
    await expect(page.getByRole('menuitem', { name: `${name} This building is archived.` })).toHaveAttribute('aria-disabled', 'true')
})

test('moves a tenant in, from today unless another day is chosen', async ({ page, api }) => {
  await page.clock.setFixedTime(new Date('2026-07-08T23:30:00Z'))
  api.timeZone('Europe/London')
  api.signInAs(priya)
  mockHousing(api)
  api.onQuery('list_people', pageOf([{ id: tomId, name: 'tom' }]))
  api.onAction('move_in_tenant', {
    preview: { changes: [{ entity: 'Home', id: homeId, field: 'accessGroups', op: 'modified', before: ['building:1'], after: ['building:1', 'user:2'] }] },
  })
  await page.goto(`/homes/${homeId}`)

  await button(page, 'Move in tenant').click()
  await expect(dialog(page).getByLabel('First day')).toHaveValue('2026-07-09')
  await dialog(page).getByRole('combobox', { name: 'Tenant' }).click()
  await page.getByRole('option', { name: 'tom' }).click()
  await button(page, 'Review').click()
  await expect(dialog(page).getByText('Who can see it')).toBeVisible()
  await button(page, 'Move into Flat 1').click()

  await expect(page.getByText('Tenant moved in')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { homeId, tenantId: tomId, from: '2026-07-09' } })
})

test('moves out only someone who still lives there', async ({ page, api }) => {
  mockHousing(api)
  api.onAction('move_out_tenant')
  await page.goto(`/homes/${homeId}`)
  await expect(page.getByRole('row')).toHaveCount(3)
  await expect(page.getByRole('button', { name: /^Move out/ })).toHaveCount(1)

  await button(page, 'Move out tom').click()
  await dialog(page).getByLabel('Last day').fill('2026-01-31')
  await button(page, 'Review').click()
  await dialog(page).getByRole('button', { name: 'Move out tom' }).click()

  await expect(page.getByText('Tenant moved out')).toBeVisible()
  expect(api.calls.at(-1)).toMatchObject({ phase: 'execute', body: { homeId, tenantId: tomId, to: '2026-01-31' } })
})

test('shows the history of one tenancy, also of one that has ended', async ({ page, api }) => {
  mockHousing(api)
  const entry = (id: number, eventType: string, tenancyId: string): QueryResult<'get_history'>[number] => ({
    id,
    occurredAt: '2026-01-02T03:04:05Z',
    eventType,
    eventVersion: 1,
    payload: { homeId, tenancyId },
    action: 'move_in_tenant',
    channel: 'http',
    client: null,
    executionId: '0199a000-0000-7000-8000-0000000000e1',
    userId: null,
    userName: null,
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
  })
  api.onQuery('get_history', [entry(2, 'home.tenant_moved_in', 't1'), entry(1, 'home.tenant_moved_out', 't2')])
  await page.goto(`/homes/${homeId}`)

  await button(page, 'Business history of tara').click()

  await expect(dialog(page).getByText('Tenant moved out')).toBeVisible()
  await expect(dialog(page).getByText('Tenant moved in')).toHaveCount(0)
})

test('an officer changes nothing in the home where they only live', async ({ page, api }) => {
  api.signInAs(priya)
  mockHousing(api)
  api.onQuery('get_home', { ...home, canManage: false })

  await page.goto(`/homes/${homeId}`)

  await expect(page.getByRole('cell', { name: 'tara', exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: /^Move/ })).toHaveCount(0)
})

test('shows a tenant who moved in through someone else at once', async ({ page, api }) => {
  mockHousing(api)
  await page.goto(`/buildings/${buildingId}`)
  await api.connected()
  await expect(page.getByRole('cell', { name: 'tom' })).toBeVisible()

  api.onQuery('list_homes', pageOf([{ id: homeId, label: 'Flat 1', buildingId, buildingName: 'Mill House', tenants: ['tara', 'tom'] }]))
  await api.change('Home', homeId)

  await expect(page.getByRole('cell', { name: 'tara, tom' })).toBeVisible()
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    for (const [name, address, text] of [
      ['the list', '/buildings', 'Mill House'],
      ['a building', `/buildings/${buildingId}`, 'Flat 1'],
      ['a home', `/homes/${homeId}`, 'tara'],
    ] as const) {
      test(`${name} is accessible, and fits a phone`, async ({ page, api }) => {
        mockHousing(api)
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
