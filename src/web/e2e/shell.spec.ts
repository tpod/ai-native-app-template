import type { Page } from '@playwright/test'
import { expect, expectNoSidewaysScroll, phone, test } from './fixtures'

const bobId = '0199a000-0000-7000-8000-00000000000b'

const nav = (page: Page) => page.getByRole('navigation', { name: 'Main' })
const sidebar = (page: Page) => page.locator('[data-slot="sidebar"]')
const toggle = (page: Page) => page.getByRole('button', { name: 'Toggle Sidebar' })
const heading = (page: Page, name: string) => page.getByRole('heading', { level: 1, name })

test.beforeEach(({ api }) => {
  api.onQuery('list_users', [])
  api.onQuery('list_rules', [])
})

test('shows the page for the address', async ({ page }) => {
  await page.goto('/admin/users')

  await expect(heading(page, 'Users')).toBeVisible()
})

test('shows a change by another user without a reload', async ({ page, api }) => {
  await page.goto('/admin/users')
  await expect(page.getByText('No users yet.')).toBeVisible()
  await api.connected()

  api.onQuery('list_users', [{ id: bobId, name: 'bob', roles: [] }])
  await page.waitForTimeout(500)
  await expect(page.getByText('bob')).toBeHidden() // nothing polls

  await api.change('User', bobId)
  await expect(page.getByText('bob')).toBeVisible()
})

test('fails on a request that has no mock', async ({ page }) => {
  test.fail()

  await page.goto('/admin/webhooks')

  await expect(heading(page, 'Webhooks')).toBeVisible()
})

test('lists the pages and marks the current one', async ({ page }) => {
  await page.goto('/admin/users')

  for (const name of ['Rules', 'Webhooks', 'Users']) {
    await expect(nav(page).getByRole('link', { name })).toBeVisible()
  }
  await expect(nav(page).getByRole('link', { name: 'Users' })).toHaveAttribute('aria-current', 'page')
  await expect(nav(page).getByRole('link', { name: 'Rules' })).not.toHaveAttribute('aria-current')
})

test('shows a user without roles the shell only', async ({ page, api }) => {
  api.signInAs({ roles: [], permissions: [] })

  await page.goto('/admin/users')

  await expect(page.getByText('You have no access yet. Ask an administrator for a role.')).toBeVisible()
  await expect(nav(page).getByRole('link')).toHaveCount(0)
  await page.getByRole('button', { name: 'Account: alice' }).click()
  await expect(page.getByRole('menuitem', { name: 'Sign out' })).toBeVisible()
})

test('remembers a collapsed sidebar', async ({ page }) => {
  await page.goto('/admin/users')
  await expect(sidebar(page)).toHaveAttribute('data-state', 'expanded')

  await toggle(page).click()
  await page.reload()

  await expect(sidebar(page)).toHaveAttribute('data-state', 'collapsed')
  await nav(page).getByRole('link', { name: 'Users' }).hover()
  await expect(page.getByRole('tooltip', { name: 'Users' })).toBeVisible()
})

test('toggles the sidebar from the keyboard', async ({ page }) => {
  await page.goto('/admin/users')
  await expect(sidebar(page)).toHaveAttribute('data-state', 'expanded')

  await page.keyboard.press('Control+b')

  await expect(sidebar(page)).toHaveAttribute('data-state', 'collapsed')
})

test('skips to the content', async ({ page }) => {
  await page.goto('/rules?search=owner')
  await expect(heading(page, 'Business rules')).toBeVisible()

  await page.keyboard.press('Tab')
  await expect(page.getByRole('link', { name: 'Skip to content' })).toBeFocused()
  await page.keyboard.press('Enter')

  await expect(page.getByRole('main')).toBeFocused()
  await expect(page).toHaveURL('/rules?search=owner')
})

test('moves focus to the content after navigation', async ({ page }) => {
  await page.goto('/admin/users')

  await nav(page).getByRole('link', { name: 'Rules' }).click()

  await expect(heading(page, 'Business rules')).toBeVisible()
  await expect(page.getByRole('main')).toBeFocused()
})

test('opens as a drawer on a phone and closes after navigation', async ({ page }) => {
  await page.setViewportSize(phone)
  await page.goto('/admin/users')
  await expect(heading(page, 'Users')).toBeVisible()
  await expect(nav(page)).toBeHidden()

  await toggle(page).click()
  await page.getByRole('dialog').getByRole('link', { name: 'Rules' }).click()

  await expect(heading(page, 'Business rules')).toBeVisible()
  await expect(page.getByRole('dialog')).toBeHidden()
})

test('cuts off a long user name', async ({ page, api }) => {
  const name = 'x'.repeat(200)
  api.signInAs({ name })
  await page.goto('/admin/users')
  await page.getByRole('button', { name: `Account: ${name}` }).click()
  await expect(page.getByRole('menu')).toBeVisible()
  await expectNoSidewaysScroll(page)
  await page.keyboard.press('Escape')

  await page.setViewportSize(phone)
  await expect(nav(page)).toBeHidden()
  await expectNoSidewaysScroll(page)
  await toggle(page).click()

  const account = await page.getByRole('button', { name: `Account: ${name}` }).boundingBox()
  expect(account!.width).toBeLessThan(phone.width)
  await expectNoSidewaysScroll(page)
})
