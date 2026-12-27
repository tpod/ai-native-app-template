import type { FieldProps } from '@/components/field'
import { TextField } from '@/components/text-field'
import { zoneHint } from '@/lib/app-time'

type Props = FieldProps & {
  /** `2026-07-09T10:00` in the app's time zone, or empty. `toLocalText` makes it from a moment. */
  value: string
  onChange: (value: string) => void
}

/**
 * A day with a time, in the app's time zone. `toInput` of the form turns the text into a moment with `toMoment`: done
 * while somebody types, that would change the text under their fingers.
 */
export function DateTimeField({ hint, ...props }: Props) {
  const text = [hint, zoneHint()].filter(Boolean).join(' · ')
  return <TextField {...props} hint={text || undefined} type="datetime-local" max="9999-12-31T23:59" className="w-fit" />
}
