import { useId } from 'react'
import type { Acknowledgement } from '@/api/actions'
import { RuleNotice, type BrokenRule } from '@/components/rule-notice'
import { Checkbox } from '@/components/ui/checkbox'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

type Props = {
  rules: BrokenRule[]
  value: Acknowledgement
  onChange: (value: Acknowledgement) => void
}

/** Collects what execute needs to override soft rules: a tick per broken rule and one reason for all of them. */
export function RuleAcknowledgement({ rules, value, onChange }: Props) {
  const id = useId()
  const toggle = (rule: string, on: boolean) =>
    onChange({
      ...value,
      acknowledgedRules: on ? [...value.acknowledgedRules, rule] : value.acknowledgedRules.filter((r) => r !== rule),
    })

  return (
    <div className="space-y-3">
      <p className="font-medium text-destructive">This breaks a business rule</p>
      {rules.map((rule, i) => (
        <div key={`${rule.id}-${i}`} className="space-y-2 rounded-lg border p-3">
          <RuleNotice rule={rule} />
          <Label>
            <Checkbox checked={value.acknowledgedRules.includes(rule.id)} onCheckedChange={(on) => toggle(rule.id, on === true)} />
            Do it anyway
          </Label>
        </div>
      ))}
      <div className="space-y-1.5">
        <Label htmlFor={id}>Reason (required, stored in history)</Label>
        <Input id={id} value={value.reason} maxLength={500} onChange={(e) => onChange({ ...value, reason: e.target.value })} />
      </div>
    </div>
  )
}
