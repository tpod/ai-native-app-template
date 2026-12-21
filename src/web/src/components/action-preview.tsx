import type { ReactNode } from 'react'
import { PendingButton } from '@/components/pending-button'
import { ProblemAlert } from '@/components/problem-alert'
import { RuleAcknowledgement } from '@/components/rule-acknowledgement'
import { Button } from '@/components/ui/button'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import type { ActionReview } from '@/hooks/use-action-preview'

const show = (v: unknown) => (v === null || v === undefined ? '—' : typeof v === 'string' ? v : JSON.stringify(v))

/**
 * What a preview from `useActionPreview` says: the problem, the changes, the side effects, the warnings and the rules
 * to acknowledge.
 */
export function ActionPreview({ review }: { review: ActionReview }) {
  const { problem, previewData, noop, notes, rules } = review
  if (problem)
    return (
      <ProblemAlert problem={problem}>
        {(problem.code === 'preview.stale' || problem.code === 'preview.expired') && (
          <Button variant="outline" size="sm" className="mt-2" onClick={review.repreview}>
            Re-preview
          </Button>
        )}
      </ProblemAlert>
    )
  if (!previewData) return null
  return (
    <div className="space-y-3 text-sm">
      {noop && <p role="status">Nothing would change, so there is nothing to confirm.</p>}
      {previewData.changes.length > 0 && (
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>Entity</TableHead>
              <TableHead>Field</TableHead>
              <TableHead>Before → After</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {previewData.changes.map((c, i) => (
              <TableRow key={`${c.entity}-${c.id}-${c.field}-${i}`}>
                <TableCell>
                  {c.entity} <span className="text-muted-foreground">({c.op})</span>
                </TableCell>
                <TableCell>{c.field}</TableCell>
                <TableCell className="whitespace-normal">
                  {show(c.before)} → {show(c.after)}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
      {previewData.sideEffects.length > 0 && (
        <div>
          <p className="font-medium">Side effects</p>
          <ul className="list-disc pl-5 text-muted-foreground">
            {previewData.sideEffects.map((s, i) => (
              <li key={`${s.event}-${i}`}>
                {s.event} <span className="font-mono text-xs">{show(s.payload)}</span>
                {s.subscribers.length > 0 && <p className="text-xs">Sent to: {s.subscribers.join(', ')}</p>}
              </li>
            ))}
          </ul>
        </div>
      )}
      {notes.length > 0 && (
        <div>
          <p className="font-medium text-destructive">Warnings</p>
          <ul className="list-disc pl-5">
            {notes.map((w) => (
              <li key={w.code}>{w.message}</li>
            ))}
          </ul>
        </div>
      )}
      {rules.length > 0 && (
        <RuleAcknowledgement rules={rules} value={review.acknowledgement} onChange={review.setAcknowledgement} />
      )}
    </div>
  )
}

/** The buttons under a preview: `secondary` (Cancel, Back) and the confirm button, which shows while it executes. */
export function ActionPreviewFooter({ review, secondary }: { review: ActionReview; secondary: ReactNode }) {
  return (
    <>
      {secondary}
      {!review.problem && !review.noop && (
        <PendingButton
          variant={review.destructive ? 'destructive' : 'default'}
          pending={review.pending}
          disabled={!review.canConfirm}
          onClick={review.confirm}
        >
          {review.title}
        </PendingButton>
      )}
    </>
  )
}
