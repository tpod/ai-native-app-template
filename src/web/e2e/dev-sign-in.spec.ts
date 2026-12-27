import { expect, expectAccessible, expectNoSidewaysScroll, phone, problem, test } from './fixtures'

const reserved = problem(422, 'validation.failed', {
  fields: [{ field: 'username', code: 'dev_user.reserved', message: 'The name is reserved.', suggestion: 'Choose another name.' }],
})

test('signs in with a name and roles, and goes where the Api says', async ({ page, api }) => {
  api.onDevSignIn({ returnUrl: '/admin/users' })
  await page.goto('/dev/sign-in?returnUrl=%2Fprojects%3Fsearch%3Da%26b')

  await expect(page.getByLabel('Username')).toBeFocused()
  await page.getByLabel('Username').fill('bob')
  await page.getByLabel('Keep the roles this user has').uncheck()
  await expect(page.getByLabel('Admin')).toBeChecked()
  await page.getByLabel('Admin').uncheck()
  await page.getByLabel('Member').check()
  await page.getByLabel('Viewer').check()
  await page.getByLabel('Username').press('Enter')

  await expect(page).toHaveURL('/admin/users')
  expect(api.devSignIns.map(String)).toEqual(['username=bob&returnUrl=%2Fprojects%3Fsearch%3Da%26b&role=member&role=viewer'])
})

test('keeps the roles of a user unless asked otherwise', async ({ page, api }) => {
  api.onDevSignIn({ returnUrl: '/' })
  await page.goto('/dev/sign-in')
  await expect(page.getByRole('group', { name: 'Roles' })).toHaveCount(0)

  await page.getByLabel('Username').fill('priya')
  await page.getByLabel('Username').press('Enter')

  await expect(page).not.toHaveURL(/sign-in/)
  expect(api.devSignIns.map(String)).toEqual(['username=priya&returnUrl=%2F&keepRoles=true'])
})

test('drops the error of a refused name once the name changes', async ({ page, api }) => {
  api.onDevSignIn(reserved)
  await page.goto('/dev/sign-in')
  const username = page.getByLabel('Username')
  await username.fill('dev-agent')
  await username.press('Enter')
  await expect(username).toHaveAttribute('aria-invalid', 'true')

  await username.fill('bob')

  await expect(username).not.toHaveAttribute('aria-invalid', 'true')
  await expect(page.getByText('The name is reserved.')).toHaveCount(0)
  await expect(page.getByRole('alert')).toHaveCount(0)
})

test('shows any other problem above the form', async ({ page, api }) => {
  api.onDevSignIn(problem(409, 'preview.stale'))
  await page.goto('/dev/sign-in')

  await page.getByRole('button', { name: 'Sign in' }).click()

  await expect(page.getByRole('alert')).toContainText('preview.stale')
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeEnabled()
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in the ${colorScheme} theme`, () => {
    test.use({ colorScheme, viewport: phone })

    test('keeps the form after a refused name, accessible and on a phone', async ({ page, api }) => {
      api.onDevSignIn(reserved)
      await page.goto('/dev/sign-in')
      await page.getByLabel('Username').fill('dev-agent')
      await page.getByLabel('Username').press('Enter')

      await expect(page.getByText('The name is reserved. Choose another name.')).toBeVisible()
      await expect(page.getByLabel('Username')).toHaveValue('dev-agent')
      await expect(page.locator('html')).toHaveClass(new RegExp(`\\b${colorScheme}\\b`))
      await expectNoSidewaysScroll(page)
      await expectAccessible(page)
    })
  })
}
