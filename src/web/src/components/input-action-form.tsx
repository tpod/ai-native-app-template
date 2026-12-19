import { useRef, useState, type FormEvent } from 'react'
import type { ActionInput, ActionName, PreviewName } from '@/api/actions'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { fieldError } from '@/lib/problem'

type Props<N extends ActionName & PreviewName> = {
  action: N
  label: string
  placeholder?: string
  initialValue?: string
  submitLabel: string
  title: string
  done: string
  /** The input property the text goes into; its validation error is shown under the input. */
  field: keyof ActionInput<N> & string
  /** Builds the action input from the typed text. */
  toInput: (value: string) => ActionInput<N>
  onExecuted?: (result: unknown) => void
}

/** Collects one text value, then hands it to PreviewConfirmDialog; nothing executes without a preview. */
export function InputActionForm<N extends ActionName & PreviewName>({
  action,
  label,
  placeholder,
  initialValue = '',
  submitLabel,
  title,
  done,
  field,
  toInput,
  onExecuted,
}: Props<N>) {
  const [value, setValue] = useState(initialValue)
  const [error, setError] = useState<string>()
  const input = useRef<HTMLInputElement>(null)
  const id = `${action}-input`

  return (
    <form className="flex flex-col gap-1.5" onSubmit={(e: FormEvent) => e.preventDefault()}>
      <Label htmlFor={id}>{label}</Label>
      <div className="flex gap-2">
        <Input
          ref={input}
          id={id}
          className="max-w-xs"
          value={value}
          placeholder={placeholder}
          aria-invalid={error !== undefined}
          aria-describedby={error && `${id}-error`}
          onChange={(e) => {
            setValue(e.target.value)
            setError(undefined)
          }}
        />
        <PreviewConfirmDialog
          action={action}
          input={toInput(value)}
          title={title}
          done={done}
          trigger={<Button type="submit">{submitLabel}</Button>}
          onExecuted={(r) => {
            setValue(initialValue)
            setError(undefined)
            onExecuted?.(r)
          }}
          onRefused={(problem) => {
            const message = fieldError(problem, field)
            setError(message)
            if (!message) return false
            input.current?.focus()
            return true
          }}
        />
      </div>
      {error && (
        <p id={`${id}-error`} className="max-w-sm text-sm text-destructive">
          {error}
        </p>
      )}
    </form>
  )
}
