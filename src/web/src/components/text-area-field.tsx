import type { ComponentProps } from 'react'
import { Field, type FieldProps } from '@/components/field'
import { Textarea } from '@/components/ui/textarea'

type Props = FieldProps & {
  value: string
  onChange: (value: string) => void
} & Omit<ComponentProps<'textarea'>, 'value' | 'onChange' | 'id'>

/** Text of several lines. The box grows with it. */
export function TextAreaField({ label, value, onChange, error, hint, ...props }: Props) {
  return (
    <Field label={label} error={error} hint={hint}>
      {(control) => <Textarea {...props} {...control} value={value} onChange={(e) => onChange(e.target.value)} />}
    </Field>
  )
}
