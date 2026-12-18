# Live updates and client cache: design

Date: 2026-12-18. Status: draft, awaiting approval. Nothing is built.

Items marked **(user)** were decided by the user on 2026-12-18. Items marked **(my call)** were settled by the author and are open to correction.

## Intent

1. A change made by any user or agent reaches everyone using the system at the same time **(user)**.
2. The UI and navigation feel near instant, because most of what a user opens is already in a local cache **(user)**.

## Phases

| Phase | Content | Scope of this document |
|---|---|---|
| 1 | Live updates: change feed from `History`, SSE, subscriptions by type, record scopes | Full design |
| 2 | In-memory cache: query keys, pagination, batch prefetch | Full design |
| 3 | Login through an external provider; roles and permissions in the app | Only the seams phases 1 and 2 need |
| 4 | Encrypted IndexedDB cache with eviction and catch-up | Direction only (see "Later phases") |

Each phase is useful alone. Phases 3 and 4 get their own design documents.

## Goals

- Work correctly with several API instances, without a new infrastructure service **(user)**.
- Miss no committed change while a browser is connected or after it reconnects.
- Serve a cached screen without waiting for the network, and refetch only what changed.
- Support access per type and per record from the start **(user)**.

## Non-goals

- Offline editing. Every write still needs preview, confirm and execute on the server.
- Searching or joining across all records in the browser. That is the point to adopt PowerSync or Electric instead.
- Presence, live cursors or co-editing.
- Sharing one record with one user. A record has exactly one scope.
- Enforcing permissions. That is phase 3; until then every user may read everything, as today.

## Anti-goals

- **A skipped change.** A duplicate hint costs one refetch; a missing one leaves wrong data on screen with no expiry.
- **Business data in the stream.** Hints carry identity only. Data always comes from queries, where access is checked.
- **A second write path.** The feed only reads. `ActionPipeline` remains the only code that saves business state.
- **Polling by browsers** for anything recorded in `History`.

## Approaches considered

**A. Own change feed over `History`, SSE and TanStack Query.** Chosen. `History` is already an ordered log written in the same transaction as each change. No new service, and it fits preview, confirm and execute. Cost: we own the feed and cache code.

**B. ElectricSQL with TanStack DB.** Reads Postgres through logical replication into client collections. Cost: another service, the client sees tables instead of DTOs, and Electric Cloud is shutting down after the Databricks acquisition. Not chosen; the user asked to explore A.

**C. PowerSync.** A SQLite copy in the browser with offline support. Cost: the heaviest infrastructure, and its queued local writes conflict with preview and confirm. Not chosen.

Choices within A:

- **Transport: SSE, not SignalR.** Traffic goes one way, .NET 10 has `TypedResults.ServerSentEvents`, browsers resume with `Last-Event-ID`, and no sticky sessions are needed. SignalR is the upgrade if two-way features arrive.
- **Distribution: each instance polls `History`.** An outbox publisher does not work here, because the outbox hands each event to one instance. Redis adds a service and drops messages while it is down. `LISTEN/NOTIFY` can later wake the poll early without changing anything else.

## Phase 1: live updates

### Record scopes

A scope says which group of users may see a record, for example `team:42`.

- `AccessScope` is a value object in `src/AppTemplate.Domain/Common`, implementing `IValueObject<AccessScope, string>`. Format: `^[a-z_]+:[A-Za-z0-9-]+$`, at most 100 characters.
- An aggregate with per-record access implements `IScoped { AccessScope Scope { get; } }`. `Scope` is a mapped, required, indexed column, so queries can filter on it. The aggregate sets it in its factory and in the domain method that moves the record.
- An aggregate that does not implement `IScoped` has access per type only. `Project` and `WebhookSubscription` stay that way. The Notes fixture gets a scoped aggregate for the framework tests.

### History columns

One migration, for both providers, adds three nullable columns:

| Column | Meaning |
|---|---|
| `Scope` | The root's scope after the execute; null when the root is not `IScoped` |
| `PreviousScope` | The root's scope before the execute, only when the execute changed it |
| `UserId` | Who made the change; null for rows written before this migration |

The pipeline reads both scopes from the EF entry (`CurrentValue` and `OriginalValue`) before saving. For a created root, `PreviousScope` is null. `PreviousScope` is what tells users who just lost a moved record to drop it. `get_history` does not return the new columns yet.

### Current user

`ICurrentUser` exposes `UserId` and `UserAccess`:

```csharp
public sealed record UserAccess(string UserId, AccessSet Types, AccessSet Scopes);
```

`AccessSet` is either everything or an explicit set. `UserAccess.CanSee(type, scope, previousScope)` is true when the type is allowed and the row is unscoped, or either scope is allowed. It is the only place that decides who gets a hint.

Until phase 3, the registered implementation returns a fixed `development` user with access to everything. `ActionCaller` gains `UserId`; `ActionRunner` calls use `system`. Phase 3 replaces the implementation with one that maps the provider's `iss` and `sub` to app-managed roles.

### Change feed

New code lives in `src/AppTemplate.Api/Actions/LiveUpdates/`, with the `History` query in a `ChangeFeedStore` in `src/AppTemplate.Api/Data/`.

`ChangeFeedWorker` is a `BackgroundService`. Every instance runs one, and each tick does this:

1. Read `Id`, `AggregateType`, `AggregateId`, `AggregateVersion`, `Scope` and `PreviousScope` for rows with `Id > safeId`, ordered by `Id`.
2. Drop rows whose id was already seen, and hand the new ones to `ChangeHub`.
3. Advance `safeId` to the largest id such that it and every smaller id seen so far were first seen at least `LateCommitWindow` ago. Forget seen ids at or below it.

**Why the window exists:** Postgres assigns identity values before commit, so row 11 can become visible before row 10. Reading only past the largest id seen would lose row 10. An execute commits in one `SaveChanges`, so the gap is normally milliseconds. A transaction that commits after the window can still be missed; this is the accepted limit.

**Startup:** load the last 1,000 ids, mark them seen, and set `safeId` just below them, so a row that commits late during startup is still found.

**Failure:** log, wait one interval and continue from the same `safeId`.

Settings, in a `LiveUpdates` section: `WorkerEnabled` (true), `PollInterval` (500 ms), `LateCommitWindow` (5 s), `MaxReplayRows` (5,000), `MaxStreamLifetime` (15 min), `HeartbeatInterval` (20 s). **(my call)**

### Stream endpoint

`GET /api/changes?types=Project,Customer&after=48211`

This is framework code, like `/mcp`, mapped by `MapLiveUpdates()`. It is excluded from OpenAPI and is not an action. `OriginCheckMiddleware` already covers it. An unknown type returns `validation.failed` with the known types. Types the user may not read are left out silently.

| SSE event | Data | Client response |
|---|---|---|
| `hello` | `{}` | The stream is live; see "First connection" |
| `changes` | `{ "changes": [{ "type": "Project", "id": "…", "version": 7 }] }` | Apply the hints |
| `reset` | `{}` | Mark everything stale |

Live events and `reset` carry the instance's `safeId` as their SSE id. Because that trails the newest row, resuming from it repeats a few hints but cannot skip a late one. Until a replay has been sent in full, `hello` and every replayed event carry the position the client arrived with, so a connection lost halfway replays from the start. Within one batch, several changes to the same aggregate become one hint with the highest version.

Connection sequence, in this order so nothing falls between replay and live delivery:

1. Register a bounded queue with `ChangeHub`, which starts collecting live hints.
2. Send `hello`.
3. If there is a position (`Last-Event-ID`, otherwise `after`), replay matching `History` rows past it. If more than `MaxReplayRows` rows would be read, or the position is invalid, send `reset`.
4. Send the queue, then continue live.

If a slow browser fills its queue, empty the queue and send `reset`. Close each stream after `MaxStreamLifetime`, varied by up to 20 percent so clients do not all return together. `EventSource` reconnects by itself, and phase 3 then checks the session again.

### Hosting

Browsers allow only 6 HTTP/1.1 connections per host, shared by all tabs, so production needs HTTP/2 over TLS. Proxies must not buffer this response. Local development uses HTTP/1.1; many open tabs can reach the limit. `AGENTS.md` records these points and the exception to golden rule 5.

### Telemetry

Meters for open streams, hints sent, replays, resets and feed lag (time between `OccurredAt` and the poll that found the row). One warning log when polling starts to fail. User and aggregate ids are never metric tags.

## Phase 2: in-memory cache

### Query keys

Every cached query is defined once in `src/web/src/api/queries.ts`, with a key that starts with the aggregate type:

| Kind | Key |
|---|---|
| List | `['Project', 'list', 'list_projects', input]` |
| Item | `['Project', 'item', id, 'get_project']` |
| Item history | `['Project', 'item', id, 'get_history']` |

Pages use these definitions and never write a key by hand. Data that depends on several aggregate types names the extra types in the query's `meta`, and any hint for those types marks it stale.

### Cache behavior

- `staleTime` is `Infinity` while the stream is connected, and 0 after it has been disconnected for 10 seconds. `gcTime` is 30 minutes. **(my call)**
- Query functions throw a `ProblemError` instead of returning `{ problem }`. Otherwise a temporary error would be cached as fresh data. Problems with status below 500 are not retried.
- Previews are never cached, as today.
- Outbox delivery status raises no event, so its dialog refetches every 5 seconds while open.

### Applying a hint

1. Cancel matching requests already in flight. A response read before the change must not be stored as fresh.
2. Mark the item's queries stale, and every list of that type, because any change can alter list membership or order.
3. Refetch what is on screen after a random delay of 0 to 500 ms, which spreads the load when many people view the same list. Everything else refetches when opened, showing the cached version meanwhile.
4. If a refetch returns a not-found problem, remove the item from the cache.

**Own changes** use the same function without the delay. `ExecuteResponse` gains `aggregates: [{ type, id, version }]`, listing each changed root, and `PreviewConfirmDialog` applies it instead of invalidating every query. The echo on the stream is skipped when the cached item already has that version or a newer one.

### First connection

A query may read its data just before the stream registers, and a change in between would be lost. On the first `hello`, the client therefore marks every query that started before it as stale. The cost is one repeated fetch of the first screen.

### Subscriptions

The browser subscribes to every aggregate type present in its cache. When a new type appears, it reconnects with the longer list and `after` set to its last position, which also covers changes to the new type during the switch. Type changes within 100 ms are combined.

Subscribing per item was rejected: any cached list needs all hints of its type anyway, and SSE would need a second request that could reach another instance.

### Lists and prefetch

- `list_projects` gains `page` and `pageSize` (default 25, maximum 100) and returns `{ items, total }`. Sorting moves to the server. This is an MCP contract change and follows `skill:change-action-contract`.
- A new query, `get_projects(projectIds)`, returns up to 100 projects. Missing ids are left out of the result.
- After a list page renders, the client fetches the details that are missing or stale in one `get_projects` call and stores each under its item key. It cancels this when the user leaves the page, and discards any item that received a hint during the fetch.
- `DataTable` gains optional server-side paging and sorting.

## Testing

- **Fast suite (SQLite), with Notes fixtures:** hints for create, change and delete; type and scope filtering; a move notifies both scopes; replay, `reset` and queue overflow; preview and failed executes send nothing. The worker is off in tests, which call `PollOnceAsync` directly.
- **Postgres suite:** a row committed after a row with a higher id is still delivered; two application hosts on one database both deliver the same change.
- **Web:** Vitest is added as a development dependency and runs in the `web` stage of `scripts/verify.sh`. It covers applying hints, the in-flight race, first connection, resubscribing and cached errors. The web project has no test runner today. **(my call)**
- **Architecture:** `IScoped.Scope` is mapped as required on every implementing aggregate, and no code outside `LiveUpdates` and `ChangeFeedStore` reads the feed.

## Capacity

Calculated, not measured. With a 500 ms poll and a 5 s window, 10 instances at 100 changes per second make 20 polls and read about 10,000 narrow rows per second in total. Load depends on instances and change rate, not on users. The more likely limits are refetches of popular lists and the number of hints sent, which the random delay, batching and type subscriptions reduce. Measure before tuning.

## Later phases

Recorded so phases 1 and 2 do not block them.

**Phase 3, access.** The external provider only signs the user in; roles and permissions belong to the app **(user)**. Web uses a cookie session, because `EventSource` cannot send an `Authorization` header. MCP callers need a user as well. Permissions are declared on each action and query, enforced in the pipeline, and scoped queries filter rows, `get_history` included. Role changes are actions, so they reach every instance through the same feed; the affected user's streams reload `UserAccess` and send `reset`. Disabling a user in the app cuts access at once, while disabling them only at the provider takes effect when the stream or session ends.

**Phase 4, encrypted cache.** The cache survives logout **(user)** and is readable only by the signed-in user **(user)**. Entries are encrypted with AES-GCM in IndexedDB. The server derives the key from a master secret, the user id and a fingerprint of the user's roles and scopes, so changed permissions make the old cache unreadable. The key stays in memory, so opening the cache needs the server. It does not protect against malicious script in a signed-in session. Eviction: 7 days since last viewed, at most 2,000 items, with items prefetched but never opened going first. On return, missed hints are replayed, and the most recently viewed stale items refetch first **(user)**.

## Left to the builder

Class names not given above, queue size, exact meter names, the layout of paging controls, and how the Notes fixture models a move between scopes.
