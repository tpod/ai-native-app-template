import type { Page } from '@playwright/test'
import { expect, expectAccessible, expectNoSidewaysScroll, phone, test, type MockApi } from './fixtures'

const id = '0199a000-0000-7000-8000-000000000001'
const taskId = '0199a000-0000-7000-8000-000000000002'

const nav = (page: Page) => page.getByRole('navigation', { name: 'Main' })
const breadcrumb = (page: Page) => page.getByRole('navigation', { name: 'breadcrumb' })

function mockProject(api: MockApi, name = 'Alpha') {
  api.onQuery('list_projects', {
    items: [{ id, name, status: 'active', taskCount: 1, openTaskCount: 1 }],
    total: 1,
    counts: null,
  })
  api.onQuery('get_project', { id, name, status: 'active', version: 1, tasks: [{ id: taskId, title: 'Write it down', done: false }] })
}

test('leads back to the filtered list', async ({ page, api }) => {
  mockProject(api)
  await page.goto('/?status=active')

  await page.getByRole('link', { name: 'Alpha' }).click()
  await expect(breadcrumb(page).getByText('Alpha')).toHaveAttribute('aria-current', 'page')
  await breadcrumb(page).getByRole('link', { name: 'Projects' }).click()

  await expect(page).toHaveURL('/?status=active')
})

test('leads to the plain list from a pasted link', async ({ page, api }) => {
  mockProject(api)

  await page.goto(`/projects/${id}`)

  await expect(breadcrumb(page).getByRole('link', { name: 'Projects' })).toHaveAttribute('href', '/')
})

test('has no breadcrumb to a list the user may not open', async ({ page, api }) => {
  api.signInAs({ roles: [], permissions: [] })

  await page.goto(`/projects/${id}`)

  await expect(page.getByText('You have no access yet.')).toBeVisible()
  await expect(page.getByRole('link', { name: 'Projects' })).toHaveCount(0)
})

test('drops the record from the breadcrumb on another page', async ({ page, api }) => {
  mockProject(api)
  api.onQuery('list_rules', [])
  await page.goto(`/projects/${id}`)
  await expect(breadcrumb(page)).toContainText('Alpha')

  await nav(page).getByRole('link', { name: 'Rules' }).click()

  await expect(breadcrumb(page)).toHaveText('Rules')
})

test('cuts off a long name in the breadcrumb on a phone', async ({ page, api }) => {
  const name = 'x'.repeat(200)
  mockProject(api, name)
  await page.setViewportSize(phone)

  await page.goto(`/projects/${id}`)

  await expect(page.getByRole('heading', { level: 1, name })).toBeVisible()
  await expect(breadcrumb(page)).toContainText(name)
  await expectNoSidewaysScroll(page)
  const crumb = await breadcrumb(page).getByText(name).boundingBox()
  expect(crumb!.height).toBeLessThan(30) // one line
})

test('names the tab after the project', async ({ page, api }) => {
  mockProject(api)

  await page.goto(`/projects/${id}`)

  await expect(page).toHaveTitle('Alpha · AppTemplate')
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    test('the list and a project are accessible', async ({ page, api }) => {
      mockProject(api)
      await page.goto('/')
      await expect(page.getByRole('link', { name: 'Alpha' })).toBeVisible()
      await expectAccessible(page)

      await page.getByRole('link', { name: 'Alpha' }).click()

      await expect(page.getByText('Write it down')).toBeVisible()
      await expectAccessible(page)
    })
  })
}

test('marks the list as current in the sidebar, also on a project', async ({ page, api }) => {
  mockProject(api)
  await page.goto('/')
  await expect(nav(page).getByRole('link', { name: 'Projects' })).toHaveAttribute('aria-current', 'page')

  await page.getByRole('link', { name: 'Alpha' }).click()

  await expect(nav(page).getByRole('link', { name: 'Projects' })).toHaveAttribute('aria-current', 'true')
})
