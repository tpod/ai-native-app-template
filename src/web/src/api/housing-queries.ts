import { readQuery } from './problem-error'
import { defineList, definePagedList, defineRecord } from './queries'

/** The cached queries of the housing example. */

export const buildingList = definePagedList('Building', 'list_buildings', { alsoShows: ['Home'] })
export const buildingDetail = {
  ...defineRecord('Building', 'get_building', (id) => readQuery('get_building', { buildingId: id }), { alsoShows: ['Home', 'User'] }),
  readMany: (ids: string[]) => readQuery('get_buildings', { buildingIds: ids }),
}

export const homeList = definePagedList('Home', 'list_homes', { alsoShows: ['Building', 'User'], within: ['buildingId'] })
export const homeDetail = defineRecord('Home', 'get_home', (id) => readQuery('get_home', { homeId: id }), { alsoShows: ['Building', 'User'] })

export const contractorList = definePagedList('Contractor', 'list_contractors', { alsoShows: ['WorkOrder'] })
export const contractorDetail = defineRecord('Contractor', 'get_contractor', (id) => readQuery('get_contractor', { contractorId: id }), {
  alsoShows: ['User', 'WorkOrder'],
})

export const repairList = definePagedList('Repair', 'list_repairs', { alsoShows: ['Building', 'Home'], within: ['homeId', 'mine'] })
export const repairDetail = defineRecord('Repair', 'get_repair', (id) => readQuery('get_repair', { repairId: id }), {
  alsoShows: ['Building', 'Home', 'User'],
})

export const workOrderList = definePagedList('WorkOrder', 'list_work_orders', {
  alsoShows: ['Building', 'Contractor', 'Home'],
  within: ['contractorId', 'repairId'],
})
export const workOrderDetail = defineRecord('WorkOrder', 'get_work_order', (id) => readQuery('get_work_order', { workOrderId: id }), {
  alsoShows: ['Building', 'Contractor', 'Home'],
})

/** The homes the signed-in user lives in. */
export const myHomes = defineList('Home', 'list_my_homes', { alsoShows: ['Building'] })

/** Everyone with the tenant role, by name, for a picker. */
export const peopleList = definePagedList('User', 'list_people')
