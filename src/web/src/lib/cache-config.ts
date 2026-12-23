/** How long the browser keeps what it has read, and how much it reads ahead. The only place with these numbers. */

const SECOND = 1000
const MINUTE = 60 * SECOND
const DAY = 24 * 60 * MINUTE
const MB = 1024 * 1024

/** Data is fresh this long while the page follows the change stream, and is read again after it while on screen. A limit in case a hint was missed. */
export const FRESH_MS = 10 * MINUTE
/** A lost connection counts as lost after this long. Reconnecting is quicker as a rule, and replays what was missed. */
export const DISCONNECTED_MS = 10 * SECOND
/** Data nobody looks at is dropped after this long. */
export const DROP_MS = 4 * 60 * MINUTE

/** The records and the lists opened last that are kept up to date in the background. */
export const RECENT_RECORDS = 20
export const RECENT_LISTS = 5
/** Something off screen is loaded again at most once in this time. */
export const REFETCH_EVERY_MS = 5 * SECOND

/** The mouse rests on a row this long before its record is loaded. */
export const HOVER_MS = 80
/** A list with at most this many rows always loads their records. */
export const SMALL_LIST = 5
/** Requests that nobody asked for yet, at the same time. */
export const PREFETCH_AT_ONCE = 2
/** The most records in one batch request. */
export const BATCH_SIZE = 100

/** What was viewed is stored, encrypted, for this long after the last view. */
export const STORE_MS = 7 * DAY
/** The most that is stored, of all users of this browser together. What was viewed longest ago goes first. */
export const STORE_ENTRIES = 2000
export const STORE_BYTES = 50 * MB
/** The limits above are applied when the app loads and again after this many saves, so a page that stays open cannot exceed them by more. */
export const STORE_TIDY_AFTER = 20
/** A larger answer is not stored. */
export const STORE_ENTRY_BYTES = MB
/** New data is stored this long after it came, so that a burst of changes writes once. */
export const SAVE_AFTER_MS = SECOND
/** Whether a stored page is a list or a record shows only after opening it. At most this many are opened to find the ones viewed last. */
export const STORE_LOOKED_AT = 60

/** Moving to another page reads the session when no request has extended it for this long. */
export const SESSION_REFRESH_MS = 5 * MINUTE
