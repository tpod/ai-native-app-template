import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import type { ActionInput, ActionName, PreviewName } from '@/api/actions'
import { ActionPreview, ActionPreviewFooter } from '@/components/action-preview'
import { PendingButton } from '@/components/pending-button'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog'
import { useActionPreview, type Confirm, type DialogControl } from '@/hooks/use-action-preview'
import { focusOnClose } from '@/lib/focus'
import { fieldErrors } from '@/lib/problem'

/**
 * What the fields of a `<FormDialog>` get. `errors` holds a message per input field, from the server's validation.
 * `set` clears the errors of the values it changes; name the input field too when it has another name.
 */
export type FormFields<V> = { values: V; set: (change: Partial<V>, ...fields: string[]) => void; errors: Partial<Record<string, string>> }

type Props<N extends ActionName & PreviewName, V> = {
  action: N
  /** What the action does, as a command: "Rename Alpha". Titles the dialog and labels its confirm button. */
  title: string
  /** What the success message says: "User registered". */
  done: string
  /** Under the title on the first step. */
  description?: string
  initial: V
  /** The action input, or null while the form is not complete, which keeps "Review" disabled. */
  toInput: (values: V) => ActionInput<N> | null
  /** `when-needed` has one step, and shows the review only when a rule is broken or something else needs attention. */
  confirm?: Confirm
  /** Always shows the review, whatever `confirm` says. */
  destructive?: boolean
  onExecuted?: (result: unknown) => void
  children: (fields: FormFields<V>) => ReactNode
} & ({ trigger: ReactNode; control?: never } | { control: DialogControl; trigger?: never })

/**
 * Fill in a form, then review the preview and confirm, in one dialog. The values live inside the dialog's content, so
 * closing discards them and "Back" keeps them. A validation error from the preview returns to the form, at the field.
 */
export function FormDialog<N extends ActionName & PreviewName, V>({ trigger, control, ...props }: Props<N, V>) {
  const [ownOpen, setOwnOpen] = useState(false)
  const open = control ? control.open : ownOpen
  const setOpen = control ? control.onOpenChange : setOwnOpen
  // Closing mid-execute would let the late success close a later dialog.
  const [busy, setBusy] = useState(false)

  return (
    <Dialog open={open} onOpenChange={(next) => (next || !busy) && setOpen(next)}>
      {trigger && <DialogTrigger asChild>{trigger}</DialogTrigger>}
      <DialogContent
        className="max-h-[calc(100%-2rem)] grid-cols-1 overflow-y-auto wrap-anywhere sm:max-w-xl"
        onCloseAutoFocus={control ? focusOnClose(control.returnFocus) : undefined}
      >
        <FormSteps {...props} onBusy={setBusy} onDone={() => setOpen(false)} />
      </DialogContent>
    </Dialog>
  )
}

type StepsProps<N extends ActionName & PreviewName, V> = Omit<Props<N, V>, 'trigger' | 'control'> & {
  onBusy: (busy: boolean) => void
  onDone: () => void
}

function FormSteps<N extends ActionName & PreviewName, V>({
  action,
  title,
  done,
  description,
  initial,
  toInput,
  confirm = 'always',
  destructive = false,
  onExecuted,
  children,
  onBusy,
  onDone,
}: StepsProps<N, V>) {
  const [values, setValues] = useState(initial)
  const [step, setStep] = useState<'form' | 'review'>('form')
  const [errors, setErrors] = useState<Partial<Record<string, string>>>({})
  const heading = useRef<HTMLHeadingElement>(null)
  const form = useRef<HTMLFormElement>(null)
  const moved = useRef(false)
  const input = toInput(values)
  const review = useActionPreview({
    action,
    // Only previewed on the review step, which needs a complete input.
    input: input as ActionInput<N>,
    enabled: step === 'review',
    title,
    done,
    destructive,
    confirm,
    onExecuted,
    onDone,
  })
  const oneStep = confirm === 'when-needed' && !destructive
  const view = review.working ? 'working' : step

  // A validation error belongs next to its field, so it goes back to the form; any other problem stays on the review.
  const invalid = step === 'review' && !review.loading && review.problem ? fieldErrors(review.problem) : {}
  if (Object.keys(invalid).length > 0) {
    setErrors(invalid)
    setStep('form')
  }

  const busy = review.pending || review.working
  useEffect(() => onBusy(busy), [onBusy, busy])

  // Focus follows the step: the title on the review, so that a second Enter confirms nothing, and the field to fix on
  // the form. The first step's first field gets focus from the dialog when it opens.
  useEffect(() => {
    if (!moved.current) {
      moved.current = true
      return
    }
    if (view === 'review') heading.current?.focus()
    else if (view === 'form') {
      const find = (selector: string) => form.current?.querySelector<HTMLElement>(selector)
      const field = find('[aria-invalid=true]') ?? find('input, textarea, select, button[role=checkbox], button[role=combobox]')
      field?.focus()
    }
  }, [view])

  const set = (change: Partial<V>, ...fields: string[]) => {
    setValues((current) => ({ ...current, ...change }))
    setErrors((current) => Object.fromEntries(Object.entries(current).filter(([field]) => !(field in change || fields.includes(field)))))
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (input === null || view === 'working') return
    setErrors({})
    setStep('review')
  }

  return (
    <>
      <DialogHeader>
        <DialogTitle ref={heading} tabIndex={-1} className="outline-none">
          {title}
        </DialogTitle>
        <DialogDescription>
          {view === 'review'
            ? `${oneStep ? '' : 'Step 2 of 2. '}${review.summary}`
            : [oneStep ? 'Takes effect at once' : 'Step 1 of 2', description].filter(Boolean).join('. ')}
        </DialogDescription>
      </DialogHeader>
      {view !== 'review' ? (
        <form ref={form} className="flex flex-col gap-4" onSubmit={submit} noValidate>
          {/* What was submitted is what runs, so nothing typed meanwhile may seem to count. */}
          <fieldset disabled={view === 'working'} className="flex min-w-0 flex-col gap-4">
            {children({ values, set, errors })}
          </fieldset>
          <DialogFooter>
            <DialogClose asChild>
              <Button type="button" variant="outline" disabled={view === 'working'}>
                Cancel
              </Button>
            </DialogClose>
            <PendingButton type="submit" pending={view === 'working'} disabled={input === null}>
              {oneStep ? title : 'Review'}
            </PendingButton>
          </DialogFooter>
        </form>
      ) : (
        <>
          <ActionPreview review={review} />
          <DialogFooter>
            <ActionPreviewFooter
              review={review}
              secondary={
                <Button variant="outline" disabled={review.pending} onClick={() => setStep('form')}>
                  Back
                </Button>
              }
            />
          </DialogFooter>
        </>
      )}
    </>
  )
}
