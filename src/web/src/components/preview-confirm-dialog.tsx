import { useRef, useState, type ReactNode } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import {
  executeAction,
  previewAction,
  type Acknowledgement,
  type ActionInput,
  type ActionName,
  type PreviewInput,
  type PreviewName,
  type Problem,
} from '@/api/actions'
import type { components } from '@/api/schema'
import { ProblemAlert } from '@/components/problem-alert'
import { RuleAcknowledgement } from '@/components/rule-acknowledgement'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { focusFallback, recoverFocus } from '@/lib/focus'

type Props<N extends ActionName & PreviewName> = {
  action: N
  input: ActionInput<N>
  /** Rendered inside a DialogTrigger; the dialog owns its open state, so callers just pass a button. */
  trigger: ReactNode
  /** What the action does, as a command: "Archive project". Titles the dialog and labels its confirm button. */
  title: string
  /** What the success message says: "Project archived". */
  done: string
  destructive?: boolean
  onExecuted?: (result: unknown) => void
  /** Called when the dialog closes on a problem. Return true after moving focus, or the trigger gets it. */
  onRefused?: (problem: Problem) => boolean
}

type Preview = components['schemas']['PreviewResponse']

const nothingAcknowledged: Acknowledgement = { acknowledgedRules: [], reason: '' }

const show = (v: unknown) => (v === null || v === undefined ? '—' : typeof v === 'string' ? v : JSON.stringify(v))

/**
 * Every UI mutation goes through here: preview on open, show what will change, execute with the
 * preview token on confirm. Uncontrolled via `trigger` (the cleanest fit: each call site is a button).
 */
export function PreviewConfirmDialog<N extends ActionName & PreviewName>({
  action,
  input,
  trigger,
  title,
  done,
  destructive = false,
  onExecuted,
  onRefused,
}: Props<N>) {
  const [open, setOpen] = useState(false)
  // Where focus goes if the action removes the trigger, as completing a task does.
  const fallback = useRef<HTMLElement | null>(null)
  // Taken when the dialog opens: what was previewed is what executes, whatever the caller's fields do meanwhile.
  const [previewed, setPreviewed] = useState(input)
  // Ticks count only for the preview they were given on: any new preview, also an automatic refetch, needs them again.
  const [ticked, setTicked] = useState<{ token?: string; value: Acknowledgement }>({ value: nothingAcknowledged })
  const queryClient = useQueryClient()

  // Preview tokens are single-use, so never cache: refetch on every open and on "Re-preview".
  const preview = useQuery({
    queryKey: ['preview', action, previewed],
    queryFn: () => previewAction(action, previewed as PreviewInput<N>),
    enabled: open,
    gcTime: 0,
    staleTime: 0,
    retry: false,
    refetchOnWindowFocus: false,
  })

  const execute = useMutation({
    mutationFn: (token: string) => executeAction(action, previewed, token, rules.length > 0 ? acknowledgement : undefined),
    onSuccess: async (result) => {
      if ('problem' in result) return
      // First: a refetch below may unmount the caller, and a result can hold something shown only once.
      onExecuted?.(result.data)
      // Any query may show data this action changed, so refetch them all; previews are single-use and never cached.
      await queryClient.invalidateQueries({ predicate: (q) => q.queryKey[0] !== 'preview' })
      toast.success(done)
      setOpen(false)
    },
    // A result may hold a secret; don't keep it in the mutation cache.
    gcTime: 0,
  })

  const handleOpenChange = (next: boolean) => {
    // Closing mid-execute would let the late success close a later dialog.
    if (!next && execute.isPending) return
    setOpen(next)
    if (next) {
      fallback.current = focusFallback()
      setPreviewed(input)
      setTicked({ value: nothingAcknowledged })
      execute.reset()
    }
  }

  const previewResult = preview.data
  const previewData = previewResult && 'data' in previewResult ? (previewResult.data as Preview) : undefined
  const problem: Problem | undefined =
    (previewResult && 'problem' in previewResult ? previewResult.problem : undefined) ??
    (execute.data && 'problem' in execute.data ? execute.data.problem : undefined) ??
    (preview.error ? networkProblem(preview.error) : undefined) ??
    (execute.error ? networkProblem(execute.error) : undefined)
  const loading = preview.isFetching
  // A no-op mutation previews no changes; confirming it would do nothing.
  const noop = !problem && previewData?.changes.length === 0
  const notes = previewData?.warnings.filter((w) => !w.rule) ?? []
  const rules = previewData?.warnings.flatMap((w) => w.rule ?? []) ?? []
  const token = previewData?.previewToken
  const acknowledgement: Acknowledgement =
    ticked.token === token ? ticked.value : { ...ticked.value, acknowledgedRules: [] }
  const setAcknowledgement = (value: Acknowledgement) => setTicked({ token, value })
  const acknowledged =
    rules.length === 0 ||
    (acknowledgement.reason.trim() !== '' && rules.every((r) => acknowledgement.acknowledgedRules.includes(r.id)))
  const repreview = () => {
    execute.reset()
    // The new preview has a new token, so its rules must be ticked again.
    void preview.refetch()
  }

  const handleCloseAutoFocus = (event: Event) => {
    if (problem && onRefused?.(problem)) {
      event.preventDefault()
      return
    }
    // After the dialog has tried its trigger, which may be gone.
    queueMicrotask(() => recoverFocus(fallback.current))
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogTrigger asChild>{trigger}</DialogTrigger>
      {/* grid-cols-1 lets the column shrink, so a long unbroken value wraps instead of pushing the buttons off screen. */}
      <DialogContent
        className="max-h-[calc(100%-2rem)] grid-cols-1 overflow-y-auto wrap-anywhere sm:max-w-xl"
        onCloseAutoFocus={handleCloseAutoFocus}
      >
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{loading ? 'Loading preview…' : (previewData?.summary ?? 'Preview')}</DialogDescription>
        </DialogHeader>

        {problem && (
          <ProblemAlert problem={problem}>
            {(problem.code === 'preview.stale' || problem.code === 'preview.expired') && (
              <Button variant="outline" size="sm" className="mt-2" onClick={repreview}>
                Re-preview
              </Button>
            )}
          </ProblemAlert>
        )}

        {!problem && previewData && (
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
            {rules.length > 0 && <RuleAcknowledgement rules={rules} value={acknowledgement} onChange={setAcknowledgement} />}
          </div>
        )}

        <DialogFooter>
          <Button variant="outline" disabled={execute.isPending} onClick={() => setOpen(false)}>
            {noop ? 'Close' : 'Cancel'}
          </Button>
          {!problem && !noop && (
            <Button
              variant={destructive ? 'destructive' : 'default'}
              disabled={loading || !previewData || !acknowledged || execute.isPending}
              onClick={() => previewData && execute.mutate(previewData.previewToken)}
            >
              {execute.isPending ? 'Working…' : title}
            </Button>
          )}
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}

function networkProblem(error: unknown): Problem {
  return {
    type: 'about:blank',
    title: 'Request failed',
    status: 0,
    detail: error instanceof Error ? error.message : 'The request could not be completed.',
    code: 'network.failed',
    suggestion: 'Check your connection and try again.',
    traceId: '',
  }
}
