import { describe, expect, it } from 'vitest'
import type { Problem } from '@/api/actions'
import { fieldErrors } from '@/lib/problem'

const problem = (code: string, details: unknown): Problem => ({
  type: 'about:blank',
  title: 'Failed',
  status: 422,
  detail: '',
  code,
  details,
  suggestion: '',
  traceId: '',
})

describe('fieldErrors', () => {
  it('gives the message and suggestion of each field', () => {
    const errors = fieldErrors(
      problem('validation.failed', {
        fields: [
          { field: 'url', code: 'webhook_url.invalid', message: 'Not a URL.', suggestion: 'Start with https://.' },
          { field: 'name', code: 'name.empty', message: 'Empty.', suggestion: '' },
        ],
      }),
    )

    expect(errors).toEqual({ url: 'Not a URL. Start with https://.', name: 'Empty.' })
  })

  it('counts an indexed field as its list', () => {
    const errors = fieldErrors(
      problem('validation.failed', { fields: [{ field: 'events[0]', code: 'x.y', message: 'Unknown event.', suggestion: '' }] }),
    )

    expect(errors).toEqual({ events: 'Unknown event.' })
  })

  it('gives nothing for a problem of another kind', () => {
    expect(fieldErrors(problem('preview.stale', { reason: 'version_changed' }))).toEqual({})
  })
})
