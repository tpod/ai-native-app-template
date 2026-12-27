import type { QueryResult } from '@/api/actions'

/** Words for the values of the housing example. A value added to the Api fails the type check here until it has one. */

export const certificateKinds: Record<QueryResult<'get_contractor'>['certificates'][number]['kind'], string> = {
  gas_registration: 'Gas registration',
  liability_insurance: 'Liability insurance',
}
