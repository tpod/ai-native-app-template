import type { Page } from '@playwright/test'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, test, type MockApi, withoutStream } from './fixtures'
import { limit } from './setting-mocks'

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
  const project = { id, name, status: 'active' as const, version: 1, tasks: [{ id: taskId, title: 'Write it down', done: false }] }
  api.onQuery('get_project', project)
  api.onQuery('get_projects', [project])
  api.onQuery('get_history', [])
}

const many = Array.from({ length: 30 }, (_, i) => {
  const number = String(i + 1).padStart(2, '0')
  return { id: `0199a000-0000-7000-8000-0000000000${number}`, name: `Project ${number}`, status: 'active' as const, taskCount: 0, openTaskCount: 0 }
})

/** Lists these projects in pages, and answers for each of them. */
function mockProjects(api: MockApi, projects: typeof many) {
  const detail = (projectId: string) => ({ id: projectId, name: projects.find((p) => p.id === projectId)!.name, status: 'active' as const, version: 1, tasks: [] })
  api.onQuery('list_projects', ({ page }) => {
    const start = (Number(page) - 1) * 25
    return { items: projects.slice(start, start + 25), total: projects.length, counts: null }
  })
  api.onQuery('get_project', ({ projectId }) => detail(projectId))
  api.onQuery('get_projects', ({ projectIds }) => projectIds.map(detail))
  api.onQuery('get_history', [])
}

/** From here on nothing answers in time, so what is shown was there already. */
function stopAnswering(api: MockApi) {
  api.onQuery('get_project', { id, name: 'Too late', status: 'active', version: 1, tasks: [] }, { delayMs: 60_000 })
}

const link = (page: Page, name: string) => page.getByRole('link', { name, exact: true })
const pagesAsked = (api: MockApi) => new Set(api.inputs('list_projects').map((input) => input.page))

test('loads a project when the mouse rests on its row, so it opens at once', async ({ page, api }) => {
  mockProjects(api, many)
  await page.goto('/')
  await api.connected()
  await expect(link(page, 'Project 03')).toBeVisible()

  const answered = page.waitForResponse('**/api/queries/get_project')
  await link(page, 'Project 03').hover()
  await answered
  stopAnswering(api)
  await link(page, 'Project 03').click()

  await expect(page.getByRole('heading', { level: 1, name: 'Project 03' })).toBeVisible()
  expect(api.inputs('get_project')).toEqual([{ projectId: many[2].id }])
})

test('loads a project when its row gets focus', async ({ page, api }) => {
  mockProjects(api, many)
  await page.goto('/')
  await api.connected()

  await link(page, 'Project 03').focus()

  await expect.poll(() => api.inputs('get_project')).toEqual([{ projectId: many[2].id }])
})

test('loads all projects of a list of five in one request', async ({ page, api }) => {
  mockProjects(api, many.slice(0, 5))
  const answered = page.waitForResponse('**/api/queries/get_projects')
  await page.goto('/')
  await answered
  stopAnswering(api)

  await link(page, 'Project 05').click()

  await expect(page.getByRole('heading', { level: 1, name: 'Project 05' })).toBeVisible()
  expect(api.inputs('get_projects')).toEqual([{ projectIds: many.slice(0, 5).map((p) => p.id) }])
  expect(api.queried('get_project')).toBe(0)
})

test('loads the next page of a longer list, but none of its projects', async ({ page, api }) => {
  mockProjects(api, many)

  await page.goto('/')

  await expect.poll(() => pagesAsked(api)).toEqual(new Set([1, 2]))
  await page.waitForTimeout(300) // the projects would have been asked for before the next page
  expect(api.queried('get_projects')).toBe(0)
  expect(api.queried('get_project')).toBe(0)
})

test('loads the projects of a page that a filter narrowed', async ({ page, api }) => {
  mockProjects(api, many)

  await page.goto('/?status=active')

  await expect.poll(() => api.inputs('get_projects')).toEqual([{ projectIds: many.slice(0, 25).map((p) => p.id) }])
})

test('does not load the projects of rows that are about to be replaced', async ({ page, api }) => {
  mockProjects(api, many)
  await page.goto('/')
  await expect.poll(() => pagesAsked(api)).toEqual(new Set([1, 2]))
  api.onQuery('list_projects', { ...pageOf(many.slice(28)), total: 2 }, { delayMs: 1000 })

  await page.getByRole('searchbox', { name: 'Search projects' }).fill('29')
  await expect(page.locator('[aria-busy=true]')).toBeVisible()

  await expect.poll(() => api.queried('get_projects')).toBe(1)
  expect(api.inputs('get_projects')).toEqual([{ projectIds: many.slice(28).map((p) => p.id) }])
})

test('keeps a project that was just viewed up to date, so it is right on the way back', async ({ page, api }) => {
  mockProjects(api, many)
  await page.goto(`/projects/${many[2].id}`)
  await expect(page.getByRole('heading', { level: 1, name: 'Project 03' })).toBeVisible()
  await api.connected()
  await expect.poll(() => api.queried('get_project')).toBe(2) // the first load, and the refetch on connecting
  await breadcrumb(page).getByRole('link', { name: 'Projects' }).click()
  await expect(link(page, 'Project 03')).toBeVisible()

  api.onQuery('get_project', { id: many[2].id, name: 'Renamed', status: 'active', version: 2, tasks: [] })
  await api.change('Project', many[2].id)
  await expect.poll(() => api.queried('get_project')).toBe(3)
  stopAnswering(api)
  await page.goBack()

  await expect(page.getByRole('heading', { level: 1, name: 'Renamed' })).toBeVisible()
})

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
  mockProject(api)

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
  const tasks = Array.from({ length: 11 }, (_, i) => ({ id: `t${i}`, title: `Task ${i}`, done: false })) // enough for filters
  const project = { id, name: 'Alpha', status: 'active' as const, version: 1, tasks }
  api.onQuery('get_project', project)
  api.onQuery('get_projects', [project])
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

/** The open-task limit of the project, as the server answers a user who may or may not change it. */
const limitFor = (scope: boolean) => [{ ...limit, name: 'project.open_task_limit', levels: ['standard', 'project'], canChange: { standard: false, scope } }]
const limitItems = ['Open-task limit', 'Use the standard open-task limit']

test('the open-task limit shows only when the server allows it', async ({ page, api }) => {
  api.signInAs({ roles: ['member'], permissions: ['projects.read', 'projects.write', 'settings.read', 'settings.change'] })
  mockProject(api)
  api.onQuery('list_settings', limitFor(true))
  await page.goto(`/projects/${id}`)
  await page.getByRole('button', { name: 'Actions for Alpha' }).click()
  for (const name of limitItems) await expect(page.getByRole('menuitem', { name, exact: true })).toBeVisible()
  expect(api.inputs('list_settings')[0]).toEqual({ level: 'project', scopeId: id })

  api.onQuery('list_settings', limitFor(false))
  await page.reload()
  await page.getByRole('button', { name: 'Actions for Alpha' }).click()
  await expect(page.getByRole('menuitem', { name: 'Rename' })).toBeVisible()
  // The answer that leaves the items out is the second one, so wait until it has been asked for.
  await expect.poll(() => api.queried('list_settings')).toBeGreaterThan(1)
  for (const name of limitItems) await expect(page.getByRole('menuitem', { name, exact: true })).toHaveCount(0)
})

test('the project page does not ask for settings the user may not read', async ({ page, api }) => {
  api.signInAs({ roles: ['member'], permissions: ['projects.read', 'projects.write'] })
  mockProject(api)
  await page.goto(`/projects/${id}`)
  await page.getByRole('button', { name: 'Actions for Alpha' }).click()

  await expect(page.getByRole('menuitem', { name: 'Rename' })).toBeVisible()
  expect(api.queried('list_settings')).toBe(0)
})

test("changes the project's own open-task limit from the page menu", async ({ page, api }) => {
  mockProject(api)
  api.onQuery('list_settings', limitFor(true))
  api.onAction('change_setting')
  await page.goto(`/projects/${id}`)

  await page.getByRole('button', { name: 'Actions for Alpha' }).click()
  await page.getByRole('menuitem', { name: 'Open-task limit', exact: true }).click()
  await page.getByRole('dialog').getByLabel(/^Value/).fill('3')
  await page.getByRole('dialog').getByRole('button', { name: 'Review' }).click()
  await page.getByRole('dialog').getByRole('button', { name: /^Change/ }).click()

  await expect(page.getByText('Setting changed')).toBeVisible()
  expect(api.calls[0].body).toMatchObject({ name: 'project.open_task_limit', value: '3', level: 'project', scopeId: id, startsOn: null })
})

test('a project follows the standard open-task limit again from the page menu', async ({ page, api }) => {
  mockProject(api)
  api.onQuery('list_settings', limitFor(true))
  api.onAction('reset_setting')
  await page.goto(`/projects/${id}`)

  await page.getByRole('button', { name: 'Actions for Alpha' }).click()
  await page.getByRole('menuitem', { name: 'Use the standard open-task limit' }).click()
  await page.getByRole('dialog').getByRole('button', { name: /^Use the standard/ }).click()

  await expect(page.getByText('Setting reset')).toBeVisible()
  expect(api.calls[0].body).toMatchObject({ name: 'project.open_task_limit', level: 'project', scopeId: id })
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

test('shows an archived project what it can no longer do, and why', async ({ page, api }) => {
  mockProject(api)
  api.onQuery('get_project', { id, name: 'Alpha', status: 'archived', version: 2, tasks: [{ id: taskId, title: 'Write it down', done: false }] })
  await page.goto(`/projects/${id}`)
  await expect(page.getByText('This project is archived, so it can no longer be changed.')).toBeVisible()
  await expect(page.getByRole('button', { name: /^Complete/ })).toHaveCount(0)

  await page.getByRole('button', { name: 'Actions for Alpha' }).click()

  for (const name of ['Rename', 'Archive']) {
    await expect(page.getByRole('menuitem', { name: `${name} This project is archived.` })).toHaveAttribute('aria-disabled', 'true')
  }
})

test('keeps the form of the first project when someone else creates one meanwhile', async ({ page, api }) => {
  mockProject(api)
  api.onQuery('list_projects', pageOf([]))
  await page.goto('/')
  await api.connected()
  await page.locator('[data-slot="empty"]').getByRole('button', { name: 'New project' }).click()
  await page.getByRole('dialog').getByRole('textbox', { name: 'Name' }).fill('Gamma')

  api.onQuery('list_projects', pageOf([alpha]))
  await api.change('Project', id)
  await expect(page.getByRole('link', { name: 'Alpha', includeHidden: true })).toHaveCount(1)

  await expect(page.getByRole('dialog').getByRole('textbox', { name: 'Name' })).toHaveValue('Gamma')
})

const change = (n: number) => ({
  id: n,
  occurredAt: '2026-01-02T03:04:05Z',
  eventType: 'project.task_added',
  eventVersion: 1,
  payload: { projectId: id, taskId, title: `Task ${n}` },
  action: 'add_task',
  channel: 'mcp',
  client: null,
  executionId: '0199a000-0000-7000-8000-0000000000e1',
  userId: null,
  userName: 'bob',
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
})

test('shows the latest changes beside the tasks, and below them on a phone', async ({ page, api }) => {
  mockProject(api)
  api.onQuery('get_history', [7, 6, 5, 4, 3, 2, 1].map(change))
  await page.goto(`/projects/${id}`)
  const latest = page.getByRole('region', { name: 'Latest changes' })
  const tasks = page.getByRole('table')

  await expect(latest.getByRole('listitem')).toHaveCount(5)
  await expect(latest.getByRole('listitem').first()).toContainText('Task added')
  await expect(latest.getByRole('listitem').first()).toContainText('Task 7')
  await expect(latest.getByRole('listitem').first()).toContainText('bob · AI agent')
  await expectAccessible(page)
  expect((await latest.boundingBox())!.x).toBeGreaterThan((await tasks.boundingBox())!.x)

  await latest.getByRole('button', { name: 'Show all changes' }).click()
  await expect(page.getByRole('dialog').locator('ol > li')).toHaveCount(7)
  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog')).toHaveCount(0)

  await page.setViewportSize(phone)
  expect((await latest.boundingBox())!.y).toBeGreaterThan((await tasks.boundingBox())!.y)
  await expectNoSidewaysScroll(page)
})

test('tries the latest changes again after the server failed', async ({ page, api }) => {
  mockProject(api)
  await withoutStream(page)
  api.failQuery('get_history', 500, 'internal.unexpected')
  await page.goto(`/projects/${id}`)
  const latest = page.getByRole('region', { name: 'Latest changes' })
  await expect(latest.getByRole('alert')).toContainText('internal.unexpected')

  api.onQuery('get_history', [change(1)])
  await latest.getByRole('button', { name: 'Try again' }).click()

  await expect(latest.getByRole('listitem')).toHaveCount(1)
  await expect(latest.getByRole('alert')).toHaveCount(0)
})

test('leaves the latest changes out for a user who may not read history', async ({ page, api }) => {
  mockProject(api)
  api.signInAs({ permissions: ['projects.read'] })
  await page.goto(`/projects/${id}`)

  await expect(page.getByText('Write it down')).toBeVisible()
  await expect(page.getByText('Latest changes')).toHaveCount(0)
  expect(api.queried('get_history')).toBe(0)
})
