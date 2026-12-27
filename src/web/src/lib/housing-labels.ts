import type { QueryResult } from '@/api/actions'

/** Words for the values of the housing example. A value added to the Api fails the type check here until it has one. */

type Repair = QueryResult<'get_repair'>

export const repairCategories: Record<Repair['category'], string> = {
  gas: 'Gas',
  damp_and_mould: 'Damp and mould',
  heating: 'Heating',
  electrical: 'Electrical',
  plumbing: 'Plumbing',
  other: 'Other',
}

export const repairStatuses: Record<Repair['status'], string> = {
  reported: 'reported',
  assessed: 'assessed',
  work_done: 'work done',
  closed: 'closed',
  cancelled: 'cancelled',
}

export const repairUrgencies: Record<NonNullable<Repair['urgency']>, string> = {
  emergency: 'Emergency',
  possible_hazard: 'Possible hazard',
  routine: 'Routine',
}

export const investigationOutcomes: Record<NonNullable<Repair['investigation']>['outcome'], string> = {
  no_hazard: 'No hazard',
  significant_hazard: 'Significant hazard',
  emergency_hazard: 'Emergency hazard',
}

/** What must have happened by the deadline. */
export const repairDuties: Record<NonNullable<Repair['dueFor']>, string> = {
  investigate: 'Investigate',
  make_safe: 'Make safe',
  repair: 'Repair',
}

export const jobStatuses: Record<QueryResult<'get_work_order'>['status'], string> = {
  assigned: 'assigned',
  planned: 'planned',
  done: 'done',
  cancelled: 'cancelled',
}

/** The words as the options of a choice or a filter. */
export const optionsOf = <V extends string>(words: Record<V, string>) =>
  Object.entries<string>(words).map(([value, label]) => ({ value: value as V, label: label.charAt(0).toUpperCase() + label.slice(1) }))

export const certificateKinds: Record<QueryResult<'get_contractor'>['certificates'][number]['kind'], string> = {
  gas_registration: 'Gas registration',
  liability_insurance: 'Liability insurance',
}
