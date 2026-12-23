# Encrypted Browser Cache Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** After sign-in, every list, search and record that a user opened in the last 7 days shows at once from an encrypted store in the browser, while the server's answer loads.

**Architecture:** The Api derives a key per user and access, and sends it with the session. In the web app, three plain modules build on each other: `cache-crypto` (keys and encryption), `entry-db` (IndexedDB) and `page-store` (what a stored page is, limits). A fourth, `stored-pages`, connects them to the TanStack Query cache: it saves what was opened, and fills a query that has no data yet.

**Tech Stack:** .NET 10 (`HKDF`), React 19, TanStack Query 5, Web Crypto, IndexedDB, Vitest (no DOM), Playwright (mocked Api, real IndexedDB), xUnit v3, Shouldly.

**Spec:** `docs/superpowers/specs/2026-12-22-encrypted-cache-design.md`

## Before Starting

- [ ] #43 is merged. Create `feat/encrypted-cache` from `origin/main`, with the commits of `docs/encrypted-cache-design`. Run `npm ci` in `src/web`.
- [ ] `scripts/verify.sh` prints `VERIFY OK`, before any change.

## Decisions That Refine the Spec

1. **Two object stores instead of one**: `entries` holds the encrypted data, `info` the plain fields. Dropping old entries then never reads the data itself.
2. **Definitions register themselves by query name.** A stored page only knows its query key. To refresh it in the background, `optionsFor(queryKey)` finds the definition it came from.
3. **"From the store" is read off `dataUpdatedAt`.** Stored data gets the time it was read, but never later than just before this page was loaded. So no component needs a separate flag.
4. **`stored` defaults to `viewed`.** The rules list and the Activity list set `stored: true`. The Activity list is shown from the store when it is opened, but not loaded at the start: it is an infinite query, and refetching one without its observer would call it as a normal query and store the wrong shape. `latestChangesOf` and `rulesNow` stay out.
5. **The browser never keeps the text of the key.** To see whether a new session answer brings another key, it derives the key again and compares the owner tag.
6. **After a visit with other permissions**, the old entries cannot be told from another user's. They expire after 7 days. Within one page load they are deleted at once, as the spec says.

## Global Constraints

- Limits, all in `src/web/src/lib/cache-config.ts`: 7 days since last viewed; 2,000 entries; 50 MB; 1 MB per entry; saved 1 s after new data.
- `ClientCache:MasterKey`: empty means off; otherwise at least 32 UTF-8 bytes, or the app does not start.
- The key is never logged, traced, or kept in the cached session.
- AES-256-GCM with a new random 12-byte `iv` for every write, and the entry's `id` as additional data. Keys are not extractable.
- The store never delays the app or a request, and no failure of it reaches the user or the console.
- Without a key the app does exactly what it did before: every existing browser test passes unchanged.
- Modules in `src/web/src/lib` import neither React nor the DOM at load. Vitest runs without a DOM.
- No new package. Look up Web Crypto, IndexedDB and .NET APIs before use (AGENTS.md, "Docs-lookup rule").
- Web tests of the framework use the Users, Webhooks and Rules pages, never Projects. Api framework tests use the Notes fixtures, and those of `Lists/` the ones in `Fixtures/Lists`.
- Commit after each task, with the attribution trailer.

## Review Focus

1. **Someone else signs in, in another tab.** This tab's next session answer brings the other user's key. The first user's entries must survive. Test in Task 4.
2. **The server answers before the store does**, with data, or with a 403. The store must neither replace the new data nor bring back what was refused. Test in Task 4.
3. **The first request fails without an answer, and the store has the page.** The data shows with the error and its age, and not "Updating…" for ever. Test in Task 5.
4. **Two tabs save the same page.** The older data must not win. Test in Task 3.
5. **The user opened pages before the recently viewed were loaded.** Those pages stay the newest and are not pushed out. Test in Task 6.

## File Structure

| File | Responsibility |
|---|---|
| `src/AppTemplate.Api/Auth/ClientCacheOptions.cs` | The setting and its validation |
| `src/AppTemplate.Api/Auth/ClientCacheKeys.cs` | Derives a user's key |
| `src/AppTemplate.Api/Auth/AuthEndpoints.cs` | `cacheKey` in the session answer |
| `src/web/src/lib/cache-crypto.ts` | Derived keys, hashed ids, sealing and opening |
| `src/web/src/lib/entry-db.ts` | The IndexedDB database, and nothing about users or queries |
| `src/web/src/lib/page-store.ts` | Stored pages of one user: read, save, limits, cleaning up |
| `src/web/src/lib/stored-pages.ts` | Connects the store to the query cache |
| `src/web/src/api/loaded-page.ts` | `toLoadedPage` and its types, moved from `lib/paged-list.ts` |
| `src/web/src/api/queries.ts` | `stored` and `optionsFor` |
| `src/web/src/components/stored-note.tsx` | "Updating…" and the age of the data |

---

### Task 1: The key on the server

**Files:**
- Create: `src/AppTemplate.Api/Auth/ClientCacheOptions.cs`, `src/AppTemplate.Api/Auth/ClientCacheKeys.cs`
- Modify: `src/AppTemplate.Api/Auth/AuthEndpoints.cs`, `src/AppTemplate.Api/Auth/AuthSetup.cs`, `src/AppTemplate.AppHost/AppHost.cs`, `src/web/openapi.json`, `src/web/src/api/schema.d.ts` (both generated)
- Test: `tests/AppTemplate.Api.Tests/Auth/ClientCacheKeyTests.cs`

**Interfaces:**
- Produces: `ClientCacheOptions { string MasterKey }`, section `ClientCache`; `ClientCacheKeys.IsEnabled`; `string ClientCacheKeys.For(UserId user, IEnumerable<string> permissions, IReadOnlySet<AccessGroup>? groups)`, 32 bytes as Base64; `SessionResponse(string? Provider, SessionUser? User, string? CacheKey)`.

- [ ] **Step 1: Write the failing tests** in `ClientCacheKeyTests : ApiTestBase`, with `Factory.Settings["ClientCache:MasterKey"]` set before the host builds, and the options wrapped with `Options.Create` where a test needs only `ClientCacheKeys`:

| Test | Asserts |
|---|---|
| `Get_WithMasterKey_ReturnsSame32BytesEachTime` | two calls give equal `cacheKey`; `Convert.FromBase64String(key).Length.ShouldBe(32)` |
| `Get_WithoutMasterKey_ReturnsNull` | `cacheKey` is JSON null |
| `Get_Anonymous_ReturnsNull` | `cacheKey` is JSON null, with a master key set |
| `Get_AfterRoleChange_ReturnsAnotherKey` | after `Factory.SetRoles` for the caller, the key differs |
| `For_OtherUserPermissionGroupOrMasterKey_DiffersEachTime` | five keys: the base, and one with each input changed; `Distinct().Count().ShouldBe(5)` |
| `For_AllGroupsAndNoGroups_Differ` | `null` and an empty set give different keys |
| `For_SamePermissionsInOtherOrder_IsEqual` | also for groups |
| `Start_ShortMasterKey_Fails` | 31 bytes: `OptionsValidationException` naming `ClientCache:MasterKey` |

- [ ] **Step 2: Run them.** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~ClientCacheKeyTests"`. Expected: does not compile, `ClientCacheKeys` is missing.
- [ ] **Step 3: Implement** the options (validator and `ValidateOnStart` as in `PreviewOptions.cs`) and `ClientCacheKeys`:

```csharp
// Hashed first: an unambiguous text of any length becomes an info of fixed length.
var access = JsonSerializer.SerializeToUtf8Bytes(new
{
    use = "client-cache-v1",
    user = user.Value,
    permissions = permissions.Order(StringComparer.Ordinal),
    groups = groups?.Select(g => g.Value).Order(StringComparer.Ordinal),
});
return Convert.ToBase64String(HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKeyBytes, 32, salt: null, info: SHA256.HashData(access)));
```

In `GetSession`, use the same sorted permissions as `SessionUser.Permissions`. Load the groups through `RecordAccessLoader.ForAsync` only when `IsEnabled`, so an app without the store pays nothing. Register both in `AddAppAuth`. Extend the endpoint's description: "cacheKey encrypts what the web app stores in the browser; null when that is off."
- [ ] **Step 4: Add the AppHost parameter** `client-cache-master-key`, like `webhook-signing-key`, passed as `ClientCache__MasterKey`.
- [ ] **Step 5: Run the tests again.** Expected: 8 passed. Then `scripts/update-openapi.sh`, `cd src/web && npm run gen:api && npm run typecheck`. Expected: no errors; `SessionResponse` has `cacheKey: null | string`.
- [ ] **Step 6: Commit** `feat(auth): send a key for the browser's encrypted cache with the session`.

### Task 2: Encryption and the format hash

**Files:**
- Create: `src/web/src/lib/cache-crypto.ts`, `src/web/src/api/loaded-page.ts`, `src/web/src/env.d.ts`
- Modify: `src/web/src/lib/paged-list.ts`, `src/web/src/lib/paged-list.test.ts`, `src/web/vite.config.ts`, imports of what moves
- Test: `src/web/src/lib/cache-crypto.test.ts`, `src/web/src/api/loaded-page.test.ts` (the moved tests)

**Interfaces:**
- Produces:

```ts
export type Sealed = { iv: Uint8Array<ArrayBuffer>; data: ArrayBuffer }
export type Sealer = {
  /** The same for one user, access and data format. Says nothing about them. */
  owner: string
  idOf(name: string): Promise<string>
  seal(id: string, value: unknown): Promise<Sealed>
  /** Rejects when the data was changed, belongs to another id, or was sealed with another key. */
  open(id: string, sealed: Sealed): Promise<unknown>
}
export function createSealer(cacheKey: string, format: string): Promise<Sealer>
declare const __CACHE_FORMAT__: string // in env.d.ts
```

- [ ] **Step 1: Write the failing tests** in `cache-crypto.test.ts`, with two fixed 32-byte Base64 keys:
  - `opens what it sealed`: a nested object with an array, null and `ångström` comes back equal.
  - `gives the same owner and ids for the same key and format, and others otherwise`: compare same/same, other key, other format; `owner` and `idOf('a')` differ in the last two.
  - `does not open with another key, under another id, or after a change`: each of the three `rejects.toThrow()`; for the change, flip one byte of `data`.
  - `uses a new iv each time`: two seals of one value have different `iv` and `data`.
  - `shows nothing readable`: the bytes of `data` decoded as text, and the id of `'secret search'`, do not contain `secret`.
- [ ] **Step 2: Run** `npx vitest run --dir src src/lib/cache-crypto.test.ts`. Expected: FAIL, module not found.
- [ ] **Step 3: Implement.** Import the key bytes as `HKDF`, not extractable. Derive two keys with SHA-256 and an empty salt: AES-GCM 256 with info `data`, HMAC-SHA-256 with info `names`. `owner` is the HMAC of `owner:${format}`, `idOf(name)` the HMAC of `${format}:${name}`, both as Base64. The value is JSON in UTF-8.
- [ ] **Step 4: Move** `LoadedPage`, `PageAnswer`, `notNarrowing` and `toLoadedPage` with their tests to `api/loaded-page.ts`. No behaviour changes.
- [ ] **Step 5: Define `__CACHE_FORMAT__`** in `vite.config.ts`: the SHA-256, in hex, over the paths and contents of `openapi.json` and every file in `src/api/` except `*.test.ts`, sorted by path. Write the reason beside it: data that was stored by other code may not fit.
- [ ] **Step 6: Run** `npm run test && npm run typecheck && npm run lint && npm run build`. Expected: all pass. Log the hash once by hand: it changes after an edit in `src/api/`, and not after one in `src/pages/`.
- [ ] **Step 7: Commit** twice: `refactor(web): keep the shape of a loaded page with the queries`, and `feat(web): encrypt data for storage in the browser`.

### Task 3: The store

**Files:**
- Create: `src/web/src/lib/entry-db.ts`, `src/web/src/lib/page-store.ts`
- Modify: `src/web/src/lib/cache-config.ts`
- Test: `src/web/src/lib/page-store.test.ts`, with an in-memory `EntryDb` in `src/web/src/lib/memory-entry-db.ts`

**Interfaces:**
- Consumes: `Sealer`, `Sealed`.
- Produces:

```ts
// entry-db.ts
export type EntryInfo = { id: string; owner: string; viewedAt: number; updatedAt: number; size: number }
export type EntryDb = {
  get(id: string): Promise<Sealed | undefined>
  /** Everything known about the entries, without their data. */
  infos(): Promise<EntryInfo[]>
  /** In one transaction: does nothing when an entry with a later `updatedAt` is there. Keeps the later `viewedAt`. */
  put(info: EntryInfo, sealed: Sealed): Promise<void>
  /** Does nothing when there is no such entry. */
  touch(id: string, viewedAt: number): Promise<void>
  remove(ids: string[]): Promise<void>
}
/** Null when this browser has none, or refuses to open it. */
export function openEntryDb(): Promise<EntryDb | null>

// page-store.ts
export type StoredPage = { queryKey: QueryKey; data: unknown; updatedAt: number }
export type PageStore = {
  owner: string
  read(hash: string): Promise<StoredPage | undefined>
  /** Saves new data, and counts as a view unless told otherwise. */
  save(hash: string, page: StoredPage, viewedAt: number): Promise<void>
  touch(hash: string, viewedAt: number): Promise<void>
  forget(hash: string): Promise<void>
  /** The pages viewed last, newest first. */
  recent(most: { records: number; lists: number }): Promise<StoredPage[]>
  /** Deletes all entries of this owner. */
  clear(): Promise<void>
}
export function createPageStore(db: EntryDb, sealer: Sealer): PageStore
/** Deletes what is too old or too much, of every owner. Needs no key. */
export function tidy(db: EntryDb, now: number): Promise<void>
```

- Constants in `cache-config.ts`: `STORE_MS` (7 days), `STORE_ENTRIES` 2000, `STORE_BYTES` 50 MB, `STORE_ENTRY_BYTES` 1 MB, `SAVE_AFTER_MS` 1000.

- [ ] **Step 1: Write the failing tests** for `page-store`:
  - `reads what it saved`; `finds nothing with another key or format`, and `clear` of one owner leaves the other's entries.
  - `keeps the newer of two`: save `updatedAt` 2, then 1; reading gives the data of 2. (Review Focus 4)
  - `a later view does not change the data`, and `touch` of an unknown page adds nothing.
  - `does not store a page over 1 MB`, and removes the older entry of that page, which would otherwise stay.
  - `deletes an entry that cannot be opened`: change its bytes in the db; `read` gives undefined and `infos()` is empty.
  - `recent gives the newest first, up to 20 records and 5 lists`: with 30 records and 10 lists mixed, by `queryKey[1] === 'item'`. It opens at most 60 entries.
  - `tidy` drops what was viewed 7 days and 1 ms ago and keeps 7 days exactly; keeps the 2,000 viewed last of 2,003; drops the oldest until 50 MB are left; does this across two owners.
  - `makes room when the disk is full`: a `put` that rejects once with a `DOMException` named `QuotaExceededError` leads to the oldest quarter being dropped and one more try. When that fails too, later saves do nothing.
- [ ] **Step 2: Run** `npx vitest run --dir src src/lib/page-store.test.ts`. Expected: FAIL, module not found.
- [ ] **Step 3: Implement** `page-store.ts` and `memory-entry-db.ts`. What is sealed is `{ queryKey, data, updatedAt }`, and `size` is the length of the encrypted data. `read` and `recent` never reject.
- [ ] **Step 4: Implement `entry-db.ts`**: database `app-cache`, version 1, stores `entries` and `info`, both with key `id`. It is null without `indexedDB` or `crypto.subtle`, and when opening fails or is blocked. When another tab asks for a newer version (`versionchange`), close. It is tested in the browser from Task 4 on.
- [ ] **Step 5: Run** the unit tests, types and lint. Expected: all pass.
- [ ] **Step 6: Commit** `feat(web): keep encrypted pages in IndexedDB, within limits`.

### Task 4: Save and show pages

**Files:**
- Create: `src/web/src/lib/stored-pages.ts`
- Modify: `src/web/src/api/queries.ts`, `src/web/src/api/session.ts`, `src/web/src/lib/cache-context.ts`, `src/web/src/components/cache-provider.tsx`, `src/web/src/components/live-updates.tsx`, `src/web/e2e/fixtures.ts`
- Test: `src/web/src/lib/stored-pages.test.ts`, `src/web/src/api/queries.test.ts`, `src/web/e2e/stored-pages.spec.ts`

**Interfaces:**
- Consumes: everything from Tasks 2 and 3.
- Produces:

```ts
// queries.ts
type CacheMeta = { …; /** Kept on this computer, encrypted. Defaults to `viewed`. False for data too sensitive for that. */ stored?: boolean }
export function isStored(meta: CacheMeta | undefined): boolean
/** The query that has this key, from its definition. Undefined for a key no definition makes. */
export function optionsFor(queryKey: QueryKey): AnyQuery | undefined

// session.ts: `cacheKey` never leaves this module except through the listener.
export type Session = Omit<components['schemas']['SessionResponse'], 'cacheKey'>
export function onCacheKey(listener: (userId: string, cacheKey: string | null) => void): void

// stored-pages.ts
/** Just before this page was loaded. Data from the store is never marked newer than this. */
export const LOADED_AT: number
export const isFromStore: (dataUpdatedAt: number) => boolean // 0 < dataUpdatedAt < LOADED_AT
export type StoredPages = {
  setKey(userId: string, cacheKey: string | null): Promise<void>
  /** Deletes what this user has stored, and goes on. */
  clear(): Promise<void>
  /** Saves at once what still waits. */
  flush(): Promise<void>
  stop(): void
}
export function connectStoredPages(client: QueryClient, openDb: () => Promise<EntryDb | null>, format: string): StoredPages

// cache-context.ts
export type Cache = { freshness: Freshness; prefetcher: Prefetcher; storedPages: StoredPages }

// fixtures.ts: MockApi
/** Turns the store on, as a server with a master key does. A different text is a different key. */
cacheKey(text: string | null): void
```

- [ ] **Step 1: Write the failing unit tests** in `stored-pages.test.ts`, with a real `QueryClient`, `QueryObserver` and the in-memory db. A "new page" is a new client and connection on the same db.
  - `shows an opened page on the next visit, as stale, and asks the server`: data is there before the held-back answer, `isInvalidated` is true, `isFromStore(dataUpdatedAt)` is true; then the answer replaces it.
  - `does not replace an answer that came first`; `does not bring back what was refused first` (403). (Review Focus 2)
  - `fills in after a request that got no answer, and keeps the error`: status stays `error`, data is there.
  - `saves only what was opened`: a prefetched query, a preview, a history and one with `stored: false` leave no entry. A prefetched one that is opened afterwards does.
  - `saves new data once per second, and at once on flush`.
  - `forgets a refused page`: after a 404 to a refetch the entry is gone, also when a save was waiting.
  - `a new key for the same user deletes the old entries`; `the key of another user leaves them` (Review Focus 1); `null leaves them, and stores nothing from then on`; `the same key again does nothing`.
  - `an answer from the store that comes after the key changed is ignored`.
  - `works without a database`: `openDb` gives null, or rejects.
- [ ] **Step 2: Write the failing tests** in `queries.test.ts`: `optionsFor` of a user list's, a webhook list's and a record's key has the same `queryKey` and `meta` as the definition, and a `queryFn`; an unknown name and `['session']` give undefined. `isStored`: `viewed` alone true, `stored: false` false, `ruleList` true, `historyOf` false.
- [ ] **Step 3: Run both.** Expected: FAIL.
- [ ] **Step 4: Implement the definitions.** `definePagedList`, `defineList`, `defineRecord` and `ruleList` add themselves to a map by query name when they are defined. A key holds the name at `[2]` for a list, `[3]` for a record and `[1]` for app data. `activityList` gets `stored: true` but does not register (Decision 4).
- [ ] **Step 5: Implement `stored-pages.ts`** on `client.getQueryCache().subscribe`:
  - `observerAdded` on a stored query: without data, read the entry; with data, count a view, and save it when it did not come from the store.
  - `updated` with action `success` and not `manual`, for a query opened during this visit: save after `SAVE_AFTER_MS`.
  - `updated` with action `error` that is refused: forget it.
  - Putting an entry into a query that has no data yet:

```ts
const updatedAt = Math.min(page.updatedAt, LOADED_AT - 1)
if (query.state.status === 'pending') {
  // Not setState alone: a cancelled request goes back to what setData leaves, and that must include the data.
  query.setData(page.data, { updatedAt, manual: true })
  query.setState({ isInvalidated: true })
} else if (!isRefused(problemOf(query.state.error))) {
  query.setState({ data: page.data, dataUpdatedAt: updatedAt, isInvalidated: true })
}
```

  - Work on the store runs one after the other and starts with the open store as a promise, so a page that opens before the key is ready still gets its entry. Each piece checks that its store is still the current one.
- [ ] **Step 6: Connect it.** `fetchSession` takes `cacheKey` out of the answer and passes it to the listener with the user's id; it does nothing for a null user, so signing out keeps the entries. `cache-provider.tsx` creates the connection with `openEntryDb` and `__CACHE_FORMAT__`. `live-updates.tsx`: a reset with `clear` also calls `storedPages.clear()`; the page becoming hidden calls `flush()`.
- [ ] **Step 7: Write the browser tests** in `e2e/stored-pages.spec.ts` on `/admin/users`, with `api.cacheKey('one')` unless stated. `fixtures.ts` answers the session with a 32-byte key made from the text.
  - `shows the page from last time while the request is held back, then the new one`: open, wait for the save, change the answer with `delayMs: 2000`, reload; the old name is visible within 1 s and the new one after.
  - `shows an earlier search at once`: the same for `?search=bob`.
  - `another key shows nothing of it`; `signing out and in again keeps it`.
  - `a refused page leaves the screen and the store`: 403 on the second visit; on the third, with a held-back answer, nothing old shows.
  - `stores nothing readable`: read both object stores with `page.evaluate`; no value contains `bob` as text.
  - `works without a key` and `works when IndexedDB cannot be opened` (replace `indexedDB.open` in an init script): the page loads, no error in the console.
- [ ] **Step 8: Run** `npm run test && npm run typecheck && npm run lint`, then `npx playwright test e2e/stored-pages.spec.ts`. Expected: all pass. Then the whole browser suite once, unchanged except for the new file.
- [ ] **Step 9: Commit** `feat(web): show pages from the last visit at once`.

### Task 5: "Updating…"

**Files:**
- Create: `src/web/src/components/stored-note.tsx`
- Modify: `src/web/src/components/query-view.tsx`, `src/web/src/hooks/use-paged-list.ts`, `src/web/src/pages/activity-page.tsx` if it does not use `QueryView`
- Test: `src/web/e2e/stored-pages.spec.ts`

**Interfaces:**
- Consumes: `isFromStore`, `RelativeTime` (`{ iso: string }`).
- Produces: `StoredNote({ updatedAt, failed }: { updatedAt: number; failed: boolean })`. The `query` prop of `QueryView` also needs `dataUpdatedAt`.

- [ ] **Step 1: Write the failing browser tests:**
  - `says "Updating…" until the answer is there`: visible with the old data, gone with the new. A normal refetch after `api.change` never shows it.
  - `keeps the data when there is no answer, with the error and its age`: `failQuery('list_users', 0)` on the second visit shows the old rows, "Could not reach the server", "From less than a minute ago" in the words `RelativeTime` uses, and no "Updating…". "Try again" with a working answer removes both. (Review Focus 3)
  - `is accessible`: `expectAccessible` with the note on screen, in both themes.
  - `does not highlight rows that changed since the last visit`: no row is marked after the answer.
  - `does not leave a page of the list on old numbers`: second visit to `?page=3` with a stored total that has only 2 pages, and a server total with 3: the address keeps `page=3`.
- [ ] **Step 2: Run them.** Expected: the first three FAIL. The last two should pass already, because `useRowMarks` and `usePagedList` wait for a finished request; if one fails, fix it here.
- [ ] **Step 3: Implement.** `QueryView` renders the note above the data when `isFromStore(dataUpdatedAt)`: a small spinner with "Updating…", or "From" and the age when the query has an error. Its existing `role="status"` region announces "Updating". Keep the note's height reserved from the moment stored data shows, and let it fade out, so rows do not jump when it goes.
- [ ] **Step 4: Run** the file again, then `e2e/lists.spec.ts`, `e2e/states.spec.ts` and `e2e/motion.spec.ts`. Expected: all pass.
- [ ] **Step 5: Commit** `feat(web): say when a page shows data from the last visit`.

### Task 6: The recently viewed at the start, and cleaning up

**Files:**
- Modify: `src/web/src/lib/recent.ts`, `src/web/src/lib/stored-pages.ts`, `src/web/src/components/live-updates.tsx`
- Test: `src/web/src/lib/recent.test.ts`, `src/web/src/lib/stored-pages.test.ts`, `src/web/e2e/stored-pages.spec.ts`

**Interfaces:**
- Changes: `keepRecentFresh(…)` returns `{ add(queries: Query[]): void; stop(): void }`. `add` takes queries from an earlier visit, newest first.
- Produces: `StoredPages.warmUp(): Promise<Query[]>`: loads the recent pages into the cache, returns them newest first, then runs `tidy`.

- [ ] **Step 1: Write the failing unit tests:**
  - `recent`: `add` refetches what it is given, two at a time, the newest first, and only while the page is visible.
  - `recent`: with 3 records opened in this visit, `add` of 20 keeps those 3 and the 17 newest of the others; one that is in both counts once, as opened now. (Review Focus 5)
  - `stored-pages`: `warmUp` builds queries that have the definition's `queryFn` and `meta`; skips a key without a definition, and a query that has data or is loading; runs `tidy` also without a key.
- [ ] **Step 2: Run them.** Expected: FAIL.
- [ ] **Step 3: Implement.** Build a query with `client.getQueryCache().build(client, client.defaultQueryOptions(optionsFor(key)))` and fill it as in Task 4. In `live-updates.tsx`, call `warmUp` in the same idle moment as the menu's lists, and pass the result to `add`.
- [ ] **Step 4: Write the browser test** `loads what was viewed last, so it opens at once`: visit `/admin/users` and `/admin/webhooks`, reload on `/rules`, wait until `list_users` was asked for again, then open the users page: it shows with no "Updating…" and without another request.
- [ ] **Step 5: Run** the unit tests and `e2e/stored-pages.spec.ts`. Expected: all pass.
- [ ] **Step 6: Commit** `feat(web): load the recently viewed pages after sign-in`.

### Task 7: Documentation and the final check

**Files:**
- Modify: `AGENTS.md`, `.claude/skills/frontend-feature/SKILL.md`, `docs/superpowers/specs/2026-12-22-encrypted-cache-design.md`, `docs/superpowers/specs/2026-12-21-client-cache-design.md`, `docs/superpowers/specs/2026-12-18-live-updates-design.md`

- [ ] **Step 1: AGENTS.md, "Client cache":** what is stored and for how long, "Updating…", `stored: false`, that code which shapes stored data lives in `src/web/src/api/`, and that a definition must be made at module level to be found again. Correct "a reload starts empty".
- [ ] **Step 2: AGENTS.md, "Security":** `ClientCache:MasterKey` (at least 32 bytes, the same on every instance, off without it, changing it clears every browser), what it protects against and what not, and that it needs HTTPS.
- [ ] **Step 3: The skill:** one paragraph on `stored`. The older specs: point to this design. This spec: status "approved and built", two object stores, and Decision 6.
- [ ] **Step 4: Try it in the running app.** Start the AppHost and sign in. Open a project and a search, close the tab, and open the address again: both show at once with "Updating…". Sign in as someone else on the same host name: nothing of the first user shows. Stop the AppHost.
- [ ] **Step 5: `scripts/verify.sh`.** Expected: `VERIFY OK`.
- [ ] **Step 6: Commit** `docs: describe the encrypted browser cache`.
