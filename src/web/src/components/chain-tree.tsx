import { useEffect, useId, useRef, useState, type ReactNode } from 'react'
import { ArrowRight, Bot, Check, Clock, Cog, EyeOff, TriangleAlert, User, X, type LucideIcon } from 'lucide-react'
import { cn } from 'cn'
import type { ChainChange } from '@/api/queries'
import { HistoryDetails } from '@/components/history-entry'
import { RunProblem } from '@/components/run-state'
import { StatusBadge } from '@/components/status-badge'
import { DetailRow } from '@/components/technical-details'
import { Button } from '@/components/ui/button'
import { usePassed } from '@/hooks/use-passed'
import { formatExactMoment, formatMoment } from '@/lib/app-time'
import { fold, gap, isOpen, recordLines, stepText, toTree, type ChainNode, type ChainStep, type OpenChain } from '@/lib/chain'
import { eventLabel } from '@/lib/event-label'
import { actorText, channelLabel } from '@/lib/labels'
import { recordLabel } from '@/lib/records'
import { NEVER, relativeTime, timeLeft } from '@/lib/relative-time'

const HIDDEN = "A change you don't have access to"

/** Branches inside each other beyond this get no more room. */
const MOST_INDENTS = 3

type Tree = {
  chain: OpenChain
  onShowChain: (chain: OpenChain) => void
  /** What was there from the start. Anything else has just come in. */
  known: Set<string>
}

type Props = Pick<Tree, 'chain' | 'onShowChain'> & { changes: ChainChange[] }

/**
 * What led to what: each change below the one that set it off, with what was planned or has not run yet. A single
 * follow-up goes straight down, and only several make branches, so a long chain needs no width.
 */
export function ChainTree({ chain, changes, onShowChain }: Props) {
  const roots = toTree(changes)
  const [known] = useState(() => new Set(idsOf(roots)))
  const tree = { chain, onShowChain, known }
  return (
    <ol className="flex flex-col gap-2 text-sm">
      {roots.map((node) => (
        <Item key={node.id} node={node} link="none" indents={0} tree={tree} />
      ))}
    </ol>
  )
}

const idsOf = (nodes: ChainNode[]): string[] => nodes.flatMap(({ id, followUps }) => [id, ...idsOf(followUps)])

/** Whether nothing of this has happened yet, so that the line to it is dashed. */
const isAhead = ({ change, step }: ChainNode) => !change && step !== undefined && isOpen(step)

/** How a row is joined to its cause: not at all, straight down, as a branch, or in words when there is no room. */
type Link = 'none' | 'straight' | 'branch' | 'words'

type ItemProps = {
  node: ChainNode
  parent?: ChainNode
  link: Link
  /** Whether the line goes on to the next branch, and how. */
  next?: 'solid' | 'dashed'
  indents: number
  tree: Tree
  takeFocus?: boolean
}

function Item({ node, parent, link, next, indents, tree, takeFocus }: ItemProps) {
  const [unfolded, setUnfolded] = useState<{ first: string }>()
  const { shown, hidden } = unfolded ? { shown: node.followUps, hidden: 0 } : fold(node.followUps, tree.chain.executionId)
  const straight = node.followUps.length === 1
  const branches = node.followUps.length > 1 && indents < MOST_INDENTS
  const ahead = isAhead(node)
  const line = ahead ? 'border-dashed border-muted-foreground' : 'border-border'

  const showAll = () => {
    const first = node.followUps.find((followUp) => !shown.includes(followUp))
    if (first) setUnfolded({ first: first.id })
  }

  return (
    <li className={cn('relative', link === 'branch' && 'pl-3.5', !tree.known.has(node.id) && 'animate-in duration-150 ease-out fade-in slide-in-from-top-1')}>
      {link === 'branch' && next && <Line dashed={next === 'dashed'} className="inset-y-0 left-0" />}
      <Gap node={node} parent={parent} link={link} dashed={ahead} />
      <div className="relative">
        {link === 'branch' && <Bend className={cn('-left-3.5', line)} />}
        {link === 'straight' && <Line dashed={ahead} className="top-0 left-5 h-2" />}
        {(straight || branches) && <Line dashed={node.followUps.every(isAhead)} className="top-8 bottom-0 left-5" />}
        <Row node={node} parent={parent} setOffBy={link === 'words'} tree={tree} takeFocus={takeFocus} />
      </div>
      {node.followUps.length > 0 && (
        <ol className={cn(branches && 'ml-5')}>
          {shown.map((followUp, i) => {
            const rest = shown.slice(i + 1)
            return (
              <Item
                key={followUp.id}
                node={followUp}
                parent={node}
                link={straight ? 'straight' : branches ? 'branch' : 'words'}
                next={rest.length === 0 && hidden === 0 ? undefined : rest.every(isAhead) && hidden === 0 ? 'dashed' : 'solid'}
                indents={branches ? indents + 1 : indents}
                tree={tree}
                takeFocus={followUp.id === unfolded?.first}
              />
            )
          })}
          {hidden > 0 && (
            <li className={cn('relative', branches && 'pl-3.5')}>
              {branches && <Bend className="left-0 border-border" />}
              <Button variant="link" size="sm" className="ml-9 px-2" onClick={showAll}>
                Show {hidden} more
              </Button>
            </li>
          )}
        </ol>
      )}
    </li>
  )
}

function Line({ dashed, className }: { dashed: boolean; className: string }) {
  return <span aria-hidden className={cn('absolute -translate-x-px border-l-2', dashed ? 'border-dashed border-muted-foreground' : 'border-border', className)} />
}

/** From the line of the cause to the icon of one of its branches. */
function Bend({ className }: { className: string }) {
  return <span aria-hidden className={cn('absolute top-0 h-5 w-5.5 -translate-x-px rounded-bl-lg border-b-2 border-l-2', className)} />
}

/** When a planned run starts: at its next try when it failed or waits for a rule, otherwise at its date. */
const startsAt = (step?: ChainStep) => (step?.state === 'planned' ? (step.nextAttemptAt ?? step.dueAt) : null)

/** The time between a change and what followed, on a line of its own when it was long, and the time that is left until a planned run. */
function Gap({ node: { change, step }, parent, link, dashed }: { node: ChainNode; parent?: ChainNode; link: Link; dashed: boolean }) {
  const start = change ? null : startsAt(step)
  const passed = usePassed(start ?? NEVER)
  const from = parent?.change?.occurredAt
  const to = change?.occurredAt ?? step?.endedBy?.occurredAt
  const past = from && to ? gap(from, to) : undefined
  const text = start ? !passed && `Now, ${timeLeft(start)} to go` : past?.long && past.text
  if (!text) return null
  const side = link === 'branch' ? '-left-3.5' : 'left-5'
  return (
    <p className={cn('relative py-2 pl-11 text-xs', start ? 'font-medium' : 'text-muted-foreground')}>
      {(link === 'straight' || link === 'branch') && (
        <>
          <Line dashed={dashed} className={cn('inset-y-0', side)} />
          {start && <span aria-hidden className={cn('absolute top-1/2 size-2 -translate-1/2 rounded-full bg-primary', side)} />}
        </>
      )}
      {text}
    </p>
  )
}

function Row({ node, parent, setOffBy, tree, takeFocus }: { node: ChainNode; parent?: ChainNode; setOffBy: boolean; tree: Tree; takeFocus?: boolean }) {
  const { change, step } = node
  const opened = node.id === tree.chain.executionId
  const row = useRef<HTMLDivElement>(null)
  const button = useRef<HTMLElement | null>(null)
  const details = useId()
  const [open, setOpen] = useState(false)

  useEffect(() => {
    if (opened) row.current?.scrollIntoView({ block: 'nearest' })
  }, [opened])
  useEffect(() => {
    if (takeFocus) button.current?.focus()
  }, [takeFocus])

  const more = detailsOf(node)
  const content = (
    <>
      <Icon node={node} />
      <span className="flex min-w-0 flex-1 flex-col gap-0.5 wrap-anywhere">
        {change ? <ChangeText change={change} step={step} parent={parent} /> : step && <StepText step={step} parent={parent} />}
        {setOffBy && parent && <span className="text-xs text-muted-foreground">Set off by {nameOf(parent)}</span>}
        {opened && <span className="text-xs font-medium text-primary">You opened this</span>}
      </span>
    </>
  )
  const className = 'relative flex w-full gap-3 rounded-lg p-2 text-left'

  return (
    <div ref={row} className={cn('scroll-my-4 rounded-lg', opened && 'bg-accent')}>
      {more ? (
        <button
          type="button"
          ref={(element) => void (button.current = element)}
          aria-expanded={open}
          aria-controls={open ? details : undefined}
          onClick={() => setOpen(!open)}
          className={cn(className, 'outline-none hover:bg-accent focus-visible:ring-3 focus-visible:ring-ring/50')}
        >
          {content}
        </button>
      ) : (
        <div ref={(element) => void (button.current = element)} tabIndex={takeFocus ? -1 : undefined} className={className}>
          {content}
        </div>
      )}
      {step && <StepActions step={step} tree={tree} />}
      {more && open && (
        <div id={details} className="flex flex-col gap-3 pt-1 pr-2 pb-3 pl-11">
          {more}
        </div>
      )}
    </div>
  )
}

/** What a sentence about another row calls this one. */
function nameOf({ change, step }: ChainNode) {
  if (change?.hidden) return "a change you don't have access to"
  const line = change && recordLines(change)[0]
  return line ? (line.name ?? recordLabel(line.type)) : step ? stepText(step) : ''
}

function RecordTitle({ type, name, badge }: { type: string; name: string | null; badge?: ReactNode }) {
  return (
    <span className="flex flex-wrap items-start justify-between gap-x-2 gap-y-1">
      <span>
        <span className="font-medium">{name ?? recordLabel(type)}</span>
        {name && <span className="text-muted-foreground"> {recordLabel(type)}</span>}
      </span>
      {badge}
    </span>
  )
}

function ChangeText({ change, step, parent }: { change: ChainChange; step?: ChainStep; parent?: ChainNode }) {
  if (change.hidden)
    return (
      <>
        <span className="text-muted-foreground">{HIDDEN}</span>
        <span className="text-xs text-muted-foreground">{relativeTime(change.occurredAt)}</span>
      </>
    )
  return (
    <>
      {recordLines(change).map(({ key, type, name, events }) => (
        <span key={key} className="flex flex-col">
          <RecordTitle type={type} name={name} badge={step && <StepBadge step={step} />} />
          {/* A run that needs attention is one row with the change that says so. */}
          <span>{step ? stepText(step) : events}</span>
        </span>
      ))}
      {Number(change.hiddenEntries) > 0 && <span className="text-muted-foreground">And something you don't have access to</span>}
      <span className="text-xs text-muted-foreground">{madeBy(change, parent)}</span>
    </>
  )
}

/** Who made a change and when. What followed by itself says how long after its cause, unless that has a line of its own. */
function madeBy({ entries, occurredAt }: ChainChange, parent?: ChainNode) {
  const { userName, agentName, channel, client } = entries[0].change
  const from = parent?.change?.occurredAt
  const after = channel === 'in_process' && from ? gap(from, occurredAt) : undefined
  const when = !after ? relativeTime(occurredAt) : after.long ? formatMoment(occurredAt) : after.text
  return [actorText(userName, agentName), channelLabel(channel) + (client ? ` (${client})` : ''), when].filter(Boolean).join(' · ')
}

function StepText({ step, parent }: { step: ChainStep; parent?: ChainNode }) {
  const badge = <StepBadge step={step} />
  const ended = step.state === 'called_off' || step.state === 'moved'
  const text = <span className={cn(ended && 'text-muted-foreground', step.state === 'called_off' && 'line-through')}>{stepText(step)}</span>
  // A run belongs to a record, which the change that planned it names. A handler belongs to none.
  const record = parent?.change?.entries.find(({ change }) => step.runId && (change.payload as { runId?: unknown } | null)?.runId === step.runId)
  const line = lineOf(step)
  return (
    <>
      {record ? (
        <>
          <RecordTitle type={record.aggregateType} name={record.recordName} badge={badge} />
          {text}
        </>
      ) : (
        <span className="flex flex-wrap items-start justify-between gap-x-2 gap-y-1">
          <span className={cn(!step.hidden && 'font-medium')}>{text}</span>
          {badge}
        </span>
      )}
      {line && <span className="text-xs text-muted-foreground">{line}</span>}
    </>
  )
}

/** What there is to say about a step besides its state. */
function lineOf({ state, hidden, dueAt, dueRule, nextAttemptAt, endedBy }: ChainStep) {
  if (hidden) return null
  switch (state) {
    case 'planned':
    case 'paused':
      if (nextAttemptAt) return `Next try: ${formatMoment(nextAttemptAt)}`
      return [dueAt && formatMoment(dueAt), dueRule].filter(Boolean).join(' · ')
    case 'retrying':
      return nextAttemptAt && `Next try: ${formatMoment(nextAttemptAt)}`
    case 'working':
      return 'Has not run yet'
    case 'gave_up':
      return 'Failed, and is not tried again'
    case 'done':
      return 'Nothing had to change'
    case 'called_off':
    case 'moved':
      return endedBy && `${state === 'moved' ? 'Moved' : 'Called off'} by ${actorText(endedBy.userName, endedBy.agentName) ?? 'the system'} · ${relativeTime(endedBy.occurredAt)}`
    default:
      return null
  }
}

const badges: Record<ChainStep['state'], { tone: 'success' | 'warning' | 'neutral'; text: string; icon: LucideIcon }> = {
  working: { tone: 'neutral', text: 'Working', icon: Cog },
  retrying: { tone: 'warning', text: 'Trying again', icon: Cog },
  gave_up: { tone: 'warning', text: 'Gave up', icon: TriangleAlert },
  planned: { tone: 'neutral', text: 'Planned', icon: Clock },
  paused: { tone: 'neutral', text: 'Paused', icon: Clock },
  needs_attention: { tone: 'warning', text: 'Needs attention', icon: TriangleAlert },
  called_off: { tone: 'neutral', text: 'Called off', icon: X },
  moved: { tone: 'neutral', text: 'Moved', icon: ArrowRight },
  done: { tone: 'success', text: 'Done', icon: Check },
}

function StepBadge({ step }: { step: ChainStep }) {
  const overdue = usePassed(startsAt(step) ?? NEVER)
  const { tone, text } = badges[step.state]
  return <StatusBadge tone={overdue ? 'warning' : tone}>{overdue ? 'Overdue' : text}</StatusBadge>
}

function Icon({ node }: { node: ChainNode }) {
  const { change, step } = node
  const by = change?.entries[0]?.change
  const person = by && by.channel !== 'in_process'
  const Symbol = step ? badges[step.state].icon : !by ? EyeOff : !person ? Cog : by.agentName || by.channel === 'mcp' ? Bot : User
  const stuck = step?.state === 'needs_attention' || step?.state === 'gave_up'
  return (
    <span
      aria-hidden
      className={cn(
        'grid size-6 shrink-0 place-items-center rounded-full border',
        stuck
          ? 'border-warning bg-background text-warning'
          : isAhead(node)
            ? 'border-dashed border-muted-foreground bg-background text-muted-foreground'
            : person
              ? 'border-transparent bg-primary text-primary-foreground'
              : 'bg-secondary text-secondary-foreground',
      )}
    >
      <Symbol className="size-3.5" />
    </span>
  )
}

/** What stopped a step, and the way to the chain in which it goes on or was ended. Links and buttons cannot be inside the row, which is a button. */
function StepActions({ step, tree }: { step: ChainStep; tree: Tree }) {
  const { state, endedBy, error, errorCode } = step
  if (state === 'needs_attention' && !step.hidden)
    return (
      <div className="pr-2 pb-2 pl-11">
        <RunProblem run={{ state, lastError: error ?? (errorCode && `It stopped with the error ${errorCode}.`), lastErrorCode: errorCode, nextAttemptAt: null }} />
      </div>
    )
  if (!endedBy || endedBy.correlationId === tree.chain.correlationId) return null
  return (
    <Button
      variant="link"
      className="mb-2 ml-11 h-auto p-0"
      aria-label={`Show the chain that ${state === 'moved' ? 'moved' : 'called off'} “${stepText(step)}”`}
      onClick={() => tree.onShowChain({ correlationId: endedBy.correlationId, executionId: endedBy.executionId })}
    >
      Show that chain
    </Button>
  )
}

/** What a row opens to, or null when it has nothing more to say. */
function detailsOf({ change, step }: ChainNode): ReactNode {
  if (change?.hidden || step?.hidden) return null
  const { dueAt, dueRule, why, error } = step ?? {}
  const facts = (change ?? dueAt ?? dueRule ?? why ?? error) && (
    <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
      {change && <DetailRow label="When">{formatExactMoment(change.occurredAt)}</DetailRow>}
      {dueAt && <DetailRow label="Planned for">{formatMoment(dueAt)}</DetailRow>}
      {dueRule && <DetailRow label="That is">{dueRule}</DetailRow>}
      {why && <DetailRow label="Reason">{why}</DetailRow>}
      {/* The error of a run that needs attention is in the row. */}
      {error && step?.state !== 'needs_attention' && <DetailRow label="Error">{error}</DetailRow>}
    </dl>
  )
  if (!facts) return null
  const entries = change?.entries ?? []
  return (
    <>
      {facts}
      {entries.map((entry) => (
        <div key={entry.change.id} className="flex flex-col gap-2">
          {entries.length > 1 && (
            <p className="font-medium">
              {eventLabel(entry.change.eventType)}
              {entry.recordName && <span className="font-normal text-muted-foreground"> {entry.recordName}</span>}
            </p>
          )}
          <HistoryDetails entry={entry.change} />
        </div>
      ))}
    </>
  )
}
