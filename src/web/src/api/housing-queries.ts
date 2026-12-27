import { readQuery } from './problem-error'
import { definePagedList, defineRecord } from './queries'

/** The cached queries of the housing example. */

export const buildingList = definePagedList('Building', 'list_buildings', { alsoShows: ['Home'] })
export const buildingDetail = defineRecord('Building', 'get_building', (id) => readQuery('get_building', { buildingId: id }), {
  alsoShows: ['Home', 'User'],
})

export const homeList = definePagedList('Home', 'list_homes', { alsoShows: ['Building', 'User'], within: ['buildingId'] })
export const homeDetail = defineRecord('Home', 'get_home', (id) => readQuery('get_home', { homeId: id }), { alsoShows: ['Building', 'User'] })

export const contractorList = definePagedList('Contractor', 'list_contractors')
export const contractorDetail = defineRecord('Contractor', 'get_contractor', (id) => readQuery('get_contractor', { contractorId: id }), {
  alsoShows: ['User'],
})

/** Everyone with the tenant role, by name, for a picker. */
export const peopleList = definePagedList('User', 'list_people')
