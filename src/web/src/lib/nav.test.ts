import { describe, expect, it } from 'vitest'
import { buildingList } from '@/api/housing-queries' // example:line
import { agentList, allAgentList, userList, webhookList } from '@/api/queries'
import { readListState } from './list-state'
import { currentNav as currentNavFor, navItems, visibleNav } from './nav'
import { toPageInput } from './paged-list'

const labels = (...permissions: string[]) =>
  visibleNav((p) => permissions.includes(p)).map((group) => [group.label, group.items.map((item) => item.label)])

describe('visibleNav', () => {
  it('groups the links', () => {
    expect(labels('agents.connect', 'rules.read', 'webhooks.read', 'users.read', 'history.read', 'schedule.read')).toEqual([
      [undefined, ['Activity', 'Schedule', 'Rules', 'My agents']],
      ['Administration', ['Agents', 'Webhooks', 'Users']],
    ])
  })

  it('leaves out what the user may not open, and a group without links', () => {
    expect(labels('rules.read')).toEqual([[undefined, ['Rules']]])
    expect(labels()).toEqual([])
  })
})

describe('preload', () => {
  const preloaded = (label: string) => navItems.find((item) => item.label === label)?.preload?.().queryKey
  /** What a paged page asks for when its address has no parameters. */
  const plain = toPageInput(readListState(new URLSearchParams(), { filters: [], sortable: [], paged: true }), [], {})

  it('is the query that the page itself runs, or the page would load it again', () => {
    expect(preloaded('Users')).toEqual(userList.page(plain).queryKey)
    expect(preloaded('My agents')).toEqual(agentList.page(plain).queryKey)
    expect(preloaded('Agents')).toEqual(allAgentList.page(plain).queryKey)
    expect(preloaded('Webhooks')).toEqual(webhookList({}).queryKey)
  })

  // example:start
  it('is the query that a page of the example runs', () => {
    expect(preloaded('Buildings')).toEqual(buildingList.page(plain).queryKey)
  })
  // example:end
})

describe('currentNav', () => {
  const currentNav = (path: string, can: (permission: string) => boolean = () => true) => currentNavFor(path, can)

  it('finds the page of an address', () => {
    expect(currentNav('/admin/users')).toMatchObject({ item: { label: 'Users' }, exact: true })
    expect(currentNav('/nowhere')).toBeUndefined()
  })

  // example:start
  it('finds the buildings page also for a home, which has no list of its own', () => {
    expect(currentNav('/buildings/1')).toMatchObject({ item: { label: 'Buildings' }, exact: false })
    expect(currentNav('/homes/1')).toMatchObject({ item: { label: 'Buildings' }, exact: false })
    // The router ignores case, but a section still ends at its slash.
    expect(currentNav('/BUILDINGS/1')).toMatchObject({ item: { label: 'Buildings' }, exact: false })
    expect(currentNav('/buildingsX')).toBeUndefined()
    expect(currentNav('/homes')).toBeUndefined()
  })

  it('puts a repair below the list that this user may open', () => {
    expect(currentNav('/repairs/1')).toMatchObject({ item: { label: 'Repairs' }, exact: false })
    expect(currentNav('/repairs/1', (p) => p === 'homes.own')).toMatchObject({ item: { label: 'My repairs' }, exact: false })
    expect(currentNav('/repairs/1', () => false)).toMatchObject({ item: { label: 'Repairs' }, exact: false })
    expect(currentNav('/my-repairs')).toMatchObject({ item: { label: 'My repairs' }, exact: true })
  })

  it('finds the jobs page for a job', () => {
    expect(currentNav('/jobs/1')).toMatchObject({ item: { label: 'Jobs' }, exact: false })
  })
  // example:end

  it('ignores case, as the router does', () => {
    expect(currentNav('/Admin/Users')).toMatchObject({ item: { label: 'Users' }, exact: true })
  })
})
