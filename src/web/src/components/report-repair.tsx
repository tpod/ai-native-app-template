import { CheckboxField } from '@/components/checkbox-field'
import { ChoiceField } from '@/components/choice-field'
import { DialogButton } from '@/components/dialog-button'
import { FormDialog } from '@/components/form-dialog'
import { TextAreaField } from '@/components/text-area-field'
import { optionsOf, repairCategories } from '@/lib/housing-labels'

type Option = { id: string; label: string }

type Props = {
  /** Where the problem can be. With one home there is nothing to choose. */
  homes: Option[]
  /** The people who live there, when an officer reports it for one of them. Without them the user reports for themselves. */
  tenants?: Option[]
}

const categories = optionsOf(repairCategories)

const choices = (options: Option[]) => options.map(({ id, label }) => ({ value: id, label }))

/** With one option it is chosen already, and the form does not ask. */
const only = (options: Option[]) => (options.length === 1 ? options[0].id : '')

/** The button that reports a problem in a home, for the tenant or for an officer who heard it from them. */
export function ReportRepair({ homes, tenants }: Props) {
  return (
    <DialogButton
      dialog={(control) => (
        <FormDialog
          control={control}
          action="report_repair"
          title="Report repair"
          done="Repair reported"
          initial={{
            homeId: only(homes),
            tenantId: only(tenants ?? []),
            category: '' as (typeof categories)[number]['value'] | '',
            description: '',
            healthRisk: false,
            immediateDanger: false,
            inspectionRequested: false,
          }}
          toInput={({ category, description, tenantId, ...values }) =>
            values.homeId && category && description.trim() && (!tenants || tenantId)
              ? { ...values, category, description, tenantId: tenants ? tenantId : null }
              : null
          }
        >
          {({ values, set, errors }) => (
            <>
              {homes.length > 1 && (
                <ChoiceField label="Home" options={choices(homes)} value={values.homeId} onChange={(homeId) => set({ homeId })} error={errors.homeId} />
              )}
              {tenants && tenants.length > 1 && (
                <ChoiceField
                  label="Reported by"
                  options={choices(tenants)}
                  value={values.tenantId}
                  onChange={(tenantId) => set({ tenantId })}
                  error={errors.tenantId}
                />
              )}
              <ChoiceField
                label="Kind of problem"
                options={categories}
                value={values.category}
                onChange={(category) => set({ category })}
                error={errors.category}
              />
              <TextAreaField
                label="What is wrong"
                hint="Where it is, and since when."
                value={values.description}
                onChange={(description) => set({ description })}
                error={errors.description}
              />
              <CheckboxField
                label="Someone may be hurt within hours"
                hint="Such as a gas smell, or bare wires within reach."
                value={values.immediateDanger}
                onChange={(immediateDanger) => set({ immediateDanger })}
              />
              <CheckboxField
                label="It harms someone's health, or may do so"
                value={values.healthRisk}
                onChange={(healthRisk) => set({ healthRisk })}
              />
              <CheckboxField
                label={tenants ? 'The tenant wants someone to come and look' : 'I want someone to come and look'}
                value={values.inspectionRequested}
                onChange={(inspectionRequested) => set({ inspectionRequested })}
              />
            </>
          )}
        </FormDialog>
      )}
    >
      Report repair
    </DialogButton>
  )
}
