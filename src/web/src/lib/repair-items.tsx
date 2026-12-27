import { CheckCheckIcon, CircleCheckIcon, GaugeIcon, RotateCcwIcon, SearchCheckIcon, SendIcon, WrenchIcon, XIcon, type LucideIcon } from 'lucide-react'
import type { QueryResult } from '@/api/actions'
import type { MenuItem } from '@/components/action-menu'
import { CheckboxField } from '@/components/checkbox-field'
import { ChoiceField } from '@/components/choice-field'
import { DateField } from '@/components/date-field'
import { FormDialog } from '@/components/form-dialog'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { TextAreaField } from '@/components/text-area-field'
import { today } from '@/lib/app-time'
import { investigationOutcomes, optionsOf, repairStatuses, repairUrgencies } from '@/lib/housing-labels'

export type Repair = QueryResult<'get_repair'>
type Status = Repair['status']

const urgencies = optionsOf(repairUrgencies)
const outcomes = optionsOf(investigationOutcomes)

/** Why the record's state does not allow it now, or false when it does. */
const notIn = ({ status }: Repair, allowed: Status[], also: string) =>
  !allowed.includes(status) && (status === 'closed' || status === 'cancelled' ? `This repair is ${repairStatuses[status]}.` : also)

export const assessItem = (repair: Repair): MenuItem => ({
  label: 'Assess',
  icon: GaugeIcon,
  action: 'assess_repair',
  blocked:
    notIn(repair, ['reported', 'assessed'], 'The work is done.') || (repair.investigation !== null && 'It has been investigated, and the outcome set the deadline.'),
  dialog: (control) => (
    <FormDialog
      control={control}
      action="assess_repair"
      title="Assess repair"
      done="Repair assessed"
      description="The urgency sets the deadline."
      initial={{ urgency: (repair.urgency ?? '') as (typeof urgencies)[number]['value'] | '' }}
      toInput={({ urgency }) => (urgency ? { repairId: repair.id, urgency } : null)}
    >
      {({ values, set, errors }) => (
        <ChoiceField label="Urgency" options={urgencies} value={values.urgency} onChange={(urgency) => set({ urgency })} error={errors.urgency} />
      )}
    </FormDialog>
  ),
})

export const investigateItem = (repair: Repair): MenuItem => ({
  label: 'Record investigation',
  icon: SearchCheckIcon,
  action: 'record_investigation',
  blocked: notIn(repair, ['assessed', 'work_done'], 'Assess it first.'),
  dialog: (control) => (
    <FormDialog
      control={control}
      action="record_investigation"
      title="Record investigation"
      done="Investigation recorded"
      description="What it found sets the deadline for the work. The tenant sees it once the findings were sent."
      initial={{
        outcome: '' as (typeof outcomes)[number]['value'] | '',
        findings: '',
        physicalInspection: false,
        concludedOn: today(),
      }}
      toInput={({ outcome, findings, ...values }) =>
        outcome && findings.trim() && values.concludedOn ? { repairId: repair.id, outcome, findings, ...values } : null
      }
    >
      {({ values, set, errors }) => (
        <>
          <ChoiceField label="Outcome" options={outcomes} value={values.outcome} onChange={(outcome) => set({ outcome })} error={errors.outcome} />
          <TextAreaField
            label="Findings"
            hint="A summary for the tenant: what you found, and what happens next."
            value={values.findings}
            onChange={(findings) => set({ findings })}
            error={errors.findings}
          />
          <CheckboxField
            label="Someone inspected the home"
            hint={repair.inspectionRequested ? 'The tenant asked for an inspection.' : undefined}
            value={values.physicalInspection}
            onChange={(physicalInspection) => set({ physicalInspection })}
            error={errors.physicalInspection}
          />
          <DateField label="Concluded on" value={values.concludedOn} onChange={(concludedOn) => set({ concludedOn })} error={errors.concludedOn} />
        </>
      )}
    </FormDialog>
  ),
})

/** A change of a repair that needs no input. */
type Simple = 'send_findings' | 'record_work_done' | 'confirm_repair' | 'reopen_repair' | 'close_repair' | 'cancel_repair'

/** The server refuses it too. With the reason here, nobody has to try. */
const openJobs = ({ openWorkOrders }: Repair) =>
  Number(openWorkOrders) > 0 && (Number(openWorkOrders) === 1 ? 'A job is still open.' : `${openWorkOrders} jobs are still open.`)

const simple = (repair: Repair, action: Simple, words: { label: string; done: string; icon: LucideIcon; destructive?: boolean; blocked: string | false }): MenuItem => ({
  ...words,
  action,
  dialog: (control) => (
    <PreviewConfirmDialog
      control={control}
      action={action}
      input={{ repairId: repair.id }}
      title={words.label}
      done={words.done}
      destructive={words.destructive}
    />
  ),
})

/** The app sends nothing itself, so the label says that the officer did. */
export const sendFindingsItem = (repair: Repair): MenuItem =>
  simple(repair, 'send_findings', {
    label: 'Findings were sent',
    done: 'Findings shown to the tenant',
    icon: SendIcon,
    blocked: !repair.investigation ? 'There is no investigation yet.' : repair.investigation.sentAt !== null && 'The tenant has them already.',
  })

export const workDoneItem = (repair: Repair): MenuItem =>
  simple(repair, 'record_work_done', {
    label: 'Work is done',
    done: 'Work recorded as done',
    icon: WrenchIcon,
    blocked: notIn(repair, ['assessed'], repair.status === 'reported' ? 'Assess it first.' : 'The work is done already.') || openJobs(repair),
  })

const notDone = (repair: Repair) => notIn(repair, ['work_done'], 'The work is not done yet.')

export const confirmItem = (repair: Repair): MenuItem =>
  simple(repair, 'confirm_repair', {
    label: 'Problem is solved',
    done: 'Repair confirmed',
    icon: CircleCheckIcon,
    blocked: notDone(repair) || (repair.confirmed && 'The tenant confirmed it already.'),
  })

export const reopenItem = (repair: Repair): MenuItem =>
  simple(repair, 'reopen_repair', { label: 'Problem is still there', done: 'Repair opened again', icon: RotateCcwIcon, blocked: notDone(repair) })

export const closeItem = (repair: Repair): MenuItem =>
  simple(repair, 'close_repair', { label: 'Close repair', done: 'Repair closed', icon: CheckCheckIcon, blocked: notDone(repair) })

export const cancelItem = (repair: Repair): MenuItem =>
  simple(repair, 'cancel_repair', {
    label: 'Cancel repair',
    done: 'Repair cancelled',
    icon: XIcon,
    destructive: true,
    blocked: notIn(repair, ['reported', 'assessed'], 'The work is done.') || openJobs(repair),
  })
