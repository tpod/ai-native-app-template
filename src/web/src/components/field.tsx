import { useId, type ReactNode } from 'react'
import { cn } from 'cn'
import { Label } from '@/components/ui/label'

/** What every field takes, whatever its control. */
export type FieldProps = {
  label: string
  /** Shown under the control, which is then marked invalid. */
  error?: string
  /** A short line under the label, such as what the answer is used for. */
  hint?: string
}

/** Goes on the control, so that a screen reader says its label, hint and error. */
export type ControlProps = { id: string; 'aria-invalid': boolean; 'aria-describedby': string | undefined }

type Props = FieldProps & {
  /** For a control whose purpose the layout already makes clear; screen readers still get the label. */
  hideLabel?: boolean
  /** The label stands after the control, as for a checkbox. */
  inline?: boolean
  children: (control: ControlProps) => ReactNode
}

/** The label, hint and validation message around one control. */
export function Field({ label, error, hint, hideLabel = false, inline = false, children }: Props) {
  const id = useId()
  const described = [hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ')
  const control = children({ id, 'aria-invalid': error !== undefined, 'aria-describedby': described || undefined })
  const labelText = (
    <Label htmlFor={id} className={cn(hideLabel && 'sr-only')}>
      {label}
    </Label>
  )
  return (
    <div className="flex flex-col gap-1.5">
      {inline ? (
        <div className="flex items-center gap-2">
          {control}
          {labelText}
        </div>
      ) : (
        labelText
      )}
      {hint && (
        <p id={`${id}-hint`} className="max-w-sm text-sm text-muted-foreground">
          {hint}
        </p>
      )}
      {!inline && control}
      {error && (
        <p id={`${id}-error`} className="max-w-sm text-sm wrap-anywhere text-destructive">
          {error}
        </p>
      )}
    </div>
  )
}
