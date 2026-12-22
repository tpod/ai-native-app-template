import { useState } from 'react'
import { useMutation, useQuery } from '@tanstack/react-query'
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
import { useCache } from '@/lib/cache-context'

/** What a dialog that someone else opens needs: its open state, and where focus goes when it closes. */
export type DialogControl = {
  open: boolean
  onOpenChange: (open: boolean) => void
  /** Called as the dialog closes; null sends focus to the page's main region. */
  returnFocus: () => HTMLElement | null
}

type Options<N extends ActionName & PreviewName> = {
  action: N
  input: ActionInput<N>
  /** Previews while true. Turning true takes `input` and starts afresh. */
  enabled: boolean
  /** What the action does, as a command: "Archive project". Labels the confirm button. */
  title: string
  /** What the success message says: "Project archived". */
  done: string
  destructive?: boolean
  onExecuted?: (result: unknown) => void
  /** After a successful execute, once the queries are refetched: close the dialog. */
  onDone: () => void
}

type Preview = components['schemas']['PreviewResponse']

export type ActionReview = ReturnType<typeof useActionPreview>

const nothingAcknowledged: Acknowledgement = { acknowledgedRules: [], reason: '' }

/**
 * The preview, the acknowledgement of soft rules and the execute of one action, without any dialog around them.
 * `<ActionPreview>` and `<ActionPreviewFooter>` show it.
 */
export function useActionPreview<N extends ActionName & PreviewName>({
  action,
  input,
  enabled,
  title,
  done,
  destructive = false,
  onExecuted,
  onDone,
}: Options<N>) {
  // Taken when the preview starts: what was previewed is what executes, whatever the caller's fields do meanwhile.
  const [previewed, setPreviewed] = useState(input)
  // Ticks count only for the preview they were given on: any new preview, also an automatic refetch, needs them again.
  const [ticked, setTicked] = useState<{ token?: string; value: Acknowledgement }>({ value: nothingAcknowledged })
  // Why the last execute was refused. Kept here rather than in the mutation, so that starting afresh can clear it.
  const [refused, setRefused] = useState<Problem>()
  const [started, setStarted] = useState(enabled)
  if (enabled !== started) {
    setStarted(enabled)
    if (enabled) {
      setPreviewed(input)
      setTicked({ value: nothingAcknowledged })
      setRefused(undefined)
    }
  }
  const { freshness } = useCache()

  // Preview tokens are single-use, so never cache: refetch on every open and on "Re-preview".
  const preview = useQuery({
    queryKey: ['preview', action, previewed],
    queryFn: () => previewAction(action, previewed as PreviewInput<N>),
    enabled,
    gcTime: 0,
    staleTime: 0,
    retry: false,
    refetchOnWindowFocus: false,
  })

  const execute = useMutation({
    mutationFn: (token: string) => executeAction(action, previewed, token, rules.length > 0 ? acknowledgement : undefined),
    onSuccess: async (result) => {
      if ('problem' in result) {
        setRefused(result.problem)
        return
      }
      // First: a refetch below may unmount the caller, and a result can hold something shown only once.
      onExecuted?.(result.data)
      const { aggregates } = result.data as components['schemas']['ExecuteResponse']
      await freshness.executed(aggregates.map(({ type, id, version }) => ({ type, id, version: Number(version) })))
      toast.success(done)
      onDone()
    },
    onError: (error) => setRefused(networkProblem(error)),
    // A result may hold a secret; don't keep it in the mutation cache.
    gcTime: 0,
  })

  const previewResult = preview.data
  const previewData = previewResult && 'data' in previewResult ? (previewResult.data as Preview) : undefined
  const problem: Problem | undefined =
    (previewResult && 'problem' in previewResult ? previewResult.problem : undefined) ??
    refused ??
    (preview.error ? networkProblem(preview.error) : undefined)
  const loading = preview.isFetching
  // A no-op mutation previews no changes; confirming it would do nothing.
  const noop = !problem && previewData?.changes.length === 0
  const notes = previewData?.warnings.filter((w) => !w.rule) ?? []
  const rules = previewData?.warnings.flatMap((w) => w.rule ?? []) ?? []
  const token = previewData?.previewToken
  const acknowledgement: Acknowledgement =
    ticked.token === token ? ticked.value : { ...ticked.value, acknowledgedRules: [] }
  const acknowledged =
    rules.length === 0 ||
    (acknowledgement.reason.trim() !== '' && rules.every((r) => acknowledgement.acknowledgedRules.includes(r.id)))

  return {
    title,
    destructive,
    summary: loading ? 'Loading preview…' : (previewData?.summary ?? 'Preview'),
    previewData,
    problem,
    loading,
    noop,
    notes,
    rules,
    acknowledgement,
    setAcknowledgement: (value: Acknowledgement) => setTicked({ token, value }),
    pending: execute.isPending,
    canConfirm: !loading && !!previewData && acknowledged && !execute.isPending,
    confirm: () => previewData && execute.mutate(previewData.previewToken),
    repreview: () => {
      setRefused(undefined)
      // The new preview has a new token, so its rules must be ticked again.
      void preview.refetch()
    },
  }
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
