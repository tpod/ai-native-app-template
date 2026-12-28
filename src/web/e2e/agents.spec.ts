import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, problem, test, type MockApi } from './fixtures'

type Agent = QueryResult<'list_agent_connections'>['items'][number]

const id = '0199a000-0000-7000-8000-000000000001'
const laptop: Agent = {
  id,
  name: 'Claude Code on laptop',
  permissions: ['settings.read', 'users.manage', 'users.read'],
  lastDay: '2030-03-31',
  status: 'active',
  lastUsedAt: null,
}
const grantable: QueryResult<'list_agent_permissions'> = [
  { permission: 'history.read', kind: 'read', actions: ['get_history'] },
  { permission: 'settings.read', kind: 'read', actions: ['list_settings'] },
  { permission: 'users.manage', kind: 'change', actions: ['grant_role'] },
  { permission: 'users.read', kind: 'read', actions: ['list_users'] },
]
const token = 'agt_0199a00000007000800000000000000a_abcdefghijklmnopqrstuvwxyz0123456789ABCDEFG'

const dialog = (page: Page) => page.getByRole('dialog')
const area = (page: Page, name: string) => dialog(page).getByRole('radiogroup', { name })
const choose = (page: Page, name: string, level: string) => area(page, name).getByRole('radio', { name: level, exact: true }).click()

function mock(api: MockApi, ...agents: Agent[]) {
  api.onQuery('list_agent_connections', pageOf(agents))
  api.onQuery('list_agent_permissions', grantable)
}

async function openForm(page: Page) {
  await page.goto('/agents')
  await page.getByRole('button', { name: 'Connect agent' }).first().click()
  await expect(area(page, 'Settings')).toBeVisible()
}

async function openItem(page: Page, item: string, name = laptop.name) {
  await page.getByRole('button', { name: `Actions for ${name}` }).click()
  await page.getByRole('menuitem', { name: item }).click()
}

async function connect(page: Page, api: MockApi) {
  api.onAction('create_agent_connection', { execute: { result: { id, name: laptop.name, token } } })
  await openForm(page)
  await dialog(page).getByRole('textbox', { name: 'Name' }).fill(laptop.name)
  await dialog(page).getByRole('button', { name: 'Review' }).click()
  await dialog(page).getByRole('button', { name: 'Connect agent' }).click()
  await expect(dialog(page).getByRole('heading', { name: 'Connect your agent' })).toBeVisible()
}

test('connects an agent and shows its token once', async ({ page, api }) => {
  mock(api)
  await connect(page, api)

  const { origin } = new URL(page.url())
  await expect(dialog(page).getByRole('textbox', { name: 'Claude Code' })).toHaveValue(
    `claude mcp add --transport http app ${origin}/mcp --header "Authorization: Bearer ${token}"`,
  )
  await expect(dialog(page).getByRole('textbox', { name: 'Codex', exact: true })).toHaveValue(
    `codex mcp add app --url ${origin}/mcp --bearer-token-env-var APP_MCP_TOKEN`,
  )
  await expect(dialog(page).getByRole('textbox', { name: 'Codex token' })).toHaveValue(`export APP_MCP_TOKEN=${token}`)
  await expect(dialog(page).getByRole('textbox', { name: 'Token', exact: true })).toHaveValue(token)

  await page.keyboard.press('Escape')
  await expect(dialog(page)).toBeVisible()
  await dialog(page).getByRole('button', { name: 'I have stored it' }).click()
  await expect(dialog(page)).toHaveCount(0)
  expect(await page.content()).not.toContain('agt_')
})

test('starts with reading what explains the app, for 90 days', async ({ page, api }) => {
  await page.clock.setFixedTime('2026-01-01T12:00:00Z')
  mock(api)
  api.onAction('create_agent_connection')
  await openForm(page)

  await expect(area(page, 'History').getByRole('radio', { name: 'Read' })).toBeChecked()
  await expect(area(page, 'Users and roles').getByRole('radio', { name: 'None' })).toBeChecked()
  await expect(dialog(page).getByRole('button', { name: 'Review' })).toBeDisabled()
  await dialog(page).getByRole('textbox', { name: 'Name' }).fill('Laptop')
  await choose(page, 'Users and roles', 'Read and change')
  await dialog(page).getByRole('button', { name: 'Review' }).click()

  await expect(dialog(page)).toContainText('Step 2 of 2')
  expect(api.calls[0].body).toEqual({
    name: 'Laptop',
    permissions: ['history.read', 'settings.read', 'users.read', 'users.manage'],
    lastDay: '2026-04-01',
  })
})

test('needs something the agent may do', async ({ page, api }) => {
  mock(api)
  await openForm(page)
  await dialog(page).getByRole('textbox', { name: 'Name' }).fill('Laptop')
  await expect(dialog(page).getByRole('button', { name: 'Review' })).toBeEnabled()

  await choose(page, 'History', 'None')
  await choose(page, 'Settings', 'None')

  await expect(dialog(page).getByRole('button', { name: 'Review' })).toBeDisabled()
})

test('offers only what the user may do', async ({ page, api }) => {
  mock(api)
  api.onQuery('list_agent_permissions', [grantable[1]])
  await openForm(page)

  await expect(dialog(page).getByRole('radiogroup')).toHaveCount(1)
  await expect(dialog(page).getByRole('radio', { name: /change/i })).toHaveCount(0)
})

test('shows a refused name at its field', async ({ page, api }) => {
  mock(api)
  api.onAction('create_agent_connection', {
    preview: problem(422, 'validation.failed', { fields: [{ field: 'name', code: 'agent_name.too_long', message: 'Too long.', suggestion: '' }] }),
  })
  await openForm(page)
  await dialog(page).getByRole('textbox', { name: 'Name' }).fill('x'.repeat(101))
  await dialog(page).getByRole('button', { name: 'Review' }).click()

  await expect(dialog(page).getByText('Too long.')).toBeVisible()
  await expect(dialog(page).getByRole('textbox', { name: 'Name' })).toBeFocused()
})

test('edits what an agent may do', async ({ page, api }) => {
  mock(api, laptop)
  api.onAction('update_agent_connection', {
    preview: {
      changes: [{ entity: 'AgentConnection', id, field: 'permissions', op: 'modified', before: 'settings.read,users.manage,users.read', after: 'settings.read,users.read' }],
    },
  })
  await page.goto('/agents')
  await openItem(page, 'Edit')

  await expect(area(page, 'Users and roles').getByRole('radio', { name: 'Read and change' })).toBeChecked()
  await choose(page, 'Users and roles', 'Read')
  await dialog(page).getByRole('button', { name: 'Review' }).click()

  await expect(dialog(page)).toContainText('Settings: read; Users and roles: read and change')
  expect(api.calls[0].body).toEqual({ connectionId: id, name: laptop.name, permissions: ['settings.read', 'users.read'] })
  await dialog(page).getByRole('button', { name: `Edit ${laptop.name}` }).click()
  await expect(page.getByText('Agent changed')).toBeVisible()
})

test('renames an agent without allowing it more', async ({ page, api }) => {
  mock(api, { ...laptop, permissions: ['users.manage'] })
  api.onAction('update_agent_connection')
  await page.goto('/agents')
  await openItem(page, 'Edit')

  await expect(area(page, 'Users and roles').getByRole('radio', { name: 'As it is now' })).toBeChecked()
  await choose(page, 'Users and roles', 'Read')
  await choose(page, 'Users and roles', 'As it is now')
  await dialog(page).getByRole('textbox', { name: 'Name' }).fill('Desktop')
  await dialog(page).getByRole('button', { name: 'Review' }).click()

  await expect.poll(() => api.calls[0]?.body).toEqual({ connectionId: id, name: 'Desktop', permissions: ['users.manage'] })
})

test('disconnects an agent', async ({ page, api }) => {
  mock(api, laptop)
  api.onAction('disconnect_agent_connection')
  await page.goto('/agents')
  await openItem(page, 'Disconnect')
  await dialog(page).getByRole('button', { name: `Disconnect ${laptop.name}` }).click()

  await expect(page.getByText('Agent disconnected')).toBeVisible()
  expect(api.calls.map((c) => [c.phase, c.body.connectionId])).toEqual([
    ['preview', id],
    ['execute', id],
  ])
})

test('shows an ended agent, which cannot be edited', async ({ page, api }) => {
  mock(api, { ...laptop, status: 'ended', lastDay: '2025-12-31' })
  await page.goto('/agents')

  await expect(page.getByRole('row', { name: /laptop/ })).toContainText('Ended')
  await page.getByRole('button', { name: `Actions for ${laptop.name}` }).click()
  await expect(page.getByRole('menuitem', { name: 'Edit' })).toContainText('Its last day has passed.')
})

test("shows an administrator everyone's agents, without editing", async ({ page, api }) => {
  api.onQuery('list_all_agent_connections', pageOf([{ ...laptop, userId: id, userName: 'simon' }]))
  await page.goto('/admin/agents')

  await expect(page.getByRole('row', { name: /laptop/ })).toContainText('simon')
  await page.getByRole('button', { name: `Actions for ${laptop.name} of simon` }).click()
  await expect(page.getByRole('menuitem')).toHaveText(['Business history', 'Disconnect'])

  // Two users may both have a "Laptop".
  api.onAction('disconnect_agent_connection')
  await page.getByRole('menuitem', { name: 'Disconnect' }).click()
  await expect(dialog(page).getByRole('heading', { name: `Disconnect ${laptop.name} of simon` })).toBeVisible()
})

test('reads the last use again when the page is opened again', async ({ page, api }) => {
  mock(api, laptop)
  await page.goto('/agents')
  await api.connected()
  await expect(page.getByRole('row', { name: /laptop/ })).toContainText('Never')

  api.onQuery('list_agent_connections', pageOf([{ ...laptop, name: 'Used laptop', lastUsedAt: '2026-01-01T00:00:00Z' }]))
  await page.getByRole('link', { name: 'Users' }).click()
  await expect(page.getByRole('heading', { level: 1, name: 'Users' })).toBeVisible()
  await page.getByRole('link', { name: 'My agents' }).click()

  await expect(page.getByRole('row', { name: /Used laptop/ })).not.toContainText('Never')
})

test('leaves the page out without the permission', async ({ page, api }) => {
  api.signInAs({ permissions: ['rules.read'] })
  api.onQuery('list_rules', [])
  await page.goto('/agents')

  await expect(page.getByRole('heading', { name: 'No access' })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Rules' })).toBeVisible()
  // The breadcrumb still names the page.
  await expect(page.getByRole('link', { name: 'My agents', disabled: false })).toHaveCount(0)
})

test('fits a phone', async ({ page, api }) => {
  await page.setViewportSize(phone)
  mock(api, laptop)
  await connect(page, api)
  await expectNoSidewaysScroll(page)
  await dialog(page).getByRole('button', { name: 'I have stored it' }).click()

  await expect(page.getByText('Users and roles: read and change')).toBeVisible()
  await expectNoSidewaysScroll(page)
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme })

    test('the pages and dialogs are accessible', async ({ page, api }) => {
      api.onQuery('list_all_agent_connections', pageOf([{ ...laptop, userId: id, userName: 'simon' }]))
      await page.goto('/admin/agents')
      await expect(page.getByText('simon')).toBeVisible()
      await expectAccessible(page)

      mock(api, { ...laptop, status: 'ended' })
      await openForm(page)
      await expectAccessible(page)
      await page.keyboard.press('Escape')
      await connect(page, api)
      await expectAccessible(page)
      await dialog(page).getByRole('button', { name: 'I have stored it' }).click()
      await expect(dialog(page)).toHaveCount(0)
      await expectAccessible(page)
    })
  })
}
