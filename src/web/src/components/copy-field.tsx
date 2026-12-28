import { useRef, useState } from 'react'
import { Field } from '@/components/field'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'

type Props = {
  label: string
  value: string
  hint?: string
  /** Where the dialog's title already names it. */
  hideLabel?: boolean
}

/** A text to copy, such as a secret that is shown once. When the browser refuses to copy, it is selected instead. */
export function CopyField({ label, value, hint, hideLabel }: Props) {
  const input = useRef<HTMLInputElement>(null)
  const [copied, setCopied] = useState<'no' | 'yes' | 'failed'>('no')

  const copy = async () => {
    try {
      // Undefined on plain http away from localhost; that throws and lands below.
      await navigator.clipboard.writeText(value)
      setCopied('yes')
    } catch {
      input.current?.select()
      setCopied('failed')
    }
  }

  return (
    <div className="flex flex-col gap-1.5">
      <Field label={label} hint={hint} hideLabel={hideLabel}>
        {(control) => (
          <div className="flex gap-2">
            <Input {...control} ref={input} readOnly value={value} className="font-mono" onFocus={(e) => e.target.select()} />
            <Button variant="outline" aria-label={copied === 'yes' ? undefined : `Copy: ${label}`} onClick={() => void copy()}>
              {copied === 'yes' ? 'Copied' : 'Copy'}
            </Button>
          </div>
        )}
      </Field>
      {copied === 'failed' && (
        <p role="status" className="text-sm text-destructive">
          The browser blocked copying. The text is selected: copy it manually.
        </p>
      )}
    </div>
  )
}
