/** The columns someone hid in a table, kept in this browser. Settings that cannot be read show every column. */

const key = (table: string) => `columns:${table}`

/** Only ids in `hideable` count, so a column that was renamed or removed comes back. */
export function readHidden(table: string, hideable: string[]): string[] {
  try {
    const stored: unknown = JSON.parse(localStorage.getItem(key(table)) ?? '[]')
    return Array.isArray(stored) ? hideable.filter((id) => stored.includes(id)) : []
  } catch {
    // Unreadable, or storage is switched off.
    return []
  }
}

export function writeHidden(table: string, hidden: string[]) {
  try {
    localStorage.setItem(key(table), JSON.stringify(hidden))
  } catch {
    // Storage is full or switched off: the choice lasts until the page is left.
  }
}
