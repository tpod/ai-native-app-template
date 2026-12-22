import type { ReactNode } from 'react'
import { AlsoNotifies } from '@/components/also-notifies'
import { PendingButton } from '@/components/pending-button'
import { ProblemAlert } from '@/components/problem-alert'
import { RuleAcknowledgement } from '@/components/rule-acknowledgement'
import { DetailRow, TechnicalDetails } from '@/components/technical-details'
import { Button } from '@/components/ui/button'
import type { ActionReview } from '@/hooks/use-action-preview'
import { changeLabels } from '@/lib/change-labels'
import { readableChanges, webhookIds } from '@/lib/readable-changes'

const show = (v: unknown) => (v === null || v === undefined ? '—' : typeof v === 'string' ? v : JSON.stringify(v))

/**
 * What a preview from `useActionPreview` says: the problem, or the changes in words, who is notified, the warnings and
 * the rules to acknowledge. Ids, event names and payloads are folded away.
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
  const lines = readableChanges(previewData.changes, changeLabels)
  const notified = webhookIds(previewData.sideEffects)
  return (
    <div className="space-y-3 text-sm">
      {noop && <p role="status">Nothing would change, so there is nothing to confirm.</p>}
      {lines.length > 0 && (
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
          {lines.map(({ label, before, after }, i) => (
            <DetailRow key={i} label={label}>
              {before !== undefined && <span className="text-muted-foreground">{before} → </span>}
              {after ?? 'Removed'}
            </DetailRow>
          ))}
        </dl>
      )}
      {notified.length > 0 && <AlsoNotifies ids={notified} />}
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
      {!noop && (
        <TechnicalDetails>
          {previewData.changes.map((c, i) => (
            <DetailRow key={i} label={c.op}>
              {c.entity} {c.id} {c.field}: {show(c.before)} → {show(c.after)}
            </DetailRow>
          ))}
          {previewData.sideEffects.map((s, i) => (
            <DetailRow key={i} label="event">
              {s.eventType} {show(s.payload)}
              {s.subscribers.map((subscriber) => (
                <p key={subscriber}>{subscriber}</p>
              ))}
            </DetailRow>
          ))}
        </TechnicalDetails>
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
