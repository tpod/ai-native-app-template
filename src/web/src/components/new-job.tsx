import type { QueryResult } from '@/api/actions'
import { contractorList } from '@/api/housing-queries'
import { AmountField } from '@/components/amount-field'
import { CheckboxField } from '@/components/checkbox-field'
import { DialogButton } from '@/components/dialog-button'
import { FormDialog } from '@/components/form-dialog'
import { RecordPicker, type Picked } from '@/components/record-picker'
import { TextAreaField } from '@/components/text-area-field'
import { toAmount } from '@/lib/amount'
import { formatDate } from '@/lib/app-time'

type Contractor = QueryResult<'list_contractors'>['items'][number]

/** What decides whether the contractor may take the job, so that nobody has to try. */
const describe = ({ name, gasRegisteredUntil, insuredUntil, openJobs }: Contractor) => ({
  label: name,
  detail: [
    gasRegisteredUntil ? `Gas until ${formatDate(gasRegisteredUntil)}` : 'No gas registration',
    insuredUntil ? `insured until ${formatDate(insuredUntil)}` : 'not insured',
    `${openJobs} open ${openJobs === 1 ? 'job' : 'jobs'}`,
  ].join(', '),
})

/** The button that gives a contractor a job for a repair. */
export function NewJob({ repair: { id, category } }: { repair: Pick<QueryResult<'get_repair'>, 'id' | 'category'> }) {
  const gas = category === 'gas'
  return (
    <DialogButton
      size="sm"
      dialog={(control) => (
        <FormDialog
          control={control}
          action="create_work_order"
          title="New job"
          done="Job created"
          initial={{ contractor: null as Picked | null, instructions: '', estimate: '', gasWork: gas }}
          toInput={({ contractor, instructions, estimate, gasWork }) => {
            const amount = toAmount(estimate)
            return contractor && instructions.trim() && amount !== null
              ? { repairId: id, contractorId: contractor.id, instructions, estimate: amount, gasWork }
              : null
          }}
        >
          {({ values, set, errors }) => (
            <>
              <RecordPicker
                label="Contractor"
                list={contractorList}
                noun="contractors"
                only={{ status: ['active'] }}
                describe={describe}
                value={values.contractor}
                onChange={(contractor) => set({ contractor }, 'contractorId')}
                error={errors.contractorId}
              />
              <TextAreaField
                label="Instructions"
                hint="What to do and where. The contractor does not see what the tenant wrote."
                value={values.instructions}
                onChange={(instructions) => set({ instructions })}
                error={errors.instructions}
              />
              <AmountField
                label="Estimate in pounds"
                hint="Such as 420 or 420.50."
                value={values.estimate}
                onChange={(estimate) => set({ estimate })}
                error={errors.estimate}
              />
              {gas ? (
                <p className="text-sm text-muted-foreground">This is gas work, so the contractor needs a gas registration.</p>
              ) : (
                <CheckboxField
                  label="The job touches gas"
                  hint="Only a contractor with a gas registration may do it."
                  value={values.gasWork}
                  onChange={(gasWork) => set({ gasWork })}
                  error={errors.gasWork}
                />
              )}
            </>
          )}
        </FormDialog>
      )}
    >
      New job
    </DialogButton>
  )
}
