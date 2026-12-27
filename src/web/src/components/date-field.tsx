import type { FieldProps } from '@/components/field'
import { TextField } from '@/components/text-field'

type Props = FieldProps & {
  /** `2026-07-09`, as the Api takes a day, or empty. */
  value: string
  onChange: (value: string) => void
}

/** A day. The latest day keeps the browser from taking a year of more than four digits. */
export function DateField(props: Props) {
  return <TextField {...props} type="date" max="9999-12-31" className="w-fit" />
}
