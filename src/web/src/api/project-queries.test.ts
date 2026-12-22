import { expect, it } from 'vitest'
import { projectDetail, projectList } from './project-queries'

it('finds the queries of a project by its type and id', () => {
  const input = { page: 1, pageSize: 25, includeCounts: true } as const

  expect(projectList.page(input).queryKey).toEqual(['Project', 'list', 'list_projects', input])
  expect(projectDetail.query('p1').queryKey).toEqual(['Project', 'item', 'p1', 'get_project'])
  expect(projectDetail.query('p1').meta?.viewed).toBe(true)
})
