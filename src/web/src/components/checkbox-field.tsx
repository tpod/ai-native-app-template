import { Field, type FieldProps } from '@/components/field'
import { Checkbox } from '@/components/ui/checkbox'

type Props = FieldProps & { value: boolean; onChange: (value: boolean) => void }

/** Yes or no. Word the label as a statement that is true when checked: "The tenant agreed to this time". */
export function CheckboxField({ label, value, onChange, error, hint }: Props) {
  return (
    <Field label={label} error={error} hint={hint} inline>
      {(control) => <Checkbox {...control} checked={value} onCheckedChange={(checked) => onChange(checked === true)} />}
    </Field>
  )
}
