import { CalendarClockIcon, CheckCheckIcon, XIcon } from 'lucide-react'
import type { QueryResult } from '@/api/actions'
import type { MenuItem } from '@/components/action-menu'
import { CheckboxField } from '@/components/checkbox-field'
import { DateTimeField } from '@/components/date-time-field'
import { FormDialog } from '@/components/form-dialog'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { toLocalText, toMoment } from '@/lib/app-time'
import { jobStatuses } from '@/lib/housing-labels'

type Job = Pick<QueryResult<'get_work_order'>, 'id' | 'status' | 'visitAt'>

export const isOpenJob = ({ status }: Pick<Job, 'status'>) => status === 'assigned' || status === 'planned'

/** Why nothing about the job changes any more, or false when it still can. */
const finished = (job: Job) => !isOpenJob(job) && `This job is ${jobStatuses[job.status]}.`

export const planVisitItem = (job: Job): MenuItem => ({
  label: job.visitAt ? 'Move visit' : 'Plan visit',
  icon: CalendarClockIcon,
  action: 'plan_visit',
  blocked: finished(job),
  dialog: (control) => (
    <FormDialog
      control={control}
      action="plan_visit"
      title={job.visitAt ? 'Move visit' : 'Plan visit'}
      done="Visit planned"
      description="The tenant sees the time with their repair. The app sends no message."
      initial={{ visitAt: job.visitAt ? toLocalText(job.visitAt) : '', tenantAgreed: false }}
      toInput={({ visitAt, tenantAgreed }) => {
        const moment = toMoment(visitAt)
        return moment ? { workOrderId: job.id, visitAt: moment, tenantAgreed } : null
      }}
    >
      {({ values, set, errors }) => (
        <>
          <DateTimeField label="Visit" value={values.visitAt} onChange={(visitAt) => set({ visitAt })} error={errors.visitAt} />
          <CheckboxField
            label="The tenant agreed to this time"
            hint="Needed for a visit at short notice or early in the day."
            value={values.tenantAgreed}
            onChange={(tenantAgreed) => set({ tenantAgreed })}
            error={errors.tenantAgreed}
          />
        </>
      )}
    </FormDialog>
  ),
})

export const completeJobItem = (job: Job): MenuItem => ({
  label: 'Job is done',
  icon: CheckCheckIcon,
  action: 'complete_work_order',
  blocked: finished(job),
  dialog: (control) => (
    <PreviewConfirmDialog control={control} action="complete_work_order" input={{ workOrderId: job.id }} title="Job is done" done="Job marked as done" />
  ),
})

export const cancelJobItem = (job: Job): MenuItem => ({
  label: 'Cancel job',
  icon: XIcon,
  action: 'cancel_work_order',
  destructive: true,
  blocked: finished(job),
  dialog: (control) => (
    <PreviewConfirmDialog
      control={control}
      action="cancel_work_order"
      input={{ workOrderId: job.id }}
      title="Cancel job"
      done="Job cancelled"
      destructive
    />
  ),
})
