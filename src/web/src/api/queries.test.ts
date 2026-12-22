import { describe, expect, it } from 'vitest'
import { historyOf, ruleList, userList, webhookDeliveries, webhookEvents, webhookList } from './queries'

// Written out: a change finds what it affects by these keys.
describe('query keys', () => {
  it('a list has its type, its query and what was asked', () => {
    const input = { page: 2, pageSize: 25, includeCounts: true } as const

    expect(userList.page(input).queryKey).toEqual(['User', 'list', 'list_users', input])
    expect(webhookList({}).queryKey).toEqual(['WebhookSubscription', 'list', 'list_webhook_subscriptions', {}])
  })

  it('what belongs to one record has its type and id', () => {
    expect(historyOf('User', 'u1').queryKey).toEqual(['User', 'item', 'u1', 'get_history'])
    expect(webhookDeliveries('w1').queryKey).toEqual(['WebhookSubscription', 'item', 'w1', 'list_outbox_deliveries'])
  })

  it('data of no aggregate has no type', () => {
    expect(ruleList.queryKey).toEqual(['app', 'list_rules', {}])
    expect(webhookEvents.queryKey).toEqual(['app', 'list_webhook_events', {}])
  })
})

describe('meta', () => {
  it('a list counts as viewed, a side panel and app data do not', () => {
    expect(webhookList({}).meta?.viewed).toBe(true)
    for (const { meta } of [historyOf('User', 'u1'), webhookDeliveries('w1'), ruleList]) expect(meta?.viewed).toBeFalsy()
  })

  it('history names users, so it also shows them', () => {
    expect(historyOf('WebhookSubscription', 'w1').meta?.alsoShows).toEqual(['User'])
  })
})
