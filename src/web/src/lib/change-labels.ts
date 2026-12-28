// example:start
import { investigationOutcomes, jobStatuses, repairCategories, repairDuties, repairStatuses, repairUrgencies } from '@/lib/housing-labels'
// example:end
import { describe } from '@/lib/agent-areas'

/**
 * Words for one field of a change. `values` are the words for its values; without them `true` reads as "Yes". A `hidden`
 * field is only among the technical details. `say` writes a value that no list of words can cover.
 */
export type FieldWords = { label?: string; values?: Record<string, string>; hidden?: boolean; say?: (value: unknown) => string }

/**
 * Words for fields whose own names do not say enough in a review, by entity and field. Everything else gets its name
 * as a label: `dueDate` reads as "Due date".
 */
export const changeLabels: Record<string, Record<string, FieldWords>> = {
  // example:start
  Repair: {
    category: { label: 'Kind of problem', values: repairCategories },
    status: { values: repairStatuses },
    urgency: { values: repairUrgencies },
    outcome: { values: investigationOutcomes },
    dueFor: { label: 'What is due', values: repairDuties },
    dueAt: { label: 'Deadline' },
    dueOn: { label: 'Last day in time' },
    countsFrom: { label: 'Deadlines count from' },
    findingsDueAt: { label: 'Findings due' },
    findingsSentAt: { label: 'Findings sent' },
    confirmed: { label: 'Tenant says it is solved' },
  },
  OpenWorkOrder: { visitAt: { label: 'Visit' }, workOrderId: { label: 'Job' } },
  WorkOrder: {
    status: { values: jobStatuses },
    dueAt: { label: 'Deadline' },
    dueOn: { label: 'Last day in time' },
    visitAt: { label: 'Visit' },
    estimate: { label: 'Estimate in pounds' },
  },
  // example:end
  ScheduledRun: {
    action: {
      label: 'Happens by itself',
      values: {
        close_repair: 'Close the repair', // example:line
      },
    },
    dueAt: { label: 'Planned for' },
    dueRule: { label: 'That is' },
    why: { label: 'Reason' },
    state: { label: 'Planned action', values: { NeedsAttention: 'Needs attention' } },
    // What follows says how it runs, not what happens.
    subjectType: { hidden: true },
    purpose: { hidden: true },
    inputVersion: { hidden: true },
    input: { hidden: true },
    group: { hidden: true },
    localTime: { hidden: true },
    timeZone: { hidden: true },
    onPause: { hidden: true },
    pausedAt: { hidden: true },
  },
  ScheduleGroupState: { name: { label: 'Group' }, stopped: { label: 'Stopped' }, stoppedAt: { label: 'Stopped since' } },
  SchedulePause: { pausedAt: { label: 'Paused since' }, subjectType: { hidden: true }, subjectId: { hidden: true } },
  AgentConnection: {
    permissions: { label: 'May do', say: (names) => describe(String(names).split(',')).join('; ') },
    lastDay: { label: 'Last day' },
    isDisconnected: { label: 'Disconnected' },
  },
  WebhookSubscription: { url: { label: 'URL' }, filter: { label: 'Events', values: { '*': 'Every event' } } },
}
