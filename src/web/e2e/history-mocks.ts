import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, pageOf, type MockApi } from './fixtures'

export const bob = { id: '0199a000-0000-7000-8000-00000000000b', name: 'bob', roles: ['member' as const] }

export type Entry = QueryResult<'get_history'>[number]

/** Entry `n` of a history, where the newest has the highest number. */
export const entry = (n: number): Entry => ({
  id: n,
  occurredAt: '2026-01-02T03:04:05Z',
  eventType: 'user.changed',
  eventVersion: 1,
  payload: {},
  action: 'grant_role',
  channel: 'http',
  client: null,
  executionId: '0199a000-0000-7000-8000-0000000000e1',
  userId: null,
  userName: null,
  agentConnectionId: null,
  agentName: null,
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
  chainChanges: 1,
  chainUnfinished: 0,
})

/** Opens the history of bob in its panel, on the users page. */
export async function openHistory(page: Page, api: MockApi) {
  api.onQuery('list_users', pageOf([bob]))
  await page.goto('/admin/users')
  // What was read before the page follows the change stream is read again, which would count here.
  await api.connected()
  await expect.poll(() => api.queried('list_users')).toBe(2)
  await page.getByRole('button', { name: 'Actions for bob' }).click()
  await page.getByRole('menuitem', { name: 'Business history' }).click()
  await expect(page.getByRole('dialog').locator('ol > li').visible().first()).toBeVisible()
}
