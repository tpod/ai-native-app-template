import { expect, test } from './fixtures'

for (const scheme of ['light', 'dark'] as const) {
  test(`follows a system that prefers ${scheme}`, async ({ page, api }) => {
    api.onQuery('list_users', { items: [], total: 0, counts: null })
    await page.emulateMedia({ colorScheme: scheme })

    await page.goto('/admin/users')

    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    await expect(page.locator('html')).toHaveClass(new RegExp(`\\b${scheme}\\b`))
  })
}

test('keeps the chosen theme', async ({ page, api }) => {
  api.onQuery('list_users', { items: [], total: 0, counts: null })
  await page.emulateMedia({ colorScheme: 'light' })
  await page.goto('/admin/users')

  await page.getByRole('button', { name: 'Account: alice' }).click()
  await page.getByRole('menuitemradio', { name: 'Dark' }).click()
  await expect(page.locator('html')).toHaveClass(/\bdark\b/)
  await page.reload()

  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page.locator('html')).toHaveClass(/\bdark\b/)
})
