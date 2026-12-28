import type { components } from '@/api/schema'
import type { ListFilter } from '@/lib/list-state'

/** What kind of source a business rule has, in words. */
export const sourceTypeLabels: Record<components['schemas']['SourceType'], string> = {
  law: 'Law',
  regulation: 'Regulation',
  authority_decision: 'Court or authority decision',
  industry_code: 'Industry code',
  contract: 'Contract',
  internal_decision: 'Internal decision',
}

/** A filter with one option per topic that the rows have. Keep it in useMemo: it makes up the list's settings. */
export function topicFilter<T extends { topic: { id: string; label: string } }>(rows: T[]): ListFilter<T> {
  const topics = new Map(rows.map(({ topic }) => [topic.id, topic.label]))
  return {
    id: 'topic',
    label: 'Topic',
    options: [...topics].map(([value, label]) => ({ value, label })).sort((a, b) => a.label.localeCompare(b.label)),
    valuesOf: (row) => [row.topic.id],
  }
}

/** `grant_role` and `grantRole` → `Grant role`. */
export function sentence(name: string) {
  const words = name.replace(/([a-z])([A-Z])/g, '$1 $2').replaceAll('_', ' ').toLowerCase()
  return words.charAt(0).toUpperCase() + words.slice(1)
}

/** Who called, in words. The http channel covers this web app and any other HTTP caller. */
export function channelLabel(channel: string) {
  if (channel === 'mcp') return 'AI agent'
  if (channel === 'in_process') return 'The system'
  return 'Web or API'
}

/** Who made a change: "Laptop, for Simon" when their connected agent did. Undefined when nobody is known. */
export const actorText = (userName: string | null, agentName: string | null) =>
  [agentName, agentName && userName ? `for ${userName}` : userName].filter(Boolean).join(', ') || undefined

export const yesNo = (value: boolean) => (value ? 'Yes' : 'No')
