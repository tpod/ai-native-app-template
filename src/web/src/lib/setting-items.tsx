import { PencilIcon, RotateCcwIcon, Undo2Icon } from 'lucide-react'
import type { QueryResult } from '@/api/actions'
import type { MenuItem } from '@/components/action-menu'
import { DateField } from '@/components/date-field'
import { FormDialog } from '@/components/form-dialog'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { TextField } from '@/components/text-field'
import { formatDay } from '@/lib/app-time'

export type Setting = QueryResult<'list_settings'>[number]
type PlannedChange = Setting['upcoming'][number]

/** A value with its unit: "10 tasks". */
export const withUnit = (value: string, unit: string) => (unit ? `${value} ${unit}` : value)

/** A planned change in words: "8 tasks from 1 March 2030". */
export const plannedText = ({ value, startsAt }: PlannedChange, unit: string) =>
  [value === null ? 'Standard value from' : `${withUnit(value, unit)} from`, startsAt && formatDay(startsAt)].join(' ')

/** Which value to change: the standard one, or that of one scope, such as a building. */
type Scope = { level: string; scopeId: string; name: string }

type SettingRef = { name: string; label: string; unit: string }

/**
 * The menu entry that changes a setting, from now or from a later day. Without `scope` it changes the standard value;
 * with one, the scope's own value, which wins over the standard one.
 */
export function changeSettingItem(setting: SettingRef, { scope, current = '', label = 'Change' }: { scope?: Scope; current?: string; label?: string } = {}): MenuItem {
  const title = scope ? `Change ${setting.label} for ${scope.name}` : `Change ${setting.label}`
  return {
    label,
    icon: PencilIcon,
    action: 'change_setting',
    dialog: (control) => (
      <FormDialog
        control={control}
        action="change_setting"
        title={title}
        done="Setting changed"
        description="Leave the day empty to start now. A later day starts at its midnight, in the app's time zone."
        initial={{ value: current, startsOn: '' }}
        toInput={({ value, startsOn }) =>
          value.trim()
            ? {
                name: setting.name,
                value: value.trim(),
                level: scope?.level ?? 'standard',
                scopeId: scope?.scopeId ?? null,
                startsOn: startsOn || null,
              }
            : null
        }
      >
        {({ values, set, errors }) => (
          <>
            <TextField
              label={setting.unit ? `Value (${setting.unit})` : 'Value'}
              value={values.value}
              onChange={(value) => set({ value })}
              error={errors.value}
            />
            <DateField
              label="Starts on (optional)"
              value={values.startsOn}
              onChange={(startsOn) => set({ startsOn })}
              error={errors.startsOn}
            />
          </>
        )}
      </FormDialog>
    ),
  }
}

/** The menu entry that makes a scope follow the standard value again, from now. */
export function resetSettingItem(setting: SettingRef, scope: Scope, label = 'Use the standard value'): MenuItem {
  return {
    label,
    icon: RotateCcwIcon,
    action: 'reset_setting',
    dialog: (control) => (
      <PreviewConfirmDialog
        control={control}
        action="reset_setting"
        input={{ name: setting.name, level: scope.level, scopeId: scope.scopeId }}
        title={`${label} for ${scope.name}`}
        done="Setting reset"
      />
    ),
  }
}

/** The menu entry that withdraws a planned change before it starts. */
export function withdrawItem(setting: SettingRef, entry: PlannedChange): MenuItem {
  const when = entry.startsAt ? formatDay(entry.startsAt) : 'planned change'
  const what = entry.value === null ? 'the reset' : withUnit(entry.value, setting.unit)
  return {
    label: `Withdraw ${when}`,
    icon: Undo2Icon,
    action: 'withdraw_setting_change',
    dialog: (control) => (
      <PreviewConfirmDialog
        control={control}
        action="withdraw_setting_change"
        input={{ settingId: entry.settingId, entryId: entry.entryId }}
        title={`Withdraw ${what} from ${when}`}
        done="Change withdrawn"
      />
    ),
  }
}
