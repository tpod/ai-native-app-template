import { useId, type ComponentProps, type ReactNode } from 'react'
import { cn } from 'cn'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

type Props = {
  label: string
  value: string
  onChange: (value: string) => void
  /** Shown under the input, which is then marked invalid. */
  error?: string
  /** For an input whose purpose the layout already makes clear; screen readers still get the label. */
  hideLabel?: boolean
  /** Beside the input, such as the button that submits it. */
  addon?: ReactNode
} & Omit<ComponentProps<'input'>, 'value' | 'onChange' | 'id'>

/** A labelled text input with its validation message. */
export function TextField({ label, value, onChange, error, hideLabel = false, addon, className, ...props }: Props) {
  const id = useId()
  const input = (
    <Input
      {...props}
      id={id}
      className={className}
      value={value}
      aria-invalid={error !== undefined}
      aria-describedby={error ? `${id}-error` : undefined}
      onChange={(e) => onChange(e.target.value)}
    />
  )
  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id} className={cn(hideLabel && 'sr-only')}>
        {label}
      </Label>
      {addon ? (
        <div className="flex gap-2">
          {input}
          {addon}
        </div>
      ) : (
        input
      )}
      {error && (
        <p id={`${id}-error`} className="max-w-sm text-sm wrap-anywhere text-destructive">
          {error}
        </p>
      )}
    </div>
  )
}
