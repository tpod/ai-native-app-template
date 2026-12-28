import type { QueryResult } from '@/api/actions'

export type Run = QueryResult<'list_scheduled_runs'>['items'][number]
export type Group = QueryResult<'list_schedule_groups'>[number]

export const noteId = '0199a000-0000-7000-8000-000000000601'

/** A run about a user, whose type has no page of its own. */
export const run: Run = {
  id: '0199a000-0000-7000-8000-000000000701',
  subjectType: 'User',
  subjectId: noteId,
  subjectName: 'bob',
  action: 'send_reminder',
  purpose: 'remind-after-a-week',
  why: 'Nobody has answered yet',
  dueAt: '2026-01-12T09:00:00Z',
  dueRule: '7 days after the question',
  nextAttemptAt: null,
  group: 'reminders',
  state: 'planned',
  onPause: 'move_date',
  pausedAt: null,
  failures: 0,
  lastErrorCode: null,
  lastError: null,
  canRun: true,
  canManage: true,
  completedAt: null,
}

export const group: Group = {
  name: 'reminders',
  label: 'Reminders',
  stateId: null,
  stopped: false,
  stoppedAt: null,
  perHour: { value: 200, setting: 'reminders.per_hour' },
  perDay: null,
  startedLastHour: 3,
  planned: 12,
  overdue: 0,
  paused: 0,
  needsAttention: 0,
}
