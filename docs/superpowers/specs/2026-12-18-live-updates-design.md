# Live updates and client cache: design

Date: 2026-12-18. Status: approved. Phase 1 is implemented; phase 2 is not.

Items marked **(user)** were decided by the user on 2026-12-18. Items marked **(my call)** were settled by the author and are open to correction.

## Intent

1. A change made by any user or agent reaches everyone using the system at the same time **(user)**.
2. The UI and navigation feel near instant, because most of what a user opens is already in a local cache **(user)**.

## Order of work

| Step | Content | Scope of this document |
|---|---|---|
| Before | Auth foundation: `2026-12-18-auth-foundation-design.md`, on the branch `t3/compare-auth-options` | Must be merged first **(user)** |
| Phase 1 | Live updates: access groups, change feed from `History`, SSE, subscriptions by type | Full design |
| Phase 2 | In-memory cache: query keys, pagination, batch prefetch | Full design |
| Phase 3 | Encrypted IndexedDB cache with eviction and catch-up | Direction only (see "Later") |

Auth and this design change the same files (`ActionPipeline`, `HistoryEntry`, migrations, `actions.ts`, `PreviewConfirmDialog`), so they are built one after the other.

## What auth provides, and this design uses

- The cookie session, which `EventSource` sends by itself. It cannot send an `Authorization` header.
- `CurrentUser` and `CallerAuthorization.LoadAsync`, for who is calling and what they may do.
- `[ReadPermission]` on every aggregate root, for which types a user may follow.
- `History.UserId`. This design does not add it again.
- Role changes as actions, so `user.role_granted` and `user.role_revoked` appear in `History` like any other change.

Auth uses the word "scope" for `app.read` and `app.write`. Per-record access is therefore called an **access group** here.

## Goals

- Work correctly with several API instances, without a new infrastructure service **(user)**.
- Miss no committed change while a browser is connected or after it reconnects.
- Serve a cached screen without waiting for the network, and refetch only what changed.
- Support access per type and per record from the start **(user)**.
- Let a developer use several users at once in one browser, each with its own session and cache **(user)**.

## Non-goals

- Offline editing. Every write still needs preview, confirm and execute on the server.
- Searching or joining across all records in the browser. That is the point to adopt PowerSync or Electric instead.
- Presence, live cursors or co-editing.
- ~~Sharing one record with one user. A record has exactly one access group.~~ Changed on 2026-12-20 **(user)**: a record holds a set of access groups, and a user in any of them may see it. This allows sharing with other teams, and with single people through a personal group per user. See "Access groups".
- Managing who belongs to which group. An app built from the template adds that with its first grouped aggregate.

## Anti-goals

- **A skipped change.** A duplicate hint costs one refetch; a missing one leaves wrong data on screen with no expiry.
- **Business data in the stream.** Hints carry identity only. Data always comes from queries, where access is checked.
- **A second write path.** The feed only reads. `ActionPipeline` remains the only code that saves business state.
- **Two answers to "may this user see this record?"** The stream, the pipeline, queries and `get_history` share one rule.
- **A tab that never signs out.** Background traffic must not keep a session alive.

## Approaches considered

**A. Own change feed over `History`, SSE and TanStack Query.** Chosen. `History` is already an ordered log written in the same transaction as each change. No new service, and it fits preview, confirm and execute. Cost: we own the feed and cache code.

**B. ElectricSQL with TanStack DB.** Reads Postgres through logical replication into client collections. Cost: another service, the client sees tables instead of DTOs, and Electric Cloud is shutting down after the Databricks acquisition. Not chosen; the user asked to explore A.

**C. PowerSync.** A SQLite copy in the browser with offline support. Cost: the heaviest infrastructure, and its queued local writes conflict with preview and confirm. Not chosen.

Choices within A:

- **Transport: SSE, not SignalR.** Traffic goes one way, .NET 10 has `TypedResults.ServerSentEvents`, browsers resume with `Last-Event-ID`, and no sticky sessions are needed. SignalR is the upgrade if two-way features arrive.
- **Distribution: each instance polls `History`.** An outbox publisher does not work here, because the outbox hands each event to one instance. Redis adds a service and drops messages while it is down. `LISTEN/NOTIFY` can later wake the poll early without changing anything else.

## Phase 1: live updates

### Access groups

An access group says which users may see a record, for example `team:42`.

- `AccessGroup` is a value object in `src/AppTemplate.Domain/Common`, implementing `IValueObject<AccessGroup, string>`. Format: `^[a-z_]+:[A-Za-z0-9-]+$`, at most 100 characters.
- An aggregate with per-record access implements `IAccessGrouped { IReadOnlyList<AccessGroup> AccessGroups { get; } }`, a required primitive collection: a `varchar(100)[]` array on Postgres, JSON text on SQLite. The aggregate sets it in its factory and replaces it in the domain methods that move, share or unshare the record. A user in any of the groups may see the record; a record with none is for administrators and the system. (2026-12-20; it was one `AccessGroup` column before.)
- Any other aggregate has access per type only. `Project`, `WebhookSubscription` and `User` stay that way. The Notes fixture gets a grouped aggregate for the framework tests.

`IAccessGroups` answers which groups a user belongs to, and names the aggregate types whose changes can alter that answer, such as a future `Team`. The shipped implementation returns no groups, so a grouped record stays hidden until the app says who may see it. Administrators and the system caller see every group. **(my call)**

`RecordAccess` is the one shared rule: the type's `[ReadPermission]` must be granted, and the record must be ungrouped or in one of the user's groups.

| Where | How the rule applies |
|---|---|
| Queries | `VisibleTo(ctx)` filters an `IQueryable` of a grouped aggregate |
| Mutations | After `Load`, the pipeline checks every loaded grouped root and returns `auth.record_forbidden` (403). It checks the group the record had before the change **(my call)** |
| `get_history` | Checks the group on the record's newest `History` row, which also works for deleted records |
| Stream | Filters hints |

### History columns

One migration, for both providers, adds two nullable columns:

| Column | Meaning |
|---|---|
| `AccessGroups` | The root's groups after the execute, sorted and space-separated (empty for none); null when the root is not grouped |
| `PreviousAccessGroups` | The root's groups before the execute, only when the execute changed them |

The pipeline reads both from the EF entry (`CurrentValue` and `OriginalValue`) before saving. A hint goes to users in either group, so users who just lost a moved record are told to drop it. `get_history` does not return these columns.

### Change feed

New code lives in `src/AppTemplate.Api/Actions/LiveUpdates/`, with the `History` query in a `ChangeFeedStore` in `src/AppTemplate.Api/Data/`.

`ChangeFeedWorker` is a `BackgroundService`. Every instance runs one, and each tick does this:

1. Read `Id`, `AggregateType`, `AggregateId`, `AggregateVersion`, `AccessGroups` and `PreviousAccessGroups` for rows with `Id > safeId`, ordered by `Id`.
2. Drop rows whose id was already seen, and hand the new ones to `ChangeHub`.
3. Advance `safeId` to the largest id such that it and every smaller id seen so far were first seen at least `LateCommitWindow` ago. Forget seen ids at or below it.

**Why the window exists:** Postgres assigns identity values before commit, so row 11 can become visible before row 10. Reading only past the largest id seen would lose row 10. An execute commits in one `SaveChanges`, so the gap is normally milliseconds. A transaction that commits after the window can still be missed; this is the accepted limit.

**Startup:** load the last 1,000 ids, mark them seen, and set `safeId` just below them, so a row that commits late during startup is still found.

**Failure:** log, wait one interval and continue from the same `safeId`.

Settings, in a `LiveUpdates` section: `WorkerEnabled` (true), `PollInterval` (500 ms), `LateCommitWindow` (5 s), `MaxReplayRows` (5,000), `MaxStreamLifetime` (15 min), `HeartbeatInterval` (20 s). **(my call)**

### Stream endpoint

`GET /api/changes?types=Project,User&after=48211`

This is framework code, like `/mcp`, mapped by `MapLiveUpdates()` with `RequireAuthorization()`. It also needs the `app.read` scope. It is excluded from OpenAPI and is not an action. An unknown type returns `validation.failed` with the known types. Types the user may not read are left out silently.

| SSE event | Data | Client response |
|---|---|---|
| `hello` | `{ "userId": "…" }` | The stream is live; see "First connection" and "Session changes" |
| `changes` | `{ "changes": [{ "type": "Project", "id": "…", "version": 7 }] }` | Apply the hints |
| `reset` | `{ "clear": false }` | Mark everything stale, the session included. With `clear: true`, also drop everything not on screen at once, and data on screen when reading it again fails. Until then it stays, so that a half-filled form is not lost. Previews are left alone, and a session that cannot be read again is kept |

Live events and `reset` carry the instance's `safeId` as their SSE id. Because that trails the newest row, resuming from it repeats a few hints but cannot skip a late one. Until a replay has been sent in full, `hello` and every replayed event carry the position the client arrived with, so a connection lost halfway replays from the start. Within one batch, several changes to the same aggregate become one hint with the highest version.

Connection sequence, in this order so nothing falls between replay and live delivery:

1. Register a bounded queue with `ChangeHub`, which starts collecting live hints.
2. Load the user's access, then send `hello`.
3. If there is a position (`Last-Event-ID`, otherwise `after`), replay matching `History` rows past it. If more than `MaxReplayRows` rows would be read, or the position is invalid, send `reset`.
4. Send the queue, then continue live.

If a slow browser fills its queue, empty the queue and send `reset`. Close each stream after `MaxStreamLifetime`, varied by up to 20 percent so clients do not all return together. The reconnect is authenticated again.

### Access changes while connected

The feed itself reads every type, whatever browsers subscribe to. When it finds a row for a `User`, the instance reloads the access of that user's streams. When it finds a row for a type named by `IAccessGroups`, it reloads access for every connected user. If the result differs, the stream continues with the new access and sends `reset` with `clear: true`, so records the user lost cannot be shown from the cache.

### Sessions and background traffic

The session ends after 8 idle hours. Background traffic does not count as activity **(user)**:

- The cookie's `OnCheckSlidingExpiration` sets `ShouldRenew` to false for `/api/changes` and for requests with the header `X-Background: 1`.
- The web client sends that header on queries, actions and session reads once nobody has touched the page for a minute. The change stream cannot send it, so the Api goes by its path. The first design marked only refetches caused by hints, resets or timers, but a retry or the second page of a list cannot tell who started it.
- A fully cached screen sends no request, so an active user could look idle. On navigation, the client refetches the session when the last foreground request is more than 5 minutes old. **(my call)**

### Hosting

- Browsers allow only 6 HTTP/1.1 connections per host, shared by all tabs, so production needs HTTP/2 over TLS. Local development uses HTTP/1.1; many open tabs can reach the limit.
- Proxies must not buffer the stream.
- Several instances need the same `Preview:SigningKey` and shared ASP.NET Core data protection keys. The later auth design owns the second.

`AGENTS.md` records these points and the exception to golden rule 5.

### Telemetry

Meters for open streams, hints sent, replays, resets and feed lag (time between `OccurredAt` and the poll that found the row). One warning log when polling starts to fail. User and aggregate ids are never metric tags.

## Phase 2: in-memory cache

Replaced by `2026-12-21-client-cache-design.md`. The text below is the first version.

### Query keys

Every cached query is defined once in `src/web/src/api/queries.ts`, with a key that starts with the aggregate type:

| Kind | Key |
|---|---|
| List | `['Project', 'list', 'list_projects', input]` |
| Item | `['Project', 'item', id, 'get_project']` |
| Item history | `['Project', 'item', id, 'get_history']` |

Pages use these definitions and never write a key by hand. Data that depends on several aggregate types names the extra types in the query's `meta`, and any hint for those types marks it stale. Auth's `['session']` key stays as it is.

### Cache behavior

- `staleTime` is `Infinity` while the stream is connected, and 0 after it has been disconnected for 10 seconds. `gcTime` is 30 minutes. **(my call)**
- Query functions throw a `ProblemError` instead of returning `{ problem }`. Otherwise a temporary error would be cached as fresh data. Problems with status below 500 are not retried. The redirect on `auth.required` stays in `post()`.
- Previews are never cached, as today.
- Outbox delivery status raises no event, so its dialog refetches every 5 seconds while open.

### Applying a hint

1. Cancel matching requests already in flight. A response read before the change must not be stored as fresh.
2. Mark the item's queries stale, and every list of that type, because any change can alter list membership or order.
3. Refetch what is on screen after a random delay of 0 to 500 ms, which spreads the load when many people view the same list. Everything else refetches when opened, showing the cached version meanwhile.
4. If a refetch returns a not-found problem, `auth.forbidden` or `auth.record_forbidden`, remove the item from the cache.

**Own changes** use the same function without the delay. `ExecuteResponse` gains `aggregates: [{ type, id, version }]`, listing each changed root, and `PreviewConfirmDialog` applies it instead of invalidating every query. The echo on the stream is skipped when the cached item already has that version or a newer one.

**The session** must be refreshed explicitly, because auth relies on the dialog invalidating every query. A change to the `User` with the caller's own id, and every `reset`, also refetches `['session']`.

### First connection

A query may read its data just before the stream registers, and a change in between would be lost. On the first `hello`, the client therefore marks every query that started before it as stale. The cost is one repeated fetch of the first screen.

### Session changes

- **Expired session:** `EventSource` stops permanently on a 401 and does not expose the status. When it closes, the client refetches the session. Without a user it redirects to sign-in; otherwise it reconnects with increasing delays.
- **Another user signed in from another tab:** the tabs share one cookie. If `hello` names a different user than the page was loaded for, the page reloads, which drops the old user's cache.

### Subscriptions

The browser subscribes to every aggregate type present in its cache. When a new type appears, it reconnects with the longer list and `after` set to its last position, which also covers changes to the new type during the switch. Type changes within 100 ms are combined.

Subscribing per item was rejected: any cached list needs all hints of its type anyway, and SSE would need a second request that could reach another instance.

### Lists and prefetch

- Paging, sorting and `DataTable` server mode: see `2026-12-21-server-side-lists-design.md`.
- A new query, `get_projects(projectIds)` with `projects.read`, returns up to 100 projects. Missing ids are left out of the result.
- After a list page renders, the client fetches the details that are missing or stale in one `get_projects` call and stores each under its item key. It cancels this when the user leaves the page, and discards any item that received a hint during the fetch.

## Several users in one browser, for development

Cookies and IndexedDB are separated by host name, so each test user gets their own local host name:

```
http://alice.localhost:<web port>    signed in as alice
http://bob.localhost:<web port>      signed in as bob
```

Both tabs use the same API and database. Session, in-memory cache and, later, the encrypted cache stay apart without any code in the web app. Each host name also has its own limit of 6 connections.

- The only change: in the Development environment, `OriginCheckMiddleware` also accepts origins whose host ends in `.localhost`. Today it answers 403, because .NET does not count those names as loopback. The `.localhost` domain is reserved for the local machine, and outside Development nothing changes.
- The session cookie must not set a `Domain`, or it would be shared. Auth does not set one.
- Vite allows `.localhost` names by default, and its proxy already rewrites `Host` for the API's `AllowedHosts`.
- This works when the browser reaches the app through localhost, including a forwarded port. From another machine, use separate browser profiles.

## Testing

- **Fast suite (SQLite), with Notes fixtures:** hints for create, change and delete; filtering by type and group; a move notifies both groups; replay, `reset` and queue overflow; preview and failed executes send nothing; a revoked role sends `reset` with `clear: true` and stops hints; 401 without a session; `/api/changes` and `X-Background` do not renew the cookie. `VisibleTo`, the pipeline check and `get_history` agree for one grouped record. The worker is off in tests, which call `PollOnceAsync` directly.
- **Origins:** `http://alice.localhost:5173` passes in Development and fails elsewhere; `http://alice.localhost.evil.example` always fails.
- **Postgres suite:** a row committed after a row with a higher id is still delivered; two application hosts on one database both deliver the same change.
- **Web:** Vitest is added as a development dependency and runs in the `web` stage of `scripts/verify.sh`. It covers applying hints, the in-flight race, first connection, resubscribing, cached errors, a closed stream and a changed user. The web project has no test runner today. **(my call)**
- **Architecture:** `AccessGroups` is mapped as required on every grouped aggregate, and no code outside `LiveUpdates` and `ChangeFeedStore` reads the feed.
- **By hand:** alice and bob signed in side by side in one browser; a change by one appears for the other; signing out one leaves the other signed in.

## Capacity

Calculated, not measured. With a 500 ms poll and a 5 s window, 10 instances at 100 changes per second make 20 polls and read about 10,000 narrow rows per second in total. Polling load depends on instances and change rate, not on users. The more likely limits are refetches of popular lists and the number of hints sent, which the random delay, batching and type subscriptions reduce. Measure before tuning.

## Later

**Phase 3, encrypted cache.** Designed since then in `2026-12-22-encrypted-cache-design.md`, which replaces this paragraph. Recorded so phases 1 and 2 do not block it. The cache survives logout **(user)** and is readable only by the signed-in user **(user)**. Entries are encrypted with AES-GCM in IndexedDB. The server derives the key from a master secret, the user id and a fingerprint of the user's effective permissions and access groups, so changed access makes the old cache unreadable. The fingerprint uses permissions, not roles, because a release can change what a role allows. The key stays in memory, so opening the cache needs the server. It does not protect against malicious script in a signed-in session. Eviction: 7 days since last viewed, at most 2,000 items, with items prefetched but never opened going first. On return, missed hints are replayed, and the most recently viewed stale items refetch first **(user)**.

## Left to the builder

Class names not given above, queue size, exact meter names, the layout of paging controls, how the client marks a refetch as background, and how the Notes fixture models a move between groups.
