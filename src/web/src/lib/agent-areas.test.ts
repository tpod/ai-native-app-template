import { describe as suite, expect, it } from 'vitest'
import { areasOf, describe, initialLevels, levelsOf, permissionsOf, type Grantable } from './agent-areas'

const grantable = (...names: string[]): Grantable[] =>
  names.map((permission) => ({ permission, kind: permission.endsWith('.read') ? 'read' : 'change', actions: [] }))

const areas = areasOf(grantable('users.read', 'settings.read', 'settings.change', 'settings.manage', 'zoo.manage', 'boats.read', 'history.read'))

suite('areasOf', () => {
  it("puts the app's own areas first, by name, and then the framework's in a fixed order", () => {
    expect(areas.map((a) => a.id)).toEqual(['boats', 'zoo', 'history', 'settings', 'users'])
  })

  it('gives an area only the levels the user has permissions for', () => {
    const levels = Object.fromEntries(areas.map((a) => [a.id, a.levels]))
    expect(levels.boats).toEqual([{ level: 'read', permissions: ['boats.read'] }])
    expect(levels.zoo).toEqual([{ level: 'change', permissions: ['zoo.manage'] }])
    expect(levels.settings).toEqual([
      { level: 'read', permissions: ['settings.read'] },
      { level: 'change', permissions: ['settings.read', 'settings.change', 'settings.manage'] },
    ])
  })

  it('names an area without words of its own after its permissions', () => {
    expect(areasOf(grantable('lost_items.read')).map((a) => a.label)).toEqual(['Lost items'])
  })
})

suite('initialLevels', () => {
  it('starts with reading what explains the app, and nothing else', () => {
    expect(initialLevels(areas)).toEqual({ boats: 'none', zoo: 'none', history: 'read', settings: 'read', users: 'none' })
  })
})

suite('levelsOf and permissionsOf', () => {
  const back = (held: string[]) => permissionsOf(levelsOf(held, areas), areas, held)

  it('are each other’s opposite', () => {
    expect(back(['settings.read', 'users.read'])).toEqual(['settings.read', 'users.read'])
    expect(levelsOf(['settings.read', 'settings.change', 'settings.manage'], areas).settings).toBe('change')
  })

  it('drop a permission that the user cannot give, or that no longer exists', () => {
    expect(back(['boats.read', 'legacy.read'])).toEqual(['boats.read'])
  })

  it('keep what an agent has when it is only a part of a level, so that a rename allows nothing more', () => {
    const held = ['settings.read', 'settings.change']
    expect(levelsOf(held, areas).settings).toBe('kept')
    expect(back(held)).toEqual(held)
  })
})

suite('describe', () => {
  it('says what an agent may do per area', () => {
    expect(describe(['settings.change', 'boats.read', 'settings.read', 'zoo.manage'])).toEqual(['Boats: read', 'Zoo: change', 'Settings: read and change'])
  })

  it('names the permissions of an area that reads the same although it changes, also when another area changes', () => {
    const before = ['settings.read', 'settings.change', 'users.read']
    const after = ['settings.read', 'settings.change', 'settings.manage']
    expect(describe(before, after)).toEqual(['Settings: settings.read, settings.change', 'Users and roles: read'])
    expect(describe(after, before)).toEqual(['Settings: settings.read, settings.change, settings.manage'])
  })
})
