import { Field, type FieldProps } from '@/components/field'
import { InputGroup, InputGroupAddon, InputGroupInput, InputGroupText } from '@/components/ui/input-group'

type Props = FieldProps & {
  value: string
  onChange: (value: string) => void
  /** Before the number. Say it in the label too when it is not obvious: a screen reader does not connect the two. */
  currency?: string
}

/** An amount of money. It holds the text; `toInput` of the form turns that into a number with `toAmount`. */
export function AmountField({ label, value, onChange, error, hint, currency = '£' }: Props) {
  return (
    <Field label={label} error={error} hint={hint}>
      {(control) => (
        <InputGroup className="max-w-40">
          <InputGroupAddon>
            <InputGroupText>{currency}</InputGroupText>
          </InputGroupAddon>
          <InputGroupInput {...control} inputMode="decimal" autoComplete="off" value={value} onChange={(e) => onChange(e.target.value)} />
        </InputGroup>
      )}
    </Field>
  )
}
