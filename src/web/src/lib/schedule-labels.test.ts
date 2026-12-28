import { describe, expect, it } from 'vitest'
import { actionText, purposeText, stateLabel, stateTone } from './schedule-labels'

describe('stateLabel', () => {
  it('has words for each state', () => {
    expect((['planned', 'paused', 'needs_attention', 'done', 'cancelled'] as const).map((state) => stateLabel(state, false))).toEqual([
      'Planned',
      'Paused',
      'Needs attention',
      'Done',
      'Cancelled',
    ])
  })

  it('says that a planned run is late, and no other', () => {
    expect(stateLabel('planned', true)).toBe('Overdue')
    expect(stateLabel('paused', true)).toBe('Paused')
    expect(stateLabel('done', true)).toBe('Done')
  })

  it('marks what somebody has to look at', () => {
    expect(stateTone('needs_attention', false)).toBe('warning')
    expect(stateTone('planned', true)).toBe('warning')
    expect(stateTone('planned', false)).toBe('neutral')
    expect(stateTone('done', true)).toBe('success')
  })
})

describe('words for names', () => {
  it('turns the name of an action or a purpose into a sentence', () => {
    expect(actionText('send_reminder')).toBe('Send reminder')
    expect(purposeText('remind-after-a-week')).toBe('Remind after a week')
  })
})
