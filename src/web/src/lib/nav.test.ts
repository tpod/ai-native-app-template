import { describe, expect, it } from 'vitest'
import { projectList } from '@/api/project-queries'
import { userList, webhookList } from '@/api/queries'
import { readListState } from './list-state'
import { currentNav as currentNavFor, navItems, visibleNav } from './nav'
import { toPageInput } from './paged-list'

const labels = (...permissions: string[]) =>
  visibleNav((p) => permissions.includes(p)).map((group) => [group.label, group.items.map((item) => item.label)])

describe('visibleNav', () => {
  it('groups the links', () => {
    expect(labels('rules.read', 'webhooks.read', 'users.read', 'history.read')).toEqual([
      [undefined, ['Activity', 'Rules']],
      ['Administration', ['Webhooks', 'Users']],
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
    expect(preloaded('Webhooks')).toEqual(webhookList({}).queryKey)
  })

  // Its own test, so that skill:remove-example can delete it.
  it('is the query that the projects page runs', () => {
    expect(preloaded('Projects')).toEqual(projectList.page(plain).queryKey)
  })
})

describe('currentNav', () => {
  const currentNav = (path: string, can: (permission: string) => boolean = () => true) => currentNavFor(path, can)

  it('finds the page of an address', () => {
    expect(currentNav('/admin/users')).toMatchObject({ item: { label: 'Users' }, exact: true })
    expect(currentNav('/nowhere')).toBeUndefined()
  })

  // Its own test, so that skill:remove-example can delete it.
  it('finds the page of a project', () => {
    expect(currentNav('/')).toMatchObject({ item: { label: 'Projects' }, exact: true })
    expect(currentNav('/projects/1')).toMatchObject({ item: { label: 'Projects' }, exact: false })
    // The router ignores case, but a section still ends at its slash.
    expect(currentNav('/PROJECTS/1')).toMatchObject({ item: { label: 'Projects' }, exact: false })
    expect(currentNav('/projectsX')).toBeUndefined()
  })

  it('finds the buildings page also for a home, which has no list of its own', () => {
    expect(currentNav('/buildings/1')).toMatchObject({ item: { label: 'Buildings' }, exact: false })
    expect(currentNav('/homes/1')).toMatchObject({ item: { label: 'Buildings' }, exact: false })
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

  it('ignores case, as the router does', () => {
    expect(currentNav('/Admin/Users')).toMatchObject({ item: { label: 'Users' }, exact: true })
  })
})
