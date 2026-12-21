import { expect, test } from './fixtures'

const bobId = '0199a000-0000-7000-8000-00000000000b'

test('shows the page for the address', async ({ page, api }) => {
  api.onQuery('list_users', [])

  await page.goto('/admin/users')

  await expect(page.getByRole('heading', { level: 1, name: 'Users' })).toBeVisible()
})

test('shows a change by another user without a reload', async ({ page, api }) => {
  api.onQuery('list_users', [])
  await page.goto('/admin/users')
  await expect(page.getByText('No users yet.')).toBeVisible()

  api.onQuery('list_users', [{ id: bobId, name: 'bob', roles: [] }])
  await page.waitForTimeout(500)
  await expect(page.getByText('bob')).toBeHidden() // nothing polls

  await api.change('User', bobId)
  await expect(page.getByText('bob')).toBeVisible()
})

test('fails on a request that has no mock', async ({ page }) => {
  test.fail()

  await page.goto('/admin/users')

  await expect(page.getByRole('heading', { level: 1, name: 'Users' })).toBeVisible()
})
