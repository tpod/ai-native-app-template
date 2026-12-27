import type { ComponentProps, ReactNode } from 'react'
import { Field, type FieldProps } from '@/components/field'
import { Input } from '@/components/ui/input'

type Props = FieldProps & {
  value: string
  onChange: (value: string) => void
  /** For an input whose purpose the layout already makes clear; screen readers still get the label. */
  hideLabel?: boolean
  /** Beside the input, such as the button that submits it. */
  addon?: ReactNode
} & Omit<ComponentProps<'input'>, 'value' | 'onChange' | 'id'>

/** A labelled text input with its validation message. */
export function TextField({ label, value, onChange, error, hint, hideLabel, addon, ...props }: Props) {
  return (
    <Field label={label} error={error} hint={hint} hideLabel={hideLabel}>
      {(control) => {
        const input = <Input {...props} {...control} value={value} onChange={(e) => onChange(e.target.value)} />
        return addon ? (
          <div className="flex gap-2">
            {input}
            {addon}
          </div>
        ) : (
          input
        )
      }}
    </Field>
  )
}
