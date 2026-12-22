import { useRef, useState, type FormEvent } from 'react'
import type { ActionInput, ActionName, PreviewName } from '@/api/actions'
import { DialogButton } from '@/components/dialog-button'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { TextField } from '@/components/text-field'
import type { Confirm } from '@/hooks/use-action-preview'
import { fieldErrors } from '@/lib/problem'

type Props<N extends ActionName & PreviewName> = {
  action: N
  label: string
  placeholder?: string
  submitLabel: string
  title: string
  done: string
  /** The input property the text goes into; its validation error is shown under the input. */
  field: keyof ActionInput<N> & string
  /** Builds the action input from the typed text. */
  toInput: (value: string) => ActionInput<N>
  /** See `<PreviewConfirmDialog>`. */
  confirm?: Confirm
  destructive?: boolean
}

/**
 * One text value that goes straight to the review, for a quick repeated entry such as "Add task". Focus returns to
 * the input, which is empty again after a success. Anything more is a `<FormDialog>`.
 */
export function InputActionForm<N extends ActionName & PreviewName>({
  action,
  label,
  placeholder,
  submitLabel,
  title,
  done,
  field,
  toInput,
  confirm,
  destructive,
}: Props<N>) {
  const [value, setValue] = useState('')
  const [error, setError] = useState<string>()
  const input = useRef<HTMLInputElement>(null)

  return (
    <form onSubmit={(e: FormEvent) => e.preventDefault()}>
      <TextField
        ref={input}
        label={label}
        className="max-w-xs"
        value={value}
        placeholder={placeholder}
        error={error}
        onChange={(next) => {
          setValue(next)
          setError(undefined)
        }}
        addon={
          <DialogButton
            type="submit"
            returnFocus={() => input.current}
            dialog={(control) => (
              <PreviewConfirmDialog
                control={control}
                action={action}
                input={toInput(value)}
                title={title}
                done={done}
                confirm={confirm}
                destructive={destructive}
                onExecuted={() => {
                  // The next one may have been typed already.
                  setValue((current) => (current === value ? '' : current))
                  setError(undefined)
                }}
                onRefused={(problem) => {
                  // Not under other text, typed while this one was sent.
                  if (input.current?.value === value) setError(fieldErrors(problem)[field])
                  return false
                }}
              />
            )}
          >
            {submitLabel}
          </DialogButton>
        }
      />
    </form>
  )
}
