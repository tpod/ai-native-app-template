import type { QueryResult } from '@/api/actions'
import { changeLabels } from '@/lib/change-labels'
import { sentence } from '@/lib/labels'

export type ScheduledRun = QueryResult<'list_scheduled_runs'>['items'][number]
export type RunState = ScheduledRun['state']

export const runStates: Record<RunState, string> = {
  planned: 'Planned',
  paused: 'Paused',
  needs_attention: 'Needs attention',
  done: 'Done',
  cancelled: 'Cancelled',
}

const isLate = (state: RunState, passed: boolean) => state === 'planned' && passed

/** @param passed Whether its date has passed. */
export const stateLabel = (state: RunState, passed: boolean) => (isLate(state, passed) ? 'Overdue' : runStates[state])

export const stateTone = (state: RunState, passed: boolean) =>
  state === 'needs_attention' || isLate(state, passed) ? 'warning' : state === 'done' ? 'success' : 'neutral'

/** What will happen, in the same words as in the review of the change that planned it. */
export const actionText = (action: string) => changeLabels.ScheduledRun.action.values?.[action] ?? sentence(action)

/** `close-unanswered-repair` → `Close unanswered repair`. */
export const purposeText = (purpose: string) => sentence(purpose.replaceAll('-', '_'))
