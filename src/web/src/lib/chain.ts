import type { ChainChange, ChainStatus } from '@/api/queries'
import { formatDay, formatTime } from '@/lib/app-time'
import { FRESH_MS } from '@/lib/cache-config'
import { eventLabel } from '@/lib/event-label'
import { duration } from '@/lib/relative-time'
import { actionText, purposeText } from '@/lib/schedule-labels'

export type ChainStep = ChainChange['steps'][number]

/** A chain, and the change in it that somebody asked about. */
export type OpenChain = { correlationId: string; executionId: string }

/** A change, a step that is no change, or both: a run that needs attention and the change that says so. */
export type ChainNode = { id: string; change?: ChainChange; step?: ChainStep; followUps: ChainNode[] }

const OPEN: ChainStep['state'][] = ['working', 'retrying', 'planned', 'paused', 'needs_attention']

/** Whether something can still come of a step. */
export const isOpen = (step: ChainStep) => OPEN.includes(step.state)

const isStuckRun = ({ entries, steps, hiddenEntries }: ChainChange) =>
  entries.length === 1 &&
  Number(hiddenEntries) === 0 &&
  entries[0].change.eventType === 'schedule.run_needs_attention' &&
  steps.length === 1 &&
  steps[0].kind === 'run' &&
  isOpen(steps[0])

/** Each change under the one that led to it, with what else that one set off after its changes. Oldest first. */
export function toTree(changes: ChainChange[]): ChainNode[] {
  const nodes = new Map<string, ChainNode>()
  for (const change of changes)
    nodes.set(change.executionId, { id: change.executionId, change, step: isStuckRun(change) ? change.steps[0] : undefined, followUps: [] })

  const roots: ChainNode[] = []
  for (const change of changes) {
    const parent = change.causedBy === null ? undefined : nodes.get(change.causedBy)
    ;(parent?.followUps ?? roots).push(nodes.get(change.executionId)!)
  }

  for (const node of nodes.values()) {
    if (node.step) continue
    // A handler that answers two events of one change is there twice.
    const seen = new Map<string, number>()
    for (const step of node.change!.steps) {
      const name = step.runId ?? step.name ?? ''
      const nth = seen.get(name) ?? 0
      seen.set(name, nth + 1)
      node.followUps.push({ id: `${node.id}/${name}/${nth}`, step, followUps: [] })
    }
  }
  return roots
}

const MOST = 8
const FIRST = 5

/** Whether this change or step, or anything it led to, must stay in sight. */
const matters = ({ id, step, followUps }: ChainNode, opened: string): boolean =>
  id === opened || (step !== undefined && (isOpen(step) || step.state === 'gave_up')) || followUps.some((next) => matters(next, opened))

/** The follow-ups to show of a change that has very many, and how many are left out. */
export function fold(followUps: ChainNode[], opened: string): { shown: ChainNode[]; hidden: number } {
  if (followUps.length <= MOST) return { shown: followUps, hidden: 0 }
  const shown = followUps.filter((node, i) => i < FIRST || matters(node, opened))
  return { shown, hidden: followUps.length - shown.length }
}

/** One line for each record of a change, with all that happened to it. */
export function recordLines({ entries }: ChainChange): { key: string; type: string; name: string | null; events: string }[] {
  const records = new Map<string, ChainChange['entries']>()
  for (const entry of entries) {
    const key = `${entry.aggregateType}/${entry.aggregateId}`
    records.set(key, [...(records.get(key) ?? []), entry])
  }
  return [...records].map(([key, all]) => {
    // A planned run has a row of its own.
    const others = all.filter(({ change }) => change.eventType !== 'schedule.run_planned')
    const events = new Set((others.length > 0 ? others : all).map(({ change }) => eventLabel(change.eventType)))
    return { key, type: all[0].aggregateType, name: all[0].recordName, events: [...events].join(', ') }
  })
}

/** What a step does, in words. */
export function stepText({ action, name }: ChainStep) {
  if (action) return actionText(action)
  return name ? purposeText(name) : "A step you don't have access to"
}

const inSentence = (text: string) => text.charAt(0).toLowerCase() + text.slice(1)
const count = (n: number, one: string) => `${n} ${n === 1 ? one : `${one}s`}`

export type StatusText = { tone: 'success' | 'warning' | 'neutral'; title: string; text: string; counts: string }

/** @param overdue Whether `nextAt` has passed. */
export function statusText(status: ChainStatus, changes: ChainChange[], overdue: boolean): StatusText {
  return { ...stateText(status, changes.flatMap(({ steps }) => steps), overdue), counts: countsText(status) }
}

function stateText({ state, openSteps, nextAction, nextAt }: ChainStatus, steps: ChainStep[], overdue: boolean): Omit<StatusText, 'counts'> {
  switch (state) {
    case 'needs_attention': {
      const run = nextAction ? `“${actionText(nextAction)}”` : steps.some((s) => s.kind === 'run' && s.state === state) ? 'A planned step' : null
      const text = run ? `${run} did not run. A person has to decide.` : 'A follow-up failed and is not tried again.'
      return { tone: 'warning', title: 'Needs attention', text }
    }
    case 'working': {
      // The number from the Api also counts planned runs. It is all there is when the handlers are on a page not loaded yet.
      const handlers = steps.filter((s) => s.kind === 'handler' && isOpen(s)).length || Number(openSteps)
      const [is, has] = handlers === 1 ? ['is', 'has'] : ['are', 'have']
      const rest = nextAt ? `${is} tried again ${overdue ? 'soon' : `at ${formatTime(nextAt)}`}.` : `${has} not run yet.`
      return { tone: 'neutral', title: 'Working', text: `${count(handlers, 'follow-up')} ${rest}` }
    }
    case 'waiting':
      if (!nextAt) return { tone: 'neutral', title: 'Waiting', text: "Something is planned that you don't have access to." }
      if (overdue) return { tone: 'warning', title: 'Overdue', text: 'Starts soon.' }
      return {
        tone: 'neutral',
        title: `Waiting until ${formatDay(nextAt)}`,
        text: nextAction ? `Then: ${inSentence(actionText(nextAction))}.` : '',
      }
    case 'paused':
      return { tone: 'neutral', title: 'Paused', text: 'Nothing starts until the record is resumed.' }
    case 'finished': {
      const ended = (how: ChainStep['state']) => steps.some((s) => s.state === how)
      const text = ended('moved')
        ? 'The planned step continues in another chain.'
        : ended('called_off')
          ? 'The planned step was called off.'
          : 'Nothing more will follow.'
      return { tone: 'success', title: 'Finished', text }
    }
  }
}

function countsText({ changes, records, hiddenChanges, openSteps, startedAt, lastChangeAt }: ChainStatus) {
  const time = Date.parse(lastChangeAt) - Date.parse(startedAt)
  const over = Number(openSteps) > 0 ? ' so far' : time >= 1000 ? `, over ${duration(time)}` : ''
  const hidden = Number(hiddenChanges) > 0 ? `, ${hiddenChanges} you can't see` : ''
  return `${count(Number(changes), 'change')} on ${count(Number(records), 'record')}${over}${hidden}`
}

/** When a planned run starts: at its next try when it failed or waits for a rule, otherwise at its date. */
export const startsAt = (step?: ChainStep) => (step?.state === 'planned' ? (step.nextAttemptAt ?? step.dueAt) : null)

const SOONEST = 2000
const LATEST = 60_000
const AFTER_START = 10_000
const WHILE_LATE = 30_000

/**
 * In how many milliseconds to read a chain again, although no change was reported: a handler or a run that finishes
 * without a change, or fails and is tried again, says so nowhere else. False when only an event can move the chain on
 * for now.
 */
export function readAgainIn(status: ChainStatus | null, changes: ChainChange[], now: number): number | false {
  const steps = changes.flatMap(({ steps }) => steps)
  const handlers = steps.filter((s) => s.kind === 'handler' && isOpen(s))
  if (handlers.length === 0) return status?.state === 'working' ? SOONEST : afterRun(steps, now)
  if (handlers.some((s) => s.state === 'working')) return SOONEST
  // The time of a hidden one is not known.
  const next = Math.min(...handlers.map((s) => (s.nextAttemptAt ? Date.parse(s.nextAttemptAt) - now : LATEST)))
  return Math.min(Math.max(next, SOONEST), LATEST)
}

/** Soon after the next run starts. A run that is further away needs nothing yet: a chain on screen is read again before it. */
function afterRun(steps: ChainStep[], now: number) {
  const starts = steps.map(startsAt).filter((at) => at !== null)
  if (starts.length === 0) return false
  const next = Math.min(...starts.map((at) => Date.parse(at))) - now
  if (next <= 0) return WHILE_LATE
  return next + AFTER_START < FRESH_MS && next + AFTER_START
}

const HOUR = 3_600_000

/** How long after its cause something came. `long` is worth a line of its own. */
export function gap(from: string, to: string): { text: string; long: boolean } {
  const ms = Date.parse(to) - Date.parse(from)
  return { text: ms < 500 ? 'At once' : `${duration(ms)} later`, long: ms >= HOUR }
}
