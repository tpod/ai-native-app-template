import { investigationOutcomes, jobStatuses, repairCategories, repairDuties, repairStatuses, repairUrgencies } from '@/lib/housing-labels'

/** Words for one field of a change. `values` are the words for its values; without them `true` reads as "Yes". */
export type FieldWords = { label?: string; values?: Record<string, string> }

/**
 * Words for fields whose own names do not say enough in a review, by entity and field. Everything else gets its name
 * as a label: `dueDate` reads as "Due date".
 */
export const changeLabels: Record<string, Record<string, FieldWords>> = {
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
  TaskItem: { done: { label: 'Status', values: { false: 'Open', true: 'Done' } } },
  OpenWorkOrder: { visitAt: { label: 'Visit' }, workOrderId: { label: 'Job' } },
  WorkOrder: {
    status: { values: jobStatuses },
    dueAt: { label: 'Deadline' },
    dueOn: { label: 'Last day in time' },
    visitAt: { label: 'Visit' },
    estimate: { label: 'Estimate in pounds' },
  },
  WebhookSubscription: { url: { label: 'URL' }, filter: { label: 'Events', values: { '*': 'Every event' } } },
}
