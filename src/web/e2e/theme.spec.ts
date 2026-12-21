import { expect, test } from './fixtures'

for (const scheme of ['light', 'dark'] as const) {
  test(`follows a system that prefers ${scheme}`, async ({ page, api }) => {
    api.onQuery('list_users', [])
    await page.emulateMedia({ colorScheme: scheme })

    await page.goto('/admin/users')

    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    await expect(page.locator('html')).toHaveClass(new RegExp(`\\b${scheme}\\b`))
  })
}
