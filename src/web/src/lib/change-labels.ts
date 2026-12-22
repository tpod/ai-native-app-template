/** Words for one field of a change. `values` are the words for its values; without them `true` reads as "Yes". */
export type FieldWords = { label?: string; values?: Record<string, string> }

/**
 * Words for fields whose own names do not say enough in a review, by entity and field. Everything else gets its name
 * as a label: `dueDate` reads as "Due date".
 */
export const changeLabels: Record<string, Record<string, FieldWords>> = {
  TaskItem: { done: { label: 'Status', values: { false: 'Open', true: 'Done' } } },
  WebhookSubscription: { url: { label: 'URL' }, filter: { label: 'Events', values: { '*': 'Every event' } } },
}
