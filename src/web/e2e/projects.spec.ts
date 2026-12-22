import type { Page } from '@playwright/test'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, test, type MockApi } from './fixtures'

const id = '0199a000-0000-7000-8000-000000000001'
const taskId = '0199a000-0000-7000-8000-000000000002'
const alpha = { id, name: 'Alpha', status: 'active' as const, taskCount: 1, openTaskCount: 1 }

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

test('leads back to the page of the list the project was opened from', async ({ page, api }) => {
  mockProject(api)
  api.onQuery('list_projects', { ...pageOf([alpha]), total: 60 })
  await page.goto('/?page=3&status=active')

  await page.getByRole('link', { name: 'Alpha' }).click()
  await breadcrumb(page).getByRole('link', { name: 'Projects' }).click()

  await expect(page).toHaveURL('/?page=3&status=active')
  await expect(page.getByText('Page 3 of 3')).toBeVisible()
})

test('filters the list by status from the address', async ({ page, api }) => {
  api.onQuery('list_projects', pageOf([alpha]))

  await page.goto('/?status=active')

  await expect(page.getByRole('link', { name: 'Alpha' })).toBeVisible()
  expect(api.inputs('list_projects')[0].status).toEqual(['active'])
})

test('sorts by a computed column on the server', async ({ page, api }) => {
  mockProject(api)
  await page.goto('/')
  const open = page.getByRole('columnheader', { name: 'Open' }).getByRole('button')

  await open.click()
  await open.click()

  await expect(page).toHaveURL('/?sort=-openTaskCount')
  await expect.poll(() => api.inputs('list_projects').at(-1)).toMatchObject({ sort: 'open_task_count', descending: true })
})

test('still leads back to the filtered list after filtering the tasks', async ({ page, api }) => {
  mockProject(api)
  await page.goto('/?status=active')
  await page.getByRole('link', { name: 'Alpha' }).click()

  // The filter, not the sort header of the same name.
  await page.getByRole('button', { name: 'Done', exact: true }).and(page.locator('[aria-haspopup=dialog]')).click()
  await page.getByRole('dialog').getByRole('checkbox', { name: /^Open/ }).click()
  await page.keyboard.press('Escape')
  await expect(page).toHaveURL(/done=open$/)
  await breadcrumb(page).getByRole('link', { name: 'Projects' }).click()

  await expect(page).toHaveURL('/?status=active')
})

test('aligns numbers to the right', async ({ page, api }) => {
  mockProject(api)

  await page.goto('/')

  await expect(page.getByRole('cell', { name: '1' }).first()).toHaveCSS('text-align', 'right')
})

test('creates a project from the header button', async ({ page, api }) => {
  mockProject(api)
  api.onAction('create_project', { execute: { result: { id } } })
  await page.goto('/')

  await page.getByRole('button', { name: 'New project' }).click()
  await page.getByRole('dialog').getByRole('textbox', { name: 'Name' }).fill('Gamma')
  await page.getByRole('dialog').getByRole('button', { name: 'Review' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Create project' }).click()

  await expect(page.getByText('Project created')).toBeVisible()
  expect(api.calls.map((c) => [c.phase, c.body.name])).toEqual([
    ['preview', 'Gamma'],
    ['execute', 'Gamma'],
  ])
})

test('renames from the row menu, starting with the current name', async ({ page, api }) => {
  mockProject(api)
  await page.goto('/')

  await page.getByRole('button', { name: 'Actions for Alpha' }).click()
  await page.getByRole('menuitem', { name: 'Rename' }).click()

  await expect(page.getByRole('dialog').getByRole('textbox', { name: 'Name' })).toHaveValue('Alpha')
})

test('renames from the page menu, starting with the current name', async ({ page, api }) => {
  mockProject(api)
  await page.goto(`/projects/${id}`)

  await page.getByRole('button', { name: 'Actions for Alpha' }).click()
  await page.getByRole('menuitem', { name: 'Rename' }).click()

  await expect(page.getByRole('dialog').getByRole('textbox', { name: 'Name' })).toHaveValue('Alpha')
})

test('adds a task straight to the review, and is empty after', async ({ page, api }) => {
  mockProject(api)
  api.onAction('add_task')
  await page.goto(`/projects/${id}`)
  const field = page.getByRole('textbox', { name: 'New task' })

  await field.fill('Ship it')
  await page.getByRole('button', { name: 'Add task' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Add task' }).click()

  await expect(page.getByText('Task added')).toBeVisible()
  await expect(field).toHaveValue('')
  await expect(field).toBeFocused()
})

test('keeps the review of a new task open when Enter is pressed twice', async ({ page, api }) => {
  mockProject(api)
  api.onAction('add_task')
  await page.goto(`/projects/${id}`)

  await page.getByRole('textbox', { name: 'New task' }).fill('Ship it')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('dialog').getByText('Preview of add_task')).toBeVisible()
  await page.keyboard.press('Enter')

  await expect(page.getByRole('dialog').getByRole('heading', { name: 'Add task' })).toBeFocused()
  expect(api.calls.map(({ phase }) => phase)).toEqual(['preview'])
})

test('highlights a task that someone else completed', async ({ page, api }) => {
  mockProject(api)
  await page.goto(`/projects/${id}`)
  await api.connected()
  // The first load, and the refetch on connecting.
  await expect.poll(() => api.queried('get_project')).toBe(2)

  api.onQuery('get_project', { id, name: 'Alpha', status: 'active', version: 2, tasks: [{ id: taskId, title: 'Write it down', done: true }] })
  await api.change('Project', id)

  await expect(page.locator('tr[data-marked]')).toHaveCount(1)
  await expect(page.locator('tr[data-marked]')).toContainText('Write it down')
})

test('keeps the review of a task open when someone else completes it', async ({ page, api }) => {
  mockProject(api)
  api.onAction('complete_task')
  await page.goto(`/projects/${id}?done=open`)
  await api.connected()
  // The first load, and the refetch on connecting.
  await expect.poll(() => api.queried('get_project')).toBe(2)
  await page.getByRole('button', { name: 'Complete Write it down' }).click()
  await expect(page.getByRole('dialog').getByText('Preview of complete_task')).toBeVisible()

  api.onQuery('get_project', { id, name: 'Alpha', status: 'active', version: 2, tasks: [{ id: taskId, title: 'Write it down', done: true }] })
  await api.change('Project', id)
  await expect(page.getByRole('button', { name: 'Complete Write it down', includeHidden: true })).toHaveCount(0)

  await expect(page.getByRole('dialog').getByText('Preview of complete_task')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog')).toBeHidden()
  await expect.poll(() => page.evaluate(() => document.activeElement?.tagName)).not.toBe('BODY')
})

test('keeps the review of a new task open when someone else archives the project', async ({ page, api }) => {
  mockProject(api)
  api.onAction('add_task')
  await page.goto(`/projects/${id}`)
  await api.connected()
  // The first load, and the refetch on connecting.
  await expect.poll(() => api.queried('get_project')).toBe(2)
  await page.getByLabel('New task').fill('Check it')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('dialog').getByText('Preview of add_task')).toBeVisible()

  api.onQuery('get_project', { id, name: 'Alpha', status: 'archived', version: 2, tasks: [] })
  await api.change('Project', id)
  await expect(page.getByRole('textbox', { name: 'New task', includeHidden: true })).toHaveCount(0)

  await expect(page.getByRole('dialog').getByText('Preview of add_task')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('main')).toBeFocused()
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
