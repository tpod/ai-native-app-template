import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, test, withoutStream, type MockApi } from './fixtures'

/** What a list and the page of its records do together, with buildings as the example: loading ahead, the way back, the latest changes. */

type Building = QueryResult<'get_building'>
type Row = QueryResult<'list_buildings'>['items'][number]

const many: Row[] = Array.from({ length: 30 }, (_, i) => {
  const number = String(i + 1).padStart(2, '0')
  return { id: `0199a000-0000-7000-8000-0000000000${number}`, name: `Building ${number}`, address: `${i + 1} Mill Lane`, status: 'active', homeCount: 0 }
})
const third = many[2]

const detail = ({ id, name, address, status }: Row): Building => ({ id, name, address, status, version: 1, officers: [], homeCount: 0 })

/** Lists these buildings in pages, and answers for each of them. */
function mockBuildings(api: MockApi, buildings = many) {
  const find = (id: string) => detail(buildings.find((building) => building.id === id)!)
  api.onQuery('list_buildings', ({ page }) => {
    const start = (Number(page) - 1) * 25
    return { items: buildings.slice(start, start + 25), total: buildings.length, counts: null }
  })
  api.onQuery('get_building', ({ buildingId }) => find(buildingId))
  api.onQuery('get_buildings', ({ buildingIds }) => buildingIds.map(find))
  api.onQuery('list_homes', pageOf([]))
  api.onQuery('list_settings', [])
  api.onQuery('get_history', [])
}

/** From here on nothing answers in time, so what is shown was there already. */
function stopAnswering(api: MockApi) {
  api.onQuery('get_building', { ...detail(third), name: 'Too late' }, { delayMs: 60_000 })
}

const link = (page: Page, name: string) => page.getByRole('link', { name, exact: true })
const heading = (page: Page, name: string) => page.getByRole('heading', { level: 1, name })
const breadcrumb = (page: Page) => page.getByRole('navigation', { name: 'breadcrumb' })
const nav = (page: Page) => page.getByRole('navigation', { name: 'Main' })
const pagesAsked = (api: MockApi) => new Set(api.inputs('list_buildings').map((input) => input.page))

test.describe('loading ahead', () => {
  test('loads a record when the mouse rests on its row, so it opens at once', async ({ page, api }) => {
    mockBuildings(api)
    await page.goto('/buildings')
    await api.connected()
    await expect(link(page, third.name)).toBeVisible()

    const answered = page.waitForResponse('**/api/queries/get_building')
    await link(page, third.name).hover()
    await answered
    stopAnswering(api)
    await link(page, third.name).click()

    await expect(heading(page, third.name)).toBeVisible()
    expect(api.inputs('get_building')).toEqual([{ buildingId: third.id }])
  })

  test('loads a record when its row gets focus', async ({ page, api }) => {
    mockBuildings(api)
    await page.goto('/buildings')
    await api.connected()

    await link(page, third.name).focus()

    await expect.poll(() => api.inputs('get_building')).toEqual([{ buildingId: third.id }])
  })

  test('loads all records of a list of five in one request', async ({ page, api }) => {
    const five = many.slice(0, 5)
    mockBuildings(api, five)
    const answered = page.waitForResponse('**/api/queries/get_buildings')
    await page.goto('/buildings')
    await answered
    stopAnswering(api)

    await link(page, five[4].name).click()

    await expect(heading(page, five[4].name)).toBeVisible()
    expect(api.inputs('get_buildings')).toEqual([{ buildingIds: five.map(({ id }) => id) }])
    expect(api.queried('get_building')).toBe(0)
  })

  test('loads the next page of a longer list, but none of its records', async ({ page, api }) => {
    mockBuildings(api)

    await page.goto('/buildings')

    await expect.poll(() => pagesAsked(api)).toEqual(new Set([1, 2]))
    await page.waitForTimeout(300) // the records would have been asked for before the next page
    expect(api.queried('get_buildings')).toBe(0)
    expect(api.queried('get_building')).toBe(0)
  })

  test('loads the records of a page that a filter narrowed', async ({ page, api }) => {
    mockBuildings(api)

    await page.goto('/buildings?status=active')

    await expect.poll(() => api.inputs('get_buildings')).toEqual([{ buildingIds: many.slice(0, 25).map(({ id }) => id) }])
    expect(api.inputs('list_buildings')[0].status).toEqual(['active'])
  })

  test('does not load the records of rows that are about to be replaced', async ({ page, api }) => {
    mockBuildings(api)
    await page.goto('/buildings')
    await expect.poll(() => pagesAsked(api)).toEqual(new Set([1, 2]))
    api.onQuery('list_buildings', pageOf(many.slice(28)), { delayMs: 1000 })

    await page.getByRole('searchbox', { name: 'Search buildings' }).fill('29')
    await expect(page.locator('[aria-busy=true]')).toBeVisible()

    await expect.poll(() => api.queried('get_buildings')).toBe(1)
    expect(api.inputs('get_buildings')).toEqual([{ buildingIds: many.slice(28).map(({ id }) => id) }])
  })

  test('keeps a record that was just viewed up to date, so it is right on the way back', async ({ page, api }) => {
    mockBuildings(api)
    await page.goto(`/buildings/${third.id}`)
    await expect(heading(page, third.name)).toBeVisible()
    await api.connected()
    await expect.poll(() => api.queried('get_building')).toBe(2) // the first load, and the refetch on connecting
    await breadcrumb(page).getByRole('link', { name: 'Buildings' }).click()
    await expect(link(page, third.name)).toBeVisible()

    api.onQuery('get_building', { ...detail(third), name: 'Renamed', version: 2 })
    await api.change('Building', third.id)
    await expect.poll(() => api.queried('get_building')).toBe(3)
    stopAnswering(api)
    await page.goBack()

    await expect(heading(page, 'Renamed')).toBeVisible()
  })
})

test.describe('the way back', () => {
  test('leads to the page and the filter of the list that the record was opened from', async ({ page, api }) => {
    mockBuildings(api)
    api.onQuery('list_buildings', { ...pageOf([third]), total: 60 })
    await page.goto('/buildings?page=3&status=active')

    await link(page, third.name).click()
    await expect(breadcrumb(page).getByText(third.name)).toHaveAttribute('aria-current', 'page')
    await breadcrumb(page).getByRole('link', { name: 'Buildings' }).click()

    await expect(page).toHaveURL('/buildings?page=3&status=active')
    await expect(page.getByText('Page 3 of 3')).toBeVisible()
  })

  test('still does after searching the second list on the page of the record', async ({ page, api }) => {
    mockBuildings(api)
    const homes = Array.from({ length: 11 }, (_, i) => ({
      id: `h${i}`,
      label: `Flat ${i}`,
      buildingId: third.id,
      buildingName: third.name,
      tenants: [],
    })) // enough for a search
    api.onQuery('list_homes', pageOf(homes))
    api.onQuery('get_home', { ...homes[0], buildingArchived: false, canManage: true, version: 1, tenancies: [] }) // the mouse may rest on a row
    api.onQuery('get_building', { ...detail(third), officers: [], homeCount: 11 })
    await page.goto('/buildings?status=active')
    await link(page, third.name).click()

    await page.getByRole('searchbox', { name: 'Search homes' }).fill('flat')
    await expect(page).toHaveURL(/search=flat$/)
    await breadcrumb(page).getByRole('link', { name: 'Buildings' }).click()

    await expect(page).toHaveURL('/buildings?status=active')
  })

  test('leads to the plain list from a pasted link', async ({ page, api }) => {
    mockBuildings(api)

    await page.goto(`/buildings/${third.id}`)

    await expect(breadcrumb(page).getByRole('link', { name: 'Buildings' })).toHaveAttribute('href', '/buildings')
  })

  test('has no link to a list the user may not open', async ({ page, api }) => {
    api.signInAs({ roles: [], permissions: [] })

    await page.goto(`/buildings/${third.id}`)

    await expect(page.getByText('You have no access yet.')).toBeVisible()
    await expect(page.getByRole('link', { name: 'Buildings' })).toHaveCount(0)
  })

  test('names the record in the breadcrumb, the tab and the sidebar only while it is open', async ({ page, api }) => {
    mockBuildings(api)
    api.onQuery('list_rules', [])
    await page.goto(`/buildings/${third.id}`)
    await expect(breadcrumb(page)).toContainText(third.name)
    await expect(page).toHaveTitle(`${third.name} · AppTemplate`)
    await expect(nav(page).getByRole('link', { name: 'Buildings' })).toHaveAttribute('aria-current', 'true')

    await nav(page).getByRole('link', { name: 'Rules' }).click()

    await expect(breadcrumb(page)).toHaveText('Rules')
  })

  test('cuts off a long name in the breadcrumb on a phone', async ({ page, api }) => {
    const name = 'x'.repeat(200)
    mockBuildings(api)
    api.onQuery('get_building', { ...detail(third), name })
    await page.setViewportSize(phone)

    await page.goto(`/buildings/${third.id}`)

    await expect(heading(page, name)).toBeVisible()
    await expect(breadcrumb(page)).toContainText(name)
    await expectNoSidewaysScroll(page)
    const crumb = await breadcrumb(page).getByText(name).boundingBox()
    expect(crumb!.height).toBeLessThan(30) // one line
  })
})

test.describe('a change by someone else', () => {
  test('keeps the form of the first record when someone else creates one meanwhile', async ({ page, api }) => {
    mockBuildings(api, [])
    await page.goto('/buildings')
    await api.connected()
    await page.locator('[data-slot="empty"]').getByRole('button', { name: 'New building' }).click()
    await page.getByRole('dialog').getByRole('textbox', { name: 'Name' }).fill('Gamma')

    mockBuildings(api, [third])
    await api.change('Building', third.id)
    await expect(page.getByRole('link', { name: third.name, includeHidden: true })).toHaveCount(1)

    await expect(page.getByRole('dialog').getByRole('textbox', { name: 'Name' })).toHaveValue('Gamma')
  })

  test('keeps a review open when it removes the button that opened it', async ({ page, api }) => {
    mockBuildings(api)
    api.onAction('remove_building_officer')
    const officers = [{ id: '0199a000-0000-7000-8000-000000000301', name: 'priya' }]
    api.onQuery('get_building', { ...detail(third), officers })
    await page.goto(`/buildings/${third.id}`)
    await api.connected()
    await expect.poll(() => api.queried('get_building')).toBe(2) // the first load, and the refetch on connecting
    await page.getByRole('button', { name: 'Remove priya' }).click()
    const review = page.getByRole('dialog').getByText('Preview of remove_building_officer')
    await expect(review).toBeVisible()

    api.onQuery('get_building', { ...detail(third), version: 2 })
    await api.change('Building', third.id)
    await expect(page.locator('main').getByRole('button', { name: 'Remove priya', includeHidden: true })).toHaveCount(0)

    await expect(review).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(page.getByRole('dialog')).toBeHidden()
    await expect.poll(() => page.evaluate(() => document.activeElement?.tagName)).not.toBe('BODY')
  })
})

test.describe('the latest changes', () => {
  const change = (n: number): QueryResult<'get_history'>[number] => ({
    id: n,
    occurredAt: '2026-01-02T03:04:05Z',
    eventType: 'building.renamed',
    eventVersion: 1,
    payload: { buildingId: third.id, name: `Name ${n}` },
    action: 'rename_building',
    channel: 'mcp',
    client: null,
    executionId: '0199a000-0000-7000-8000-0000000000e1',
    userId: null,
    userName: 'bob',
    agentConnectionId: null,
    agentName: null,
    reason: null,
    traceId: null,
    aggregateVersion: n,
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
  const latest = (page: Page) => page.getByRole('region', { name: 'Latest changes' })

  test('are beside the content, and below it on a phone', async ({ page, api }) => {
    mockBuildings(api)
    api.onQuery('get_history', [7, 6, 5, 4, 3, 2, 1].map(change))
    await page.goto(`/buildings/${third.id}`)
    const homes = page.getByRole('region', { name: 'Homes' })
    const entries = latest(page).getByRole('listitem')

    await expect(entries).toHaveCount(5)
    await expect(entries.first()).toContainText('Renamed')
    await expect(entries.first()).toContainText('Name 7')
    await expect(entries.first()).toContainText('bob · AI agent')
    await expectAccessible(page)
    expect((await latest(page).boundingBox())!.x).toBeGreaterThan((await homes.boundingBox())!.x)

    await latest(page).getByRole('button', { name: 'Show all changes' }).click()
    await expect(page.getByRole('dialog').locator('ol > li')).toHaveCount(7)
    await page.keyboard.press('Escape')
    await expect(page.getByRole('dialog')).toHaveCount(0)

    await page.setViewportSize(phone)
    expect((await latest(page).boundingBox())!.y).toBeGreaterThan((await homes.boundingBox())!.y)
    await expectNoSidewaysScroll(page)
  })

  test('can be tried again after the server failed', async ({ page, api }) => {
    mockBuildings(api)
    await withoutStream(page)
    api.failQuery('get_history', 500, 'internal.unexpected')
    await page.goto(`/buildings/${third.id}`)
    await expect(latest(page).getByRole('alert')).toContainText('internal.unexpected')

    api.onQuery('get_history', [change(1)])
    await latest(page).getByRole('button', { name: 'Try again' }).click()

    await expect(latest(page).getByRole('listitem')).toHaveCount(1)
    await expect(latest(page).getByRole('alert')).toHaveCount(0)
  })

  test('are left out for a user who may not read history', async ({ page, api }) => {
    mockBuildings(api)
    api.signInAs({ permissions: ['buildings.read'] })
    await page.goto(`/buildings/${third.id}`)

    await expect(heading(page, third.name)).toBeVisible()
    await expect(latest(page)).toHaveCount(0)
    expect(api.queried('get_history')).toBe(0)
  })
})
