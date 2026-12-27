import type { Page } from '@playwright/test'
import type { QueryInput, QueryResult } from '@/api/actions'
import { expect, expectAccessible, expectNoSidewaysScroll, pageOf, phone, problem, test } from './fixtures'

/** Every input, on a page of its own, because no page of the template uses all of them. */

// Another zone than the app's, so a test fails when an input or a text takes the browser's.
test.use({ timezoneId: 'America/New_York' })

const values = async (page: Page) => JSON.parse((await page.getByTestId('values').textContent())!) as Record<string, unknown>

type User = QueryResult<'list_users'>['items'][number]
const users: User[] = Array.from({ length: 14 }, (_, i) => ({
  id: `0199a000-0000-7000-8000-0000000001${String(i).padStart(2, '0')}`,
  name: `person ${i + 1}`,
  roles: i === 0 ? ['admin'] : [],
}))

const answer = ({ search, pageSize }: QueryInput<'list_users'>): QueryResult<'list_users'> => {
  const found = users.filter((user) => user.name.includes(search ?? ''))
  return { ...pageOf(found.slice(0, Number(pageSize))), total: found.length }
}

test.beforeEach(async ({ page, api }) => {
  api.timeZone('Europe/London')
  api.onQuery('list_users', answer)
  await page.goto('/e2e/harness/inputs.html')
  await expect(page.getByRole('heading', { name: 'Inputs' })).toBeVisible()
})

test('takes text, a choice, yes or no, a day and an amount', async ({ page }) => {
  await page.getByLabel('Notes').fill('one\ntwo')
  await page.getByLabel('Colour').selectOption('Deep blue')
  await page.getByRole('checkbox', { name: 'Agreed' }).check()
  await page.getByLabel('Day').fill('2026-07-09')
  await page.getByLabel('Cost').fill('1,250.50')

  expect(await values(page)).toEqual({ notes: 'one\ntwo', colour: 'deep_blue', agreed: true, day: '2026-07-09', at: null, cost: 1250.5 })
  await expect(page.getByRole('checkbox', { name: 'Agreed' })).toHaveAccessibleDescription('Ask them first.')
})

test('says what is wrong with an amount', async ({ page }) => {
  await page.getByLabel('Cost').fill('1,50')

  await expect(page.getByLabel('Cost')).toHaveAttribute('aria-invalid', 'true')
  await expect(page.getByLabel('Cost')).toHaveAccessibleDescription('Enter an amount, such as 1,250.50.')
})

test('takes a time in the zone of the app, and says which zone that is', async ({ page }) => {
  await page.getByLabel('Visit').fill('2026-07-09T10:00')

  expect((await values(page)).at).toBe('2026-07-09T09:00:00.000Z')
  await expect(page.getByLabel('Visit')).toHaveAccessibleDescription('London time')
})

test.describe('the record picker, in a dialog', () => {
  const picker = (page: Page) => page.getByRole('combobox', { name: 'User' })
  const option = (page: Page, name: string) => page.getByRole('option', { name, exact: true })

  test.beforeEach(({ page }) => page.getByRole('button', { name: 'Open form' }).click())

  test('searches on the server and hands the id to the action', async ({ page, api }) => {
    api.onAction('grant_role')
    await picker(page).click()
    await expect(page.getByText('10 of 14. Type to find others.')).toBeVisible()
    await expect(page.getByRole('option')).toHaveCount(10)

    await page.getByPlaceholder('Search users…').fill('person 13')
    await expect(page.getByRole('option')).toHaveCount(1)
    await option(page, 'person 13').click()

    await expect(picker(page)).toHaveText('person 13')
    await page.getByLabel('Role', { exact: true }).selectOption('Viewer')
    await page.getByRole('button', { name: 'Review' }).click()
    await expect(page.getByRole('button', { name: 'Grant a role' })).toBeVisible()
    expect(api.calls[0].body).toMatchObject({ userId: users[12].id, role: 'viewer' })
    // One request per pause in typing, not one per key.
    expect(api.inputs('list_users').filter((input) => input.search)).toHaveLength(1)
  })

  test('does not take a row of the search before', async ({ page, api }) => {
    await picker(page).click()
    await expect(page.getByRole('option')).toHaveCount(10)
    let release = () => {}
    const held = new Promise<void>((resolve) => (release = resolve))
    api.onQuery('list_users', (input: QueryInput<'list_users'>) => held.then(() => answer(input)))

    await page.getByPlaceholder('Search users…').fill('person 13')
    await page.keyboard.press('Enter')
    await expect(page.getByText('Searching…')).toBeVisible()
    await page.keyboard.press('Enter')
    await expect(page.getByPlaceholder('Search users…')).toBeVisible()

    release()
    await expect(option(page, 'person 13')).toHaveAttribute('aria-selected', 'true')
    await page.keyboard.press('Enter')
    await expect(picker(page)).toHaveText('person 13')
  })

  test('works with the keyboard, and gives the focus back', async ({ page }) => {
    await picker(page).focus()
    await page.keyboard.press('Enter')
    await expect(page.getByPlaceholder('Search users…')).toBeFocused()
    await expect(page.getByRole('option')).toHaveCount(10)
    await page.keyboard.press('ArrowDown')
    await page.keyboard.press('Enter')

    await expect(picker(page)).toHaveText('person 2')
    await expect(picker(page)).toBeFocused()
    await expect(page.getByRole('dialog', { name: 'Grant a role' })).toBeVisible()
  })

  test('says that nobody matches, and what went wrong', async ({ page, api }) => {
    await picker(page).click()
    await page.getByPlaceholder('Search users…').fill('nobody')
    await expect(page.getByText('No users match')).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(page.getByPlaceholder('Search users…')).toHaveCount(0)

    api.failQuery('list_users', 403, 'auth.forbidden')
    await picker(page).click()
    await page.getByPlaceholder('Search users…').fill('else')
    await expect(page.getByText('Try something else.')).toBeVisible()
  })

  test('gets the focus when the Api refuses what was picked', async ({ page, api }) => {
    const details = { fields: [{ field: 'userId', code: 'x.y', message: 'Not this one.', suggestion: '' }] }
    api.onAction('grant_role', { preview: problem(422, 'validation.failed', details) })
    await picker(page).click()
    await option(page, 'person 2').click()
    await page.getByLabel('Role', { exact: true }).selectOption('Viewer')
    await page.getByRole('button', { name: 'Review' }).click()

    await expect(picker(page)).toBeFocused()
    await expect(picker(page)).toHaveAccessibleDescription('Not this one.')
  })
})

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`in ${colorScheme}`, () => {
    test.use({ colorScheme, viewport: phone })

    test('is accessible, and fits a phone', async ({ page }) => {
      await page.getByLabel('Cost').fill('x')
      await expectNoSidewaysScroll(page)
      await expectAccessible(page)

      await page.getByRole('button', { name: 'Open form' }).click()
      await page.getByRole('combobox', { name: 'User' }).click()
      await expect(page.getByRole('option')).toHaveCount(10)
      await expectAccessible(page)
    })
  })
}
