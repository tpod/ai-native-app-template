import { expect, it } from 'vitest'
import type { ListPrefetch } from '@/hooks/use-list-prefetch'
import { buildingDetail, buildingList } from './housing-queries'

it('finds the queries of a record by its type and id', () => {
  const input = { page: 1, pageSize: 25, includeCounts: true } as const

  expect(buildingList.page(input).queryKey).toEqual(['Building', 'list', 'list_buildings', input])
  expect(buildingDetail.query('b1').queryKey).toEqual(['Building', 'item', 'b1', 'get_building'])
  expect(buildingDetail.query('b1').meta?.viewed).toBe(true)
})

it('loads the records of a page only when they can be read together', () => {
  const { type, query } = buildingDetail

  const together: ListPrefetch = { detail: buildingDetail, rows: 'page' }
  // @ts-expect-error -- without readMany this would be one request per row
  const oneByOne: ListPrefetch = { detail: { type, query }, rows: 'page' }

  // The type check is the test. This keeps the two in use.
  expect([together, oneByOne]).toHaveLength(2)
})
