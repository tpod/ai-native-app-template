import type { Page } from '@playwright/test'
import type { QueryResult } from '@/api/actions'
import { expect, expectAccessible, expectNoSidewaysScroll, phone, settled, test, type MockApi } from './fixtures'
import { bob, entry, openHistory, type Entry } from './history-mocks'

type Chain = QueryResult<'get_history_chain'>
type Change = Chain['changes'][number]
type Step = Change['steps'][number]
type Status = NonNullable<Chain['status']>

const NOW = '2026-01-03T09:00:00Z'
const START = '2026-01-03T08:58:00Z'
const chain = '0199a000-0000-7000-8000-0000000000c1'
const otherChain = '0199a000-0000-7000-8000-0000000000c2'
const runId = '0199a000-0000-7000-8000-0000000000f1'

const executionOf = (n: number) => `0199a000-0000-7000-8000-000000001${String(n).padStart(3, '0')}`

/** Change `n` of the chain, set off by change `causedBy`. The first is alice's, the others a handler's. */
function changeOf(n: number, causedBy: number | null, more: Partial<Change> = {}, about: Partial<Entry> = {}): Change {
  const change: Entry = {
    ...entry(n),
    executionId: executionOf(n),
    correlationId: chain,
    occurredAt: more.occurredAt ?? START,
    ...(causedBy === null ? { userName: 'alice' } : { channel: 'in_process', cause: { kind: 'event', basis: 'recorded', name: 'role-mailer', reference: null, dueAt: null } }),
    ...about,
  }
  return {
    id: n,
    executionId: executionOf(n),
    causedBy: causedBy === null ? null : executionOf(causedBy),
    occurredAt: START,
    hidden: false,
    hiddenEntries: 0,
    entries: [{ aggregateType: 'User', aggregateId: bob.id, recordName: 'bob', change }],
    steps: [],
    ...more,
  }
}

/** One the user may not see. */
const hiddenChange = (n: number, causedBy: number | null) => changeOf(n, causedBy, { hidden: true, hiddenEntries: 1, entries: [] })

const run = (state: Step['state'], more: Partial<Step> = {}): Step => ({
  kind: 'run',
  state,
  hidden: false,
  name: 'remind-after-a-week',
  action: 'send_reminder',
  runId,
  dueAt: '2026-01-12T09:00:00Z',
  dueRule: '9 days after the question',
  nextAttemptAt: null,
  why: 'Nobody has answered yet',
  errorCode: null,
  error: null,
  endedBy: null,
  ...more,
})

const handler = (state: Step['state'], more: Partial<Step> = {}): Step =>
  run(state, { kind: 'handler', name: 'role-mailer', action: null, runId: null, dueAt: null, dueRule: null, why: null, ...more })

const planned = { eventType: 'schedule.run_planned', payload: { runId } }

const statusOf = (state: Status['state'], more: Partial<Status> = {}): Status => ({
  state,
  openSteps: 0,
  nextAction: null,
  nextAt: null,
  changes: 2,
  hiddenChanges: 0,
  records: 1,
  startedAt: START,
  lastChangeAt: START,
  ...more,
})

const waiting: Chain = {
  status: statusOf('waiting', { openSteps: 1, nextAction: 'send_reminder', nextAt: '2026-01-12T09:00:00Z' }),
  changes: [changeOf(1, null), changeOf(2, 1, { occurredAt: '2026-01-03T08:58:01Z', steps: [run('planned')] }, planned)],
}

const dialog = (page: Page) => page.getByRole('dialog')
const state = (page: Page) => dialog(page).getByRole('status')
/** The rows of a chain. Its first list is the tree; the history below it is hidden. */
const row = (page: Page, text: string | RegExp) => dialog(page).getByRole('button', { expanded: false }).or(dialog(page).getByRole('button', { expanded: true })).filter({ hasText: text })
const items = (page: Page) => dialog(page).locator('li').visible()
const opened = (page: Page) => dialog(page).getByText('You opened this')
const x = async (page: Page, text: string | RegExp) => (await row(page, text).locator('svg').first().boundingBox())!.x

/** Opens the chain from the history entry of change `n`. */
async function openChain(page: Page, api: MockApi, answer: Chain, n = 2) {
  api.onQuery('get_history_chain', answer)
  api.onQuery('get_history', [{ ...entry(n), executionId: executionOf(n), correlationId: chain, chainChanges: 3 }])
  await openHistory(page, api)
  await page.getByRole('button', { name: 'Show chain of Changed' }).click()
}

test.beforeEach(({ page }) => page.clock.install({ time: new Date(NOW) }))

test('says what a chain waits for, and shows the planned step below its cause', async ({ page, api }) => {
  await openChain(page, api, waiting)

  await expect(state(page)).toContainText('Waiting until Jan 12, 2026')
  await expect(state(page)).toContainText('Then: send reminder.')
  await expect(state(page)).toContainText('2 changes on 1 record so far')
  await expect(dialog(page).getByText('Now, 9 days to go')).toBeVisible()
  const step = dialog(page).locator('ol ol ol > li')
  await expect(step).toContainText('Send reminder')
  await expect(step).toContainText('Jan 12, 2026, 9:00 AM · 9 days after the question')
  await expect(step.getByText('Planned', { exact: true })).toBeVisible()
  await expect(row(page, 'alice')).toContainText('alice · Web or API · 2 minutes ago')
  await expect(row(page, 'The system')).toContainText('The system · 1 second later')
  expect(api.inputs('get_history_chain').at(-1)?.correlationId).toBe(chain)
})

test('draws a single follow-up straight down and several as branches', async ({ page, api }) => {
  await openChain(page, api, {
    status: statusOf('finished', { changes: 4 }),
    changes: [
      changeOf(1, null),
      changeOf(2, 1, {}, { eventType: 'user.renamed' }),
      changeOf(3, 2, {}, { eventType: 'user.moved' }),
      changeOf(4, 2, {}, { eventType: 'user.greeted' }),
    ],
  })

  const start = await x(page, 'alice')
  expect(await x(page, 'Renamed')).toBe(start)
  expect(await x(page, 'Moved')).toBeGreaterThan(start)
  expect(await x(page, 'Greeted')).toBe(await x(page, 'Moved'))
})

test('stops making room after three branches, and says in words what set a change off', async ({ page, api }) => {
  const fork = (from: number, first: number) => [changeOf(first, from, {}, { eventType: `user.left_${first}` }), changeOf(first + 1, from, {}, { eventType: `user.right_${first}` })]
  await openChain(page, api, {
    status: statusOf('finished', { changes: 9 }),
    changes: [changeOf(1, null), ...fork(1, 2), ...fork(2, 4), ...fork(4, 6), ...fork(6, 8)],
  })

  expect(await x(page, 'Left 8')).toBe(await x(page, 'Left 6'))
  await expect(row(page, 'Left 8')).toContainText('Set off by bob')
  await expect(row(page, 'Left 6')).not.toContainText('Set off by')
})

test('opens a row with its cause, reason and settings used', async ({ page, api }) => {
  const settingsUsed = [
    { name: 'note.open_limit', value: '5', unit: 'notes', level: 'standard', scopeId: null, entryId: null, startsAt: null, isDefault: true, clamped: false },
  ]
  await openChain(page, api, { ...waiting, changes: [changeOf(1, null, {}, { reason: 'Asked by phone', settingsUsed }), waiting.changes[1]] })

  await row(page, 'alice').click()

  await expect(row(page, 'alice')).toHaveAttribute('aria-expanded', 'true')
  await expect(dialog(page).getByText('Asked by phone (given by the caller)')).toBeVisible()
  await expect(dialog(page).getByText('note.open_limit: 5 notes')).toBeVisible()

  await row(page, 'Send reminder').press('Enter')

  await expect(dialog(page).getByText('Nobody has answered yet')).toBeVisible()
  await row(page, 'Send reminder').press('Enter')
  await expect(dialog(page).getByText('Nobody has answered yet')).toHaveCount(0)
})

test('marks the change whose chain was opened, and brings it into view', async ({ page, api }) => {
  const changes = [changeOf(1, null), ...Array.from({ length: 29 }, (_, i) => changeOf(i + 2, i + 1))]
  await openChain(page, api, { status: statusOf('finished', { changes: 30 }), changes }, 30)

  await expect(opened(page)).toHaveCount(1)
  await expect(opened(page)).toBeInViewport()
})

test('shows a change that the user may not see as a placeholder', async ({ page, api }) => {
  await openChain(page, api, { status: statusOf('finished', { hiddenChanges: 1 }), changes: [hiddenChange(1, null), changeOf(2, 1)] })

  await expect(items(page)).toHaveCount(2)
  await expect(items(page).first()).toContainText("A change you don't have access to")
  await expect(state(page)).toContainText("1 you can't see")
  await expectAccessible(page)
})

test('says so when nothing of a chain can be shown, and goes back', async ({ page, api }) => {
  await openChain(page, api, { status: null, changes: [] })

  await expect(dialog(page)).toContainText('No changes of this chain to show.')
  await page.getByRole('button', { name: 'Back' }).click()
  await expect(items(page)).toHaveCount(1)
})

test('says what needs attention and why', async ({ page, api }) => {
  const stuck = run('needs_attention', { error: 'Only three reminders are allowed.', errorCode: 'rule.blocked' })
  await openChain(page, api, {
    status: statusOf('needs_attention', { openSteps: 1, nextAction: 'send_reminder' }),
    changes: [changeOf(1, null), changeOf(2, 1, { steps: [stuck] }, { eventType: 'schedule.run_needs_attention', payload: { runId } })],
  })

  await expect(state(page)).toContainText('“Send reminder” did not run. A person has to decide.')
  await expect(items(page)).toHaveCount(2)
  await expect(items(page).last()).toContainText('Needs attention')
  await expect(items(page).last()).toContainText('Only three reminders are allowed.')
  await expect(dialog(page).getByRole('link', { name: 'See the rules' })).toBeVisible()
})

test('says that a run is overdue once its date passes', async ({ page, api }) => {
  const soon = '2026-01-03T09:05:00Z'
  await openChain(page, api, {
    status: { ...waiting.status!, nextAt: soon },
    changes: [changeOf(1, null), changeOf(2, 1, { steps: [run('planned', { dueAt: soon })] }, planned)],
  })
  await expect(state(page)).toContainText('Waiting until')

  await page.clock.runFor('05:02')

  await expect(state(page)).toContainText('Overdue')
  await expect(dialog(page).locator('ol').getByText('Overdue', { exact: true })).toBeVisible()
  await expect(dialog(page).getByText(/to go$/)).toHaveCount(0)

  // It ran and had nothing to change, which raises no event.
  api.onQuery('get_history_chain', { status: statusOf('finished'), changes: [changeOf(1, null), changeOf(2, 1, { steps: [run('done')] }, planned)] })
  await page.clock.runFor('00:30')

  await expect(state(page)).toContainText('Finished')
})

test('shows a chain whose opened change is on the next page', async ({ page, api }) => {
  const all = [changeOf(1, null), ...Array.from({ length: 50 }, (_, i) => changeOf(i + 2, i + 1))]
  await openChain(page, api, { status: null, changes: [] }, 51)
  api.onQuery('get_history_chain', ({ afterId }) => ({
    status: statusOf('finished', { changes: 51 }),
    changes: afterId ? all.slice(50) : all.slice(0, 50),
  }))
  await page.getByRole('button', { name: 'Back' }).click()
  await api.change('User', bob.id)
  await page.getByRole('button', { name: 'Show chain of Changed' }).click()
  await expect(items(page)).toHaveCount(50)
  await expect(opened(page)).toHaveCount(0)

  await dialog(page).getByRole('button', { name: 'Load more' }).click()

  await expect(opened(page)).toBeInViewport()
  await expect(items(page)).toHaveCount(51)
})

test('adds a change that arrives while the chain is open', async ({ page, api }) => {
  await openChain(page, api, waiting)
  await expect(state(page)).toContainText('Waiting until')
  api.onQuery('get_history_chain', {
    status: statusOf('finished', { changes: 3, lastChangeAt: '2026-01-12T09:00:01Z' }),
    changes: [waiting.changes[0], { ...waiting.changes[1], steps: [] }, changeOf(3, 2, { occurredAt: '2026-01-12T09:00:01Z' }, { eventType: 'user.reminded' })],
  })

  await api.change('User', bob.id)

  await expect(row(page, 'Reminded')).toBeVisible()
  await expect(state(page)).toContainText('Finished')
  await expect(state(page)).toContainText('3 changes on 1 record, over 9 days')
  await expect(dialog(page).getByText('9 days later')).toBeVisible()
})

test('reads a chain again while a handler works, and stops after', async ({ page, api }) => {
  await openChain(page, api, { status: statusOf('working', { openSteps: 1 }), changes: [changeOf(1, null, { steps: [handler('working')] })] }, 1)
  await expect(state(page)).toContainText('1 follow-up has not run yet.')
  const before = api.queried('get_history_chain')

  await page.clock.runFor(2500)

  await expect.poll(() => api.queried('get_history_chain')).toBeGreaterThan(before)
  api.onQuery('get_history_chain', { status: statusOf('finished', { changes: 1 }), changes: [changeOf(1, null)] })
  await page.clock.runFor(2500)
  await expect(state(page)).toContainText('Finished')
  const after = api.queried('get_history_chain')
  await page.clock.runFor(30_000)
  expect(api.queried('get_history_chain')).toBe(after)
})

test('says when a handler is tried again, and that one gave up', async ({ page, api }) => {
  await openChain(
    page,
    api,
    {
      status: statusOf('needs_attention', { openSteps: 1 }),
      changes: [changeOf(1, null, { steps: [handler('retrying', { nextAttemptAt: '2026-01-03T09:30:00Z' }), handler('gave_up', { name: 'note-taker', error: 'No answer' })] })],
    },
    1,
  )

  await expect(state(page)).toContainText('A follow-up failed and is not tried again.')
  await expect(items(page).nth(1)).toContainText('Role mailer')
  await expect(items(page).nth(1)).toContainText('Trying again')
  await expect(items(page).nth(1)).toContainText('Next try: Jan 3, 2026, 9:30 AM')
  await expect(row(page, 'Note taker')).toContainText('Gave up')
  await row(page, 'Note taker').click()
  await expect(dialog(page).getByText('No answer')).toBeVisible()
})

const calledOff = run('called_off', {
  endedBy: { correlationId: otherChain, executionId: executionOf(80), occurredAt: '2026-01-03T08:59:00Z', userId: null, userName: 'tom', agentName: null },
})

test('shows a run that was called off, and the chain that did it, and goes back one at a time', async ({ page, api }) => {
  const first: Chain = { status: statusOf('finished'), changes: [changeOf(1, null), changeOf(2, 1, { steps: [calledOff] }, planned)] }
  await openChain(page, api, first)
  await expect(state(page)).toContainText('The planned step was called off.')
  await expect(items(page).last()).toContainText('Called off by tom · 1 minute ago')
  await expect(items(page).last().getByText('Called off', { exact: true })).toBeVisible()
  api.onQuery('get_history_chain', ({ correlationId }) =>
    correlationId === chain ? first : { status: statusOf('finished', { changes: 1 }), changes: [changeOf(80, null, {}, { userName: 'tom', eventType: 'user.answered' })] },
  )

  await page.getByRole('button', { name: 'Show that chain, which called off “Send reminder”' }).click()

  await expect(items(page)).toHaveCount(1)
  await expect(items(page).first()).toContainText('Answered')
  await expect(items(page).first()).toContainText('You opened this')
  expect(api.inputs('get_history_chain').at(-1)?.correlationId).toBe(otherChain)

  await page.getByRole('button', { name: 'Back' }).click()
  await expect(items(page)).toHaveCount(3)
  await expect(opened(page)).toHaveCount(1)

  await page.getByRole('button', { name: 'Back' }).click()
  await expect(page.getByRole('button', { name: 'Show chain of Changed' })).toBeVisible()
})

test('says who moved a run, and offers no chain when it is this one', async ({ page, api }) => {
  const moved = (userName: string | null, id: string, correlationId: string) =>
    run('moved', { runId: id, endedBy: { ...calledOff.endedBy!, userName, correlationId } })
  await openChain(page, api, {
    status: statusOf('finished'),
    changes: [changeOf(1, null), changeOf(2, 1, { steps: [moved('alice', 'run-1', otherChain), moved(null, 'run-2', chain)] })],
  })

  await expect(items(page).nth(2)).toContainText('Moved by alice')
  await expect(items(page).nth(3)).toContainText('Moved by the system')
  await expect(items(page).nth(2).getByRole('button', { name: /^Show that chain, which moved/ })).toBeVisible()
  await expect(items(page).nth(3).getByRole('button', { name: /^Show that chain/ })).toHaveCount(0)
})

test('says that a run had nothing to change', async ({ page, api }) => {
  await openChain(page, api, { status: statusOf('finished'), changes: [changeOf(1, null), changeOf(2, 1, { steps: [run('done')] }, planned)] })

  await expect(items(page).last()).toContainText('Nothing had to change')
  await expect(items(page).last().getByText('Done', { exact: true })).toBeVisible()
})

const followUps = (more: (n: number) => Partial<Change> = () => ({})) => Array.from({ length: 19 }, (_, i) => changeOf(i + 2, 1, more(i + 2), { eventType: `user.step_${i + 2}` }))

test('shows five of many follow-ups, and the others when asked', async ({ page, api }) => {
  await openChain(page, api, { status: statusOf('finished', { changes: 20 }), changes: [changeOf(1, null), ...followUps()] }, 1)
  await expect(row(page, /Step \d/)).toHaveCount(5)

  await dialog(page).getByRole('button', { name: 'Show 14 more' }).click()

  await expect(row(page, /Step \d/)).toHaveCount(19)
  await expect(row(page, 'Step 7')).toBeFocused()
  await expect(dialog(page).getByRole('button', { name: /more$/ })).toHaveCount(0)
})

test('keeps the opened change and open steps in sight among many', async ({ page, api }) => {
  await openChain(
    page,
    api,
    { status: statusOf('waiting', { openSteps: 1, changes: 20 }), changes: [changeOf(1, null), ...followUps((n) => (n === 15 ? { steps: [run('planned')] } : {}))] },
    12,
  )

  await expect(row(page, 'Step 12')).toContainText('You opened this')
  await expect(row(page, 'Send reminder')).toBeVisible()
  await expect(dialog(page).getByRole('button', { name: 'Show 12 more' })).toBeVisible()
})

for (const colorScheme of ['light', 'dark'] as const)
  test(`is accessible, and fits a phone, in the ${colorScheme} theme`, async ({ page, api }) => {
    await page.emulateMedia({ colorScheme })
    await page.setViewportSize(phone)
    await openChain(page, api, {
      status: waiting.status,
      changes: [
        changeOf(1, null),
        changeOf(2, 1, { steps: [run('planned'), calledOff, handler('retrying')] }, planned),
        changeOf(3, 2, { steps: [run('needs_attention', { errorCode: 'rule.blocked', error: 'Only three reminders are allowed.' })] }),
        hiddenChange(4, 2),
      ],
    })
    await row(page, 'alice').click()

    await expectAccessible(page)
    await settled(page)
    expect(await dialog(page).evaluate((panel) => panel.scrollWidth - panel.clientWidth)).toBe(0)
    await expectNoSidewaysScroll(page)
  })
