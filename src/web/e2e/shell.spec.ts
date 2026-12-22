import type { Page } from '@playwright/test'
import { expect, expectNoSidewaysScroll, phone, test } from './fixtures'

const bobId = '0199a000-0000-7000-8000-00000000000b'

const nav = (page: Page) => page.getByRole('navigation', { name: 'Main' })
const sidebar = (page: Page) => page.locator('[data-slot="sidebar"]')
const toggle = (page: Page) => page.getByRole('button', { name: 'Toggle Sidebar' })
const heading = (page: Page, name: string) => page.getByRole('heading', { level: 1, name })

test.beforeEach(({ api }) => {
  api.onQuery('list_users', { items: [], total: 0, counts: null })
  api.onQuery('list_rules', [])
})

test('shows the page for the address', async ({ page }) => {
  await page.goto('/admin/users')

  await expect(heading(page, 'Users')).toBeVisible()
})

test('shows a change by another user without a reload', async ({ page, api }) => {
  await page.clock.install()
  await page.goto('/admin/users')
  await expect(page.getByRole('heading', { name: 'No users yet' })).toBeVisible()
  await api.connected()
  await expect.poll(() => api.queried('list_users')).toBe(2) // the first load, and the refetch on connecting

  api.onQuery('list_users', { items: [{ id: bobId, name: 'bob', roles: [] }], total: 1, counts: null })
  await page.clock.runFor('05:00')
  expect(api.queried('list_users')).toBe(2) // nothing polls

  await api.change('User', bobId)
  await expect(page.getByText('bob')).toBeVisible()
})

test('fails on a request that has no mock', async ({ page }) => {
  test.fail()

  await page.goto('/admin/webhooks')
  await page.getByRole('button', { name: 'New webhook' }).first().click() // reads the events it can send

  await expect(page.getByRole('dialog')).toBeVisible()
})

test('fails on a resource that does not load, also after a request that should fail', async ({ page, api }) => {
  test.fail()
  api.failQuery('list_users', 0)
  await page.route('**/broken.png', (route) => route.abort('failed'))
  await page.goto('/admin/users')
  await expect(page.getByRole('button', { name: 'Try again' })).toBeVisible()

  await page.evaluate(() => new Promise((resolve) => (Object.assign(new Image(), { onerror: resolve }).src = '/broken.png')))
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

test('signs out, also without a role, and starts the app again', async ({ page, api }) => {
  api.signInAs({ roles: [], permissions: [] })
  let signedOut = 0
  await page.route('**/api/auth/sign-out', (route) => {
    signedOut++
    return route.fulfill({ status: 204 })
  })
  await page.goto('/admin/users')
  await page.getByRole('button', { name: 'Account: alice' }).click()

  await page.getByRole('menuitem', { name: 'Sign out' }).click()

  await expect(page).toHaveURL('/')
  await expect(page.getByText('You have no access yet.')).toBeVisible()
  expect(signedOut).toBe(1)
})

test('gives focus back to the toggle when the drawer closes', async ({ page }) => {
  await page.setViewportSize(phone)
  await page.goto('/admin/users')
  await toggle(page).click()
  await expect(page.getByRole('dialog')).toBeVisible()

  await page.keyboard.press('Escape')

  await expect(page.getByRole('dialog')).toBeHidden()
  await expect(toggle(page)).toBeFocused()
})

test('has a focus ring that stands out in the sidebar', async ({ page }) => {
  await page.goto('/admin/users')
  await expect(heading(page, 'Users')).toBeVisible()

  const contrast = await page.evaluate(() => {
    const context = document.createElement('canvas').getContext('2d')!
    const luminance = (token: string) => {
      context.fillStyle = getComputedStyle(document.documentElement).getPropertyValue(token)
      context.fillRect(0, 0, 1, 1)
      const [r, g, b] = [...context.getImageData(0, 0, 1, 1).data].map((value) => {
        const c = value / 255
        return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
      })
      return 0.2126 * r + 0.7152 * g + 0.0722 * b
    }
    return (luminance('--sidebar') + 0.05) / (luminance('--sidebar-ring') + 0.05)
  })

  expect(contrast).toBeGreaterThanOrEqual(3)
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
  await expect(page.getByRole('main')).toBeFocused()
})

test('opens as a drawer wherever the sidebar is hidden, also with a larger default font', async ({ page }) => {
  // At 20px, the breakpoint of 48rem is 960px: an 800px window gets the phone layout.
  const cdp = await page.context().newCDPSession(page)
  await cdp.send('Page.setFontSizes', { fontSizes: { standard: 20 } })
  await page.setViewportSize({ width: 800, height: 800 })
  await page.goto('/admin/users')
  await expect(nav(page)).toBeHidden()

  await toggle(page).click()

  await expect(page.getByRole('dialog').getByRole('link', { name: 'Rules' })).toBeVisible()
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
