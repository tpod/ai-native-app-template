# Encrypted browser cache: design

Date: 2026-12-22. Status: approved and built.

This is phase 3 of `2026-12-18-live-updates-design.md`. It builds on phase 2, `2026-12-21-client-cache-design.md`, which keeps what was read in memory. It replaces the phase 3 text in both documents.

Items marked **(user)** were decided by the user. Items marked **(my call)** were settled by the author and are open to correction. **(changed)** marks what differs from the earlier phase 3 text.

## Intent

Someone who comes back the next morning sees the page they open at once, with the data from when they last saw it, while the new data loads **(user)**. The same goes for every search result and detail page they opened in the last week **(user)**.

Phase 2 loses everything on a reload, in a new tab and overnight. This phase only changes that first moment. Once data is in memory, phase 2 works as before.

## Goals

- After sign-in, a page opened in the last 7 days shows its stored content without a skeleton.
- Stored content is replaced by the server's answer as soon as that is there, and is recognisable until then.
- What is on disk can only be read by the user it belongs to, after signing in **(user)**.
- A new aggregate gets this without extra code.
- When the store does not work, the app behaves exactly as in phase 2.

## Non-goals

- Working without a connection **(user)**. The key comes from the server.
- Going to the last viewed page. The plain address still opens the projects list **(user)**. A link, a bookmark or an open tab leads back to its own page, as today.
- Longer sessions. Sign-in stays as it is (see "The morning after").
- Storing previews, the session, forms, or anything a user typed and did not send.

## Anti-goals

- **Old data that looks current.** Stored data is always read again when it is opened, and says "Updating…" until then.
- **A slower start.** The store never delays the app or a request. Both run at the same time, and the first answer shows.
- **A store that breaks the app.** A full disk, a private window or an unreadable entry costs speed and nothing else.
- **Readable business data on disk**, including what somebody searched for.

## Approaches considered

**A. One encrypted entry per page, read when it is opened.** Chosen **(user)**. A week of pages does not slow the start, saving one does not rewrite the others, and old ones are easy to drop. Cost: the most code of our own, and a short read for each page that is not in memory yet.

**B. One encrypted snapshot of everything, loaded at the start.** The least code. The start gets slower with use, each save rewrites everything, and two tabs overwrite each other's snapshot. It suits only a much smaller limit.

**Ruled out.** TanStack's per-query persister is experimental and expires by fetch time instead of last view. A service worker is stopped when idle and would lose a key that must stay in memory.

## The morning after

1. The browser opens a page. The session has ended, so it leads to sign-in and back, as today.
2. The session answer holds the user and the cache key.
3. The page starts its request and looks in the store at the same time. The stored content shows first, with "Updating…".
4. The server's answer replaces it, and the note goes away.
5. In the background, the 20 records and 5 lists viewed last are loaded into memory and then refreshed.

A session ends after 8 hours without use. The cookie is also a browser-session cookie, so closing the whole browser can end it earlier. "At once" therefore starts after sign-in.

## The key

- A new setting `ClientCache:MasterKey`, at least 32 bytes, is the server's secret. The AppHost generates one, as for previews and webhooks. **Without it the store is off** and nothing else changes. **(my call)**
- The key of a user is derived with HKDF-SHA256 from the master key, the user id and a fingerprint of what the user may see: the sorted effective permissions and the sorted access groups, or "all groups" for an administrator. Nothing is stored on the server.
- Changed permissions or groups give another key, so the old entries can no longer be read. The fingerprint uses permissions and not roles, because a release can change what a role allows.
- `GET /api/auth/session` returns it as `cacheKey`, null when the store is off or nobody is signed in. That answer is already `no-store`. The key must never be logged or traced.
- The browser imports it as a key that scripts cannot export, and does not keep the original text in the cached session. **(my call)**
- When a later session answer has another key, or the change stream sends `reset` with `clear: true`, this user's stored entries are deleted. The store then goes on with the current key.
- Every instance needs the same master key. Changing it makes all stored entries unreadable, which is a way to clear every browser at once.

## What is stored

- Lists and records that the user **opened**: every query whose definition is marked `viewed`, and also the business rules page, because it can be the last page somebody saw. The Activity page of #43 is included if that is merged first.
- **Not** what was only loaded ahead. **(changed)** The earlier text stored those and dropped them first. Leaving them out is simpler and keeps data off the disk that nobody looked at.
- **Not** the history panel, webhook deliveries, or the reasons why an action is blocked. Those load as today.
- A definition can say `stored: false`, for data too sensitive for a disk. **(my call)**

An entry is written shortly after new data arrives, and what is still waiting is written when the page is hidden. Several tabs can share the store: older data never replaces newer data.

## How it is stored

One IndexedDB database per host name. As built, it has two object stores, `entries` with `iv` and `data` and `info` with the rest, so that cleaning up does not read the data. Together they hold per entry:

| Field | Holds |
|---|---|
| `id` | A keyed hash (HMAC) of the query's key, so a search text is not readable |
| `owner` | A keyed hash that groups the entries of one user, key and data format |
| `viewedAt`, `updatedAt`, `size` | For dropping old entries, and so that a newer entry wins |
| `iv`, `data` | AES-256-GCM of the query's key and its data, with a new random `iv` for each write |

The encryption and the hash use separate keys, both derived from `cacheKey`. The entry's `id` is part of what AES-GCM checks, so entries cannot be swapped unnoticed.

**After a release** the stored data may no longer fit the code. `owner` therefore includes a hash of `openapi.json` and `src/web/src/api/`, computed by the build. When either changes, old entries are no longer found. Any other release keeps them. Code that shapes stored data must live in that folder, so `toLoadedPage` moves there. **(my call)**

**Limits**, in `cache-config.ts` **(my call, except the first)**:

| Limit | Value |
|---|---|
| Time since last viewed | 7 days **(user)** |
| Entries in one browser, all users | 2,000 |
| Total size | 50 MB |
| One entry | 1 MB; a larger one is not stored |

Whatever was viewed longest ago goes first. An entry past its 7 days is never shown. Cleaning up runs shortly after the page is loaded, also without the change stream, and again after every 20 saves. It needs no key, so it also removes the entries of users who never return.

## Showing stored data

- Opening a page never waits for the store. The entry is put into the query only if the server has not answered yet.
- Stored data counts as stale, however young it is, because nobody knows what changed while the page was closed. So it is always read again, and phase 2 will not treat it as fresh.
- **No replay of missed changes.** **(changed)** The earlier text replayed them. Since everything is read again when it is opened, the stream simply starts at the present.
- `<QueryView>` waits 300 ms before it shows a skeleton, so a page from the store normally shows none.
- **The note.** While stored data is on screen, a small "Updating…" shows above it. Normal refetches stay silent, as today. Data is from the store when it was read before the page was loaded.
- **When the request fails**, the stored data stays, with the usual error and "Try again" above it, and the time the data is from.
- **When it is refused** (403 or 404), the data goes from the screen, from memory and from the store.
- Rows are not highlighted when the server's answer replaces stored rows. After a night that would be most of them.
- An old total never moves the user to another page of a list. That already waits for a current answer.
- **Actions stay available.** The preview compares with the server's present state, so nothing is changed on the basis of old data without the user seeing it.

After the first page has its data, the 20 records and 5 lists viewed last are read from the store into memory. They then refresh through the recently viewed mechanism of phase 2: two requests at a time and only while the page is visible.

## Signing out and shared computers

Entries survive signing out **(user)**. Another user of the same browser gets another key and sees none of them.

**Someone else signs in in another tab.** The tabs share one cookie, so the first tab's requests are answered for the new user before it knows. Each answer names its user in the header `X-User-Id`; when that is not the page's own user, the page drops the answer and loads again.

| Protected against | Not protected against |
|---|---|
| Someone who copies the disk or the browser profile, without a valid session | Someone who also has a session cookie that is still valid: they can ask the server for the key |
| Another user who signs in to the same browser | Malicious script in a signed-in page: it can read what the page can |
| A user who lost permissions, a group or their account | Someone who learns the master key and has the disk |

**Visible without the key:** how many entries there are, their size, and when they were viewed.

**One case to know about.** When a single record is moved out of a user's reach while they are away, and their own groups stay the same, their key stays the same. Opening that page shows what they saw last time, until the server refuses it a moment later. They never see anything newer than what they had already seen.

**Entries that stay a while.** When permissions or groups changed while nobody was at the page, the next visit has another key, and the old entries cannot be told from another user's. They can no longer be read, and are deleted after 7 days. A change during a visit deletes them at once.

## When the store is not there

Encryption in the browser needs HTTPS or localhost. The store is off when there is no key, no secure connection, no IndexedDB, or after an error in opening it. An entry that cannot be decrypted or read is deleted and counts as missing. When the disk is full, the entries viewed longest ago go; if that does not help, nothing more is stored until the next load.

## Changes

**Api:** the setting and its validation, the key derivation, `cacheKey` in `SessionResponse`, the AppHost parameter, `openapi.json` and the generated client.

**Web:** a store module (IndexedDB), an encryption module, a module that connects both to the query cache, `stored` in the query definitions, the note, and the build's format hash. No new packages.

**Docs:** `AGENTS.md` ("Client cache", "Security", settings) and `skill:frontend-feature`.

## Testing

- **Api:** the same user gets the same key; another user, permission, group or master key gives another one; no key without the setting or without a user; the setting refuses a short key.
- **Unit, with a store in memory:** what is stored and what is not, limits and order of dropping, newer wins over older, another key or format finds nothing, changed or swapped entries are refused, search text is not readable.
- **Browser, with the real IndexedDB:** a reload shows the stored page with "Updating…" while the request is held back, then the new data; a failed and a refused request; a second user sees nothing; a changed key clears the store; sign-out keeps it; the app works without a store; the note is accessible in both themes.

## Order of work

1. The key on the server.
2. The store and the encryption, on their own.
3. Writing entries, limits and cleaning up.
4. Reading an entry when a page opens, and the note.
5. Loading the recently viewed at the start.
6. Documentation.

Start after #43 is merged, because it changes the same query definitions and list components.

## Left to the builder

Names of modules and functions, how writes are grouped, the exact wording and place of the note and of the data's age, and how the build passes on the format hash.
