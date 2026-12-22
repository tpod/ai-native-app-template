import { readQuery } from './problem-error'
import { definePagedList, defineRecord } from './queries'

/** The cached queries of the Projects example. A file of its own, so that skill:remove-example can delete it. */

export const projectList = definePagedList('Project', 'list_projects')
export const projectDetail = {
  ...defineRecord('Project', 'get_project', (id) => readQuery('get_project', { projectId: id })),
  readMany: (ids: string[]) => readQuery('get_projects', { projectIds: ids }),
}
