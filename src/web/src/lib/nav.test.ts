import { describe, expect, it } from 'vitest'
import { currentNav, visibleNav } from './nav'

const labels = (...permissions: string[]) =>
  visibleNav((p) => permissions.includes(p)).map((group) => [group.label, group.items.map((item) => item.label)])

describe('visibleNav', () => {
  it('groups the links', () => {
    expect(labels('rules.read', 'webhooks.read', 'users.read')).toEqual([
      [undefined, ['Rules']],
      ['Administration', ['Webhooks', 'Users']],
    ])
  })

  it('leaves out what the user may not open, and a group without links', () => {
    expect(labels('rules.read')).toEqual([[undefined, ['Rules']]])
    expect(labels()).toEqual([])
  })
})

describe('currentNav', () => {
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

  it('ignores case, as the router does', () => {
    expect(currentNav('/Admin/Users')).toMatchObject({ item: { label: 'Users' }, exact: true })
  })
})
