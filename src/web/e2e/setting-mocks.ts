import type { QueryResult } from '@/api/actions'

export type Setting = QueryResult<'list_settings'>[number]

export const standardId = '0199a000-0000-7000-8000-0000000000a1'
export const entryId = '0199a000-0000-7000-8000-0000000000b1'

/** The open-task limit as an administrator sees it, with one planned change. */
export const limit: Setting = {
  name: 'project.open_task_limit',
  label: 'Open tasks per project',
  description: 'Above this many open tasks, adding a task warns.',
  type: 'int',
  unit: 'tasks',
  owner: 'Project office',
  topic: { id: 'projects', label: 'Projects' },
  default: '10',
  min: { value: '1', ruleId: null, ruleStatement: null, reason: 'A project needs room for one task.' },
  max: { value: '50', ruleId: 'project.open_tasks_cap', ruleStatement: 'A project never has more than 50 open tasks.', reason: null },
  levels: ['standard', 'project'],
  inForce: { value: '10', level: 'standard', scopeId: null, startsAt: '2026-01-01T00:00:00Z', isDefault: false, clamped: false },
  upcoming: [{ entryId, value: '8', startsAt: '2030-03-01T00:00:00Z', recordedAt: '2026-01-02T00:00:00Z', withdrawnAt: null, settingId: standardId, level: 'standard' }],
  lastChange: { userId: null, userName: 'carol', at: '2026-01-02T00:00:00Z', reason: 'Smaller teams this spring' },
  records: [{ settingId: standardId, level: 'standard', scopeId: '00000000-0000-0000-0000-000000000000' }],
  canChange: { standard: true, scope: null },
}
