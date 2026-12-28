import { describe, expect, it } from 'vitest'
import {
  activityList,
  defineRecord,
  historyOf,
  isStored,
  latestChangesOf,
  optionsFor,
  ruleList,
  userList,
  webhookDeliveries,
  webhookEvents,
  webhookList,
} from './queries'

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

  it('history names users and their agents, so it also shows them', () => {
    expect(historyOf('WebhookSubscription', 'w1').meta?.alsoShows).toEqual(['User', 'AgentConnection'])
  })
})

describe('isStored', () => {
  it('what counts as viewed is stored, unless the definition says otherwise', () => {
    expect(isStored({ viewed: true })).toBe(true)
    expect(isStored({ viewed: true, stored: false })).toBe(false)
    expect(isStored(undefined)).toBe(false)
  })

  it('the rules and the Activity list are stored, and a side panel is not', () => {
    expect(isStored(ruleList.meta)).toBe(true)
    expect(isStored(activityList({}).meta)).toBe(true)
    for (const { meta } of [historyOf('User', 'u1'), webhookDeliveries('w1'), latestChangesOf('User')]) expect(isStored(meta)).toBe(false)
  })
})

describe('optionsFor', () => {
  // Any query name does. Not one of the example's, which skill:remove-example deletes.
  const record = defineRecord('Note', 'list_webhook_events', async (id) => id, { alsoShows: ['User'] })

  it.each([
    ['a paged list', userList.page({ page: 2, pageSize: 25, includeCounts: true })],
    ['a list', webhookList({})],
    ['a record', record.query('n1')],
    ['app data', ruleList],
  ])('finds the definition of %s by its key', (_, query) => {
    const found = optionsFor(query.queryKey)

    expect(found).toMatchObject({ queryKey: query.queryKey, meta: query.meta })
    expect(found?.queryFn).toBeTypeOf('function')
  })

  it('gives nothing for a key that no definition makes', () => {
    for (const key of [['session'], [], ['User', 'list', 'unknown', {}], historyOf('User', 'u1').queryKey, activityList({}).queryKey])
      expect(optionsFor(key)).toBeUndefined()
  })
})
