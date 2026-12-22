import { expect, it } from 'vitest'
import type { ListPrefetch } from '@/hooks/use-list-prefetch'
import { projectDetail, projectList } from './project-queries'

it('finds the queries of a project by its type and id', () => {
  const input = { page: 1, pageSize: 25, includeCounts: true } as const

  expect(projectList.page(input).queryKey).toEqual(['Project', 'list', 'list_projects', input])
  expect(projectDetail.query('p1').queryKey).toEqual(['Project', 'item', 'p1', 'get_project'])
  expect(projectDetail.query('p1').meta?.viewed).toBe(true)
})

it('loads the records of a page only when they can be read together', () => {
  const { type, query } = projectDetail

  const together: ListPrefetch = { detail: projectDetail, rows: 'page' }
  // @ts-expect-error -- without readMany this would be one request per row
  const oneByOne: ListPrefetch = { detail: { type, query }, rows: 'page' }

  // The type check is the test. This keeps the two in use.
  expect([together, oneByOne]).toHaveLength(2)
})
