import type { QueryResult } from '@/api/actions'
import { sentence } from '@/lib/labels'

/**
 * What a person chooses for an agent: a level per area of the app, instead of single permissions. An area is what comes
 * before the dot of a permission: `users` for `users.read`.
 */

export type Grantable = QueryResult<'list_agent_permissions'>[number]

/** `kept` is only for an agent that has a part of a level: what it has, unchanged. */
export type Level = 'none' | 'read' | 'change' | 'kept'

export type Area = { id: string; label: string; levels: { level: 'read' | 'change'; permissions: string[] }[] }

/** Words for an area whose name does not say enough. Any other gets its name: `lost_items` reads as "Lost items". */
const labels: Record<string, string> = {
  work_orders: 'Jobs', // example:line
  users: 'Users and roles',
  outbox: 'Event deliveries',
}

/** The framework's areas, after those of the app. */
const frameworkAreas = ['history', 'rules', 'settings', 'schedule', 'users', 'webhooks', 'outbox']

/** What an agent needs to understand the app. Everything else is for the user to choose. */
const readAtFirst = ['history', 'rules', 'settings']

/** The verbs of permissions that only show data, for a permission whose kind is not known here. */
const readVerbs = ['read', 'own']

const areaOf = (permission: string) => permission.slice(0, permission.indexOf('.'))
const labelOf = (area: string) => labels[area] ?? sentence(area)

function inOrder(a: string, b: string) {
  const [x, y] = [frameworkAreas.indexOf(a), frameworkAreas.indexOf(b)]
  return x === y ? labelOf(a).localeCompare(labelOf(b)) : x - y
}

const areaIds = (permissions: string[]) => [...new Set(permissions.map(areaOf))].sort(inOrder)

/** The areas in which the user can allow something. */
export function areasOf(grantable: Grantable[]): Area[] {
  return areaIds(grantable.map((g) => g.permission)).map((id) => {
    const own = grantable.filter((g) => areaOf(g.permission) === id)
    const names = (kind: Grantable['kind']) => own.filter((g) => g.kind === kind).map((g) => g.permission)
    const [read, change] = [names('read'), names('change')]
    const levels: Area['levels'] = []
    if (read.length > 0) levels.push({ level: 'read', permissions: read })
    if (change.length > 0) levels.push({ level: 'change', permissions: [...read, ...change] })
    return { id, label: labelOf(id), levels }
  })
}

/** What the form of a new agent starts with. */
export const initialLevels = (areas: Area[]): Record<string, Level> =>
  Object.fromEntries(areas.map(({ id, levels }) => [id, readAtFirst.includes(id) && levels[0].level === 'read' ? 'read' : 'none']))

/** The level that these permissions are in each area. */
export const levelsOf = (held: string[], areas: Area[]): Record<string, Level> =>
  Object.fromEntries(
    areas.map(({ id, levels }) => {
      const own = held.filter((p) => levels.at(-1)!.permissions.includes(p))
      const whole = levels.find(({ permissions }) => permissions.length === own.length && permissions.every((p) => own.includes(p)))
      return [id, own.length === 0 ? 'none' : (whole?.level ?? 'kept')]
    }),
  )

/** @param held What the agent has now, for the areas that stay as they are. */
export const permissionsOf = (levels: Record<string, Level>, areas: Area[], held: string[] = []): string[] =>
  areas.flatMap((area) =>
    levels[area.id] === 'kept'
      ? area.levels.at(-1)!.permissions.filter((p) => held.includes(p))
      : (area.levels.find(({ level }) => level === levels[area.id])?.permissions ?? []),
  )

/**
 * "Settings: read and change", per area.
 * @param other What they change from or to. An area that would read the same names its permissions, or the change would
 * not show.
 */
export function describe(permissions: string[], other: string[] = []): string[] {
  return areaIds(permissions).map((id) => {
    const [own, others] = [permissions, other].map((all) => all.filter((p) => areaOf(p) === id))
    const hidden = levelText(own) === levelText(others) && (own.length !== others.length || own.some((p) => !others.includes(p)))
    return `${labelOf(id)}: ${hidden ? own.join(', ') : levelText(own)}`
  })
}

/** "read and change", for permissions of one area. */
function levelText(permissions: string[]) {
  const verbs = permissions.map((p) => p.slice(p.indexOf('.') + 1))
  const reads = verbs.some((v) => readVerbs.includes(v))
  const changes = verbs.some((v) => !readVerbs.includes(v))
  return [reads && 'read', changes && 'change'].filter(Boolean).join(' and ')
}
