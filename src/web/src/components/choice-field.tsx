import { Field, type FieldProps } from '@/components/field'
import { NativeSelect, NativeSelectOption } from '@/components/ui/native-select'

type Props<V extends string> = FieldProps & {
  /** Empty while nothing is chosen. */
  value: V | ''
  onChange: (value: V | '') => void
  options: readonly { value: V; label: string }[]
  /** The choice of nothing: "Choose…" for a field that must be filled in, or what leaving it empty means. */
  placeholder?: string
}

/** One of a short, fixed list, such as the values of an enum. For a record, use `<RecordPicker>`. */
export function ChoiceField<V extends string>({ label, value, onChange, error, hint, options, placeholder = 'Choose…' }: Props<V>) {
  return (
    <Field label={label} error={error} hint={hint}>
      {(control) => (
        <NativeSelect {...control} className="w-full max-w-xs" value={value} onChange={(e) => onChange(e.target.value as V | '')}>
          <NativeSelectOption value="">{placeholder}</NativeSelectOption>
          {options.map((option) => (
            <NativeSelectOption key={option.value} value={option.value}>
              {option.label}
            </NativeSelectOption>
          ))}
        </NativeSelect>
      )}
    </Field>
  )
}
