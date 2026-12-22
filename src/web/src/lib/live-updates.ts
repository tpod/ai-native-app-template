import { baseUrl } from '@/api/client'
import type { Hint } from '@/lib/freshness'

/** Changes within this time become one refetch. Random up to here, so the browsers that see one change do not all ask at once. */
const MERGE_MS = 500
const FIRST_RETRY_MS = 1000
const MAX_RETRY_MS = 30_000

/** `EventSource.CLOSED`: the browser has given up. While it reconnects by itself, the state is 0. */
const CLOSED = 2

export type LiveUpdates = {
  /** The user this page was loaded for. */
  userId: string
  /** The stream is there for the first time, so all that was read before may be old. */
  onStart: () => void
  /** What changed since the last call: the newest version of each. */
  onHints: (hints: Hint[]) => void
  /** Whether the stream is connected now. Each failed attempt says so again. */
  onConnection: (connected: boolean) => void
  onReset: (clear: boolean) => void
  onOtherUser: () => void
  /** False ends the updates. A rejection means "unknown": try again. */
  hasSession: () => Promise<boolean>
  open?: (url: string) => EventSource
}

/** Follows `GET /api/changes` until the returned function is called. */
export function startLiveUpdates({
  userId,
  onStart,
  onHints,
  onConnection,
  onReset,
  onOtherUser,
  hasSession,
  open = (url) => new EventSource(url),
}: LiveUpdates): () => void {
  let source: EventSource
  let position = ''
  let wasConnected = false
  let stopped = false
  let retryMs = FIRST_RETRY_MS
  let retryTimer: ReturnType<typeof setTimeout> | undefined
  let changeTimer: ReturnType<typeof setTimeout> | undefined
  /** The newest hint of each record until the timer ends. */
  const waiting = new Map<string, Hint>()

  function connect() {
    source = open(`${baseUrl}/api/changes${position && `?after=${position}`}`)
    on('hello', (data) => {
      retryMs = FIRST_RETRY_MS
      if ((data as { userId: string }).userId !== userId) {
        onOtherUser()
        return
      }
      // The first screen may have been read before the stream was there. Later, the server replays what was missed.
      onConnection(true)
      if (!wasConnected) onStart()
      wasConnected = true
    })
    on('changes', (data) => {
      for (const hint of (data as { changes: Hint[] }).changes) {
        const name = `${hint.type}/${hint.id}`
        if (hint.version > (waiting.get(name)?.version ?? 0)) waiting.set(name, hint)
      }
      changeTimer ??= setTimeout(() => {
        const hints = [...waiting.values()]
        cancelChange()
        onHints(hints)
      }, Math.random() * MERGE_MS)
    })
    on('reset', (data) => {
      cancelChange()
      onReset((data as { clear: boolean }).clear)
    })
    on('ping', () => {})
    source.addEventListener('error', () => {
      onConnection(false)
      if (source.readyState === CLOSED) void reopen()
    })
  }

  function on(type: string, handle: (data: unknown) => void) {
    source.addEventListener(type, (event: MessageEvent<string>) => {
      if (event.lastEventId) position = event.lastEventId
      handle(JSON.parse(event.data))
    })
  }

  /** The browser hides why a stream was refused, so the session tells whether another try makes sense. */
  async function reopen() {
    const signedIn = await hasSession().catch(() => true)
    if (stopped) return
    if (!signedIn) {
      cancelChange()
      return
    }
    retryTimer = setTimeout(connect, retryMs)
    retryMs = Math.min(retryMs * 2, MAX_RETRY_MS)
  }

  function cancelChange() {
    clearTimeout(changeTimer)
    changeTimer = undefined
    waiting.clear()
  }

  connect()
  return () => {
    stopped = true
    source.close()
    clearTimeout(retryTimer)
    cancelChange()
  }
}
