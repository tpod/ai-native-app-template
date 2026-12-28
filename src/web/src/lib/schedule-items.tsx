import { CalendarClockIcon, CalendarXIcon, PlayIcon, RotateCcwIcon } from 'lucide-react'
import type { MenuItem } from '@/components/action-menu'
import { DateTimeField } from '@/components/date-time-field'
import { FormDialog } from '@/components/form-dialog'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { toLocalText, toMoment } from '@/lib/app-time'
import { recordLabel } from '@/lib/records'
import { actionText, type ScheduledRun } from '@/lib/schedule-labels'

/** Names the record a run is about: "Repair Damp and mould, Flat 12". Without a name, only its type. */
export const subjectText = ({ subjectType, subjectName }: ScheduledRun) => [recordLabel(subjectType), subjectName].filter(Boolean).join(' ')

/**
 * What the user may do with a run. The server says whether they may, by `canManage`: the permission alone does not mean
 * every record. A run that is over has nothing left to change.
 */
export function scheduledRunItems(run: ScheduledRun): MenuItem[] {
  if (!run.canManage || run.state === 'done' || run.state === 'cancelled') return []
  const input = { runId: run.id }
  const what = `“${actionText(run.action)}”`
  const blocked = !run.canRun && 'This version of the app cannot run it.'
  const again: MenuItem = {
    label: 'Try again',
    icon: RotateCcwIcon,
    action: 'retry_scheduled_run',
    blocked,
    dialog: (control) => (
      <PreviewConfirmDialog control={control} action="retry_scheduled_run" input={input} title={`Try ${what} again`} done="It will be tried again" />
    ),
  }
  return [
    ...(run.state === 'needs_attention' ? [again] : []),
    {
      label: 'Change the date',
      icon: CalendarClockIcon,
      action: 'move_scheduled_run',
      blocked,
      dialog: (control) => (
        <FormDialog
          control={control}
          action="move_scheduled_run"
          title={`Change the date of ${what}`}
          done="Date changed"
          // A date that has passed is no date to start from.
          initial={{ dueAt: Date.parse(run.dueAt) > Date.now() ? toLocalText(run.dueAt) : '' }}
          toInput={(values) => {
            const dueAt = toMoment(values.dueAt)
            return dueAt ? { ...input, dueAt } : null
          }}
        >
          {({ values, set, errors }) => (
            <DateTimeField label="New date" value={values.dueAt} onChange={(dueAt) => set({ dueAt })} error={errors.dueAt} />
          )}
        </FormDialog>
      ),
    },
    {
      label: 'Run as soon as possible',
      icon: PlayIcon,
      action: 'move_scheduled_run',
      blocked,
      dialog: (control) => (
        <PreviewConfirmDialog control={control} action="move_scheduled_run" input={input} title={`Run ${what} as soon as possible`} done="It will run soon" />
      ),
    },
    {
      label: 'Cancel',
      icon: CalendarXIcon,
      action: 'cancel_scheduled_run',
      destructive: true,
      dialog: (control) => (
        <PreviewConfirmDialog control={control} action="cancel_scheduled_run" input={input} title={`Cancel ${what}`} done="Planned action cancelled" destructive />
      ),
    },
  ]
}
