# Agent Connections Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Users connect their own AI agents to the app with a copied token, limit what each agent may do, and disconnect it, all in the web app.

**Architecture:** An `AgentConnection` aggregate holds the owner, name, permissions and last day. A token names a connection and is signed, not stored. An authentication scheme turns it into a `CallerIdentity` with a connection id, and `CurrentUser.Can` allows only what the roles **and** the connection allow. Operations marked `PeopleOnly` are refused for agents.

**Tech Stack:** .NET 10, ASP.NET Core authentication, EF Core 10 (Postgres + SQLite), FluentValidation, OneOf, xUnit v3 + Shouldly, React + TanStack + shadcn/ui, Playwright.

**Spec:** `docs/superpowers/specs/2026-12-26-agent-connections-design.md` (read it first; this plan does not repeat its reasons).

## Changes since the plan was written (2026-12-28)

`main` replaced the Projects example with housing, and added scheduled runs, causes in history, topics and permissions per
setting. Where a task below says otherwise, this section wins:

- Tests use framework operations only (`list_users`, `list_settings`, `register_user`, fixture notes), because
  `scripts/remove-example.sh` deletes the example and CI then runs the rest.
- `agents.connect` goes to `Member`, `Viewer` and the example's `Officer`, not to `Tenant` or `Contractor`.
- `CalendarDays.Today` replaces `SettingDates.Today`. `HistoryEntry.AgentConnectionId` is an init property, like the cause.
- A permission that a setting names, such as `settings.manage`, counts as `Change` in `GrantablePermissions`.
- `get_history_chain` returns the agent too, and `setOffBy` names the agent whose change started a chain.
- `AgentUsageStore` is the third store in `StateChangeTests`.
- On the page, the app's own areas come first, by name, then history, rules, settings, schedule, users, webhooks and
  outbox. History, rules and settings start at Read, every other area at None.
- Delivered as two pull requests, to stay under 100 files each: the Api with its documentation, then the web pages.

## Global Constraints

- The golden rules in `AGENTS.md` hold. `AppTemplate.Domain` references only OneOf.
- An agent never does more than its user. No refused credential may fall back to another identity.
- Permission `agents.connect`: `Member` and `Viewer` get it. `AgentConnection` has `[ReadPermission("users.read")]`.
- Error codes, exact: `agent_connection.not_found` (NotFound), `agent_connection.permission_not_held` (Conflict), `agent_connection.end_out_of_range` (Conflict), `agent_connection.ended` (Conflict), `agent_connection.disabled` (Precondition), `auth.token_invalid` (Unauthenticated), `auth.agent_limited` (Forbidden), `auth.people_only` (Forbidden).
- Events, exact, version 1, none `IWebhookEvent`: `agent_connection.created`, `agent_connection.updated`, `agent_connection.disconnected`.
- The last day is a `DateOnly` in `Settings:TimeZone`; the connection works through the end of it. It is from today to 365 days ahead. The form starts at 90 days.
- Token: `agt_` + the connection id as 32 hex digits + `_` + 43 characters of unpadded base64url HMAC-SHA256. Never logged, never in a query cache, only in the execute result.
- `Agents:SigningKey`: empty (feature off) or at least 32 UTF-8 bytes.
- One migration for both providers: `scripts/add-migration.sh AddAgentConnections`.
- Commit after each task: Conventional Commits with the session's attribution trailer.
- While working, use the verify stage named in each task. At the end `scripts/verify.sh` prints `VERIFY OK`.

## Review Focus

1. **The web app behind a proxy that adds `Authorization: Basic`.** A signed-in browser keeps working on `/api`; only `Bearer` is claimed there. On `/mcp` any `Authorization` header is claimed. Test in Task 4.
2. **A badly pasted token**: `Bearer Bearer agt_…`, a cut-off token, two `Authorization` headers. Each gives 401 `auth.token_invalid`, also in Development. Test in Task 4.
3. **The last day near midnight.** With `Settings:TimeZone = Europe/Stockholm` and last day 10 March, the token works at 2026-03-10 22:59 UTC and is refused at 23:00 UTC. Test in Task 4.
4. **A stored permission that a later version of the app no longer has.** It allows nothing and breaks no list, and saving the limits drops it. Tests in Tasks 3 and 6.
5. **Two agents with the same name.** Both are allowed, listed and disconnected separately. Test in Task 3.

---

### Task 1: Operations for people only

**Files:**
- Modify: `src/AppTemplate.Api/Actions/ActionAttribute.cs`, `QueryAttribute.cs`, `ActionDescriptor.cs`, `ActionRegistry.cs` (both descriptor constructions), `ActionPipeline.cs` (`AuthorizeAsync`)
- Modify: `src/AppTemplate.Api/Auth/AuthErrors.cs`, `src/AppTemplate.Api/Mcp/McpSetup.cs` (`ListToolsAsync`)
- Create: `tests/AppTemplate.Api.Tests/Fixtures/Notes/PeopleOnlyNoteFixture.cs`
- Test: `tests/AppTemplate.Api.Tests/Mcp/McpAuthorizationTests.cs`, `tests/AppTemplate.Api.Tests/Actions/AuthorizationTests.cs`

**Interfaces:**
- Produces:
  - `bool PeopleOnly { get; init; }` on `ActionAttribute`, `QueryAttribute` and `ActionDescriptor` (an init property like `Rules`, default false).
  - `sealed record AuthPeopleOnly(string Action) : AppError`, code `auth.people_only`, suggestion `"Ask the user to do this in the web app."`, details `{ action }`.

- [ ] **Step 1: Write the failing tests.** `PeopleOnlyNoteFixture` has one mutation, `fixture_people_only_note`, and one query, `fixture_people_only_notes`, with `PeopleOnly = true` and a `Register(IServiceCollection)`. Register it only in the tests that use it.
  - `ListTools_PeopleOnly_LeavesOutEveryPhase`: no tool named `fixture_people_only_note`, `preview_fixture_people_only_note` or `fixture_people_only_notes`; another fixture tool is present.
  - `CallTool_PeopleOnly_IsRefused` (theory over those three names): `isError`, code `auth.people_only`.
  - `Preview_PeopleOnlyOverHttp_Succeeds`: an administrator over HTTP gets a preview.
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~AuthorizationTests"` → fails to compile.
- [ ] **Step 3: Implement.** `AuthorizeAsync` returns `AuthPeopleOnly` right after its `IsSystem` check when `action.PeopleOnly && caller.Channel == ActionCaller.McpChannel`. Task 4 extends the condition to tokens. `ListToolsAsync` adds `!a.PeopleOnly` to its filter.
- [ ] **Step 4:** Same command → PASS.
- [ ] **Step 5: Commit** `feat(auth): operations that only people may use`.

### Task 2: The AgentConnection aggregate and its tables

**Files:**
- Create in `src/AppTemplate.Domain/Agents/`: `AgentConnection.cs`, `AgentConnectionId.cs`, `AgentName.cs`, `AgentPermissions.cs`, `AgentConnectionErrors.cs`, `AgentConnectionEvents.cs`
- Create: `src/AppTemplate.Api/Data/AgentConnectionConfiguration.cs`
- Modify: `src/AppTemplate.Api/Data/AppDbContext.cs` (`DbSet<AgentConnection> AgentConnections`), `HistoryEntry.cs`, `HistoryEntryConfiguration.cs`
- Create: the migration in `src/AppTemplate.Api/Data/Migrations/{Postgres,Sqlite}/`
- Test: `tests/AppTemplate.Api.Tests/Domain/AgentConnectionTests.cs`, `tests/AppTemplate.Api.Tests/Data/HistoryPersistenceTests.cs`

**Interfaces:**
- Produces:
  - `AgentConnectionId : IValueObject<AgentConnectionId, Guid>`, the same shape as `WebhookSubscriptionId`.
  - `AgentName : IValueObject<AgentName, string>`: the rules of `UserName` (trimmed, 1 to 100 characters, no NUL), codes `agent_name.empty`, `agent_name.too_long`, `agent_name.invalid_character`.
  - `AgentPermissions : IValueObject<AgentPermissions, string>`: distinct names in ordinal order joined with commas; `IReadOnlyList<string> Names`; `static OneOf<AgentPermissions, ValidationError> Create(IReadOnlyList<string>? names)` with `agent_permissions.empty` and `agent_permissions.malformed` (a name, or a null element, that does not match `^[a-z_]+\.[a-z_]+\z`).
  - ```csharp
    [ReadPermission("users.read")]
    public sealed class AgentConnection : AggregateRoot<AgentConnectionId>
    {
        public const int MaxDays = 365;
        public UserId UserId { get; }
        public AgentName Name { get; }
        public AgentPermissions Permissions { get; }
        public DateOnly LastDay { get; }
        public bool IsDisconnected { get; }

        public static OneOf<AgentConnection, AgentPermissionNotHeld, AgentEndOutOfRange> Create(
            AgentConnectionId id, UserId userId, AgentName name, AgentPermissions permissions,
            DateOnly lastDay, DateOnly today, IReadOnlySet<string> grantable);
        public OneOf<Success, AgentPermissionNotHeld, AgentConnectionEnded> Update(
            AgentName name, AgentPermissions permissions, DateOnly today, IReadOnlySet<string> grantable);
        public OneOf<Success> Disconnect();
        public bool HasEnded(DateOnly today);   // today > LastDay
    }
    ```
    Setters are private. `Update` and `Disconnect` raise nothing when nothing changes.
  - Errors: `AgentConnectionNotFound(AgentConnectionId ConnectionId)`, `AgentPermissionNotHeld(IReadOnlyList<string> Permissions)` (details `{ permissions }`, the ones not grantable), `AgentEndOutOfRange(DateOnly Earliest, DateOnly Latest)` (details `{ earliest, latest }`), `AgentConnectionEnded(DateOnly LastDay)`, `AgentConnectionsDisabled` (suggestion names `Agents:SigningKey`).
  - Events: `AgentConnectionCreated(Guid ConnectionId, Guid UserId, string Name, IReadOnlyList<string> Permissions, DateOnly LastDay)`, `AgentConnectionUpdated(Guid ConnectionId, string Name, IReadOnlyList<string> Permissions)`, `AgentConnectionDisconnected(Guid ConnectionId)`.
  - `HistoryEntry`: a last constructor parameter `Guid? agentConnectionId = null` and the property `Guid? AgentConnectionId`.
  - A nullable shadow column `LastUsedAt` (`DateTimeOffset?`) on `AgentConnections`, named by `AgentConnectionConfiguration.LastUsedAt`.

- [ ] **Step 1: Write failing domain tests** in `AgentConnectionTests`:
  - `Create_Valid_RaisesCreated`; `Create_PermissionNotGrantable_NamesOnlyThatOne` (asks for `projects.read` and `users.manage`, may grant the first).
  - `Create_LastDay_ChecksRange` (theory, today 2026-01-01): 2025-12-31 and 2027-01-02 fail; 2026-01-01 and 2027-01-01 succeed.
  - `Update_SameValues_RaisesNothing`; `Update_AfterLastDay_ReturnsEnded`; `Disconnect_Twice_RaisesOnce`.
  - `HasEnded_OnLastDay_IsFalse`; `HasEnded_DayAfter_IsTrue`.
  - `AgentPermissions_Create_SortsAndDeduplicates`; `AgentPermissions_Create_EmptyOrMalformed_Fails` (`[]`, `null`, `["projects"]`, `["Projects.read"]`, `["a.b,c.d"]`).
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~AgentConnectionTests"` → fails to compile.
- [ ] **Step 3: Implement** the domain types. Same command → PASS.
- [ ] **Step 4: Map them.** `Version` is a concurrency token; indexes on `UserId` and on `History.AgentConnectionId`. No foreign key from `History`: it outlives everything. Extend the round trip in `HistoryPersistenceTests` with `AgentConnectionId`. Run `scripts/add-migration.sh AddAgentConnections`.
- [ ] **Step 5:** `scripts/verify.sh db` → `STAGE OK`, and `dotnet test --project tests/AppTemplate.Architecture.Tests` → PASS.
- [ ] **Step 6: Commit** `feat(agents): agent connections and their tables`.

### Task 3: Tokens and the operations

**Files:**
- Create in `src/AppTemplate.Api/Auth/Agents/`: `AgentOptions.cs` (with its validator), `AgentTokens.cs`, `GrantablePermissions.cs`, `AgentSetup.cs` (`AddAgentConnections(this IServiceCollection)`, called from `AddAppAuth`)
- Create in `src/AppTemplate.Api/Features/Agents/`: `CreateAgentConnection.cs`, `UpdateAgentConnection.cs`, `DisconnectAgentConnection.cs`, `ListAgentConnections.cs`, `ListAllAgentConnections.cs`, `ListAgentPermissions.cs`, `AgentConnectionDto.cs`, `AgentConnectionLookup.cs`, `AgentValidators.cs`, `AgentRecordNames.cs`
- Modify: `src/AppTemplate.Api/Auth/RolePermissions.cs`, `src/AppTemplate.AppHost/AppHost.cs` (parameter `agent-signing-key` → `Agents__SigningKey`, like `webhook-signing-key`)
- Test: `tests/AppTemplate.Api.Tests/Auth/AgentTokensTests.cs`, `tests/AppTemplate.Api.Tests/Features/Agents/` (`AgentTestBase` and one class per operation)

**Interfaces:**
- Consumes: `PeopleOnly` (Task 1); the domain types (Task 2); `SettingDates.Today`, `SettingsOptions.Zone`, `KnownPermissions.From`.
- Produces:
  - `AgentTokens(IOptions<AgentOptions>)`: `bool IsEnabled`, `string TokenFor(AgentConnectionId id)`, `bool TryRead(string token, out AgentConnectionId id)`. The HMAC is over `"agent-token:v1:" + id.ToString("D")`. `TryRead` checks prefix, length and separators, then compares the whole expected text with `CryptographicOperations.FixedTimeEquals`.
  - `GrantablePermissions.For(CurrentUser user)` → `IReadOnlyList<GrantablePermission>`, and `record GrantablePermission(string Permission, PermissionKind Kind, IReadOnlyList<string> Actions)` with `enum PermissionKind { Read, Change }`. It takes every known permission that the user has, leaves out those declared only by `PeopleOnly` operations, and says `Change` when any mutation that is not `PeopleOnly` declares it.
  - `AgentConnectionDto(Guid Id, string Name, IReadOnlyList<string> Permissions, DateOnly LastDay, AgentStatus Status, DateTimeOffset? LastUsedAt)` with `enum AgentStatus { Active, Ended }`; `OwnedAgentConnectionDto` adds `Guid UserId, string UserName`.
  - `CreatedAgentConnectionDto(Guid Id, string Name, IReadOnlyList<string> Permissions, DateOnly LastDay, string Token)`.

Operations, all with `PeopleOnly = true`:

| Name | Permission | Input | Notes |
|---|---|---|---|
| `create_agent_connection` | `agents.connect` | `string Name, IReadOnlyList<string> Permissions, DateOnly LastDay` | `AgentConnectionsDisabled` without a key |
| `update_agent_connection` | `agents.connect` | `Guid ConnectionId, string Name, IReadOnlyList<string> Permissions` | own only |
| `disconnect_agent_connection` | `agents.connect` | `Guid ConnectionId` | own, or any with `ctx.User.Can("users.manage")`; `Destructive = true` |
| `list_agent_connections` | `agents.connect` | the `IListInput` fields | own; search on name; sorts `Name`, `LastDay` |
| `list_all_agent_connections` | `users.read` | the same | everyone's, with the user |
| `list_agent_permissions` | `agents.connect` | none | `GrantablePermissions` of the caller |

A disconnected connection counts as not found and is in no list. An ended one stays listed as `Ended` until its user disconnects it. Someone else's connection is `agent_connection.not_found`. A call by the system throws `InvalidOperationException`: a connection needs a user.

- [ ] **Step 1: Write failing token tests.** `TryRead_OwnToken_ReturnsId`; `TryRead_Changed_IsFalse` (theory: last character changed, another connection's signature, cut off, upper-case id, empty text, `whsec_` prefix); `TryRead_OtherKey_IsFalse`; `Validate_ShortKey_FailsStartup`; `IsEnabled_NoKey_IsFalse`.
- [ ] **Step 2: Write failing operation tests** with `[Covers]` for the happy path, each error code, `validation.failed` and stale. `AgentTestBase` sets `Agents:SigningKey`, has no fixtures and offers `Task<(Guid Id, string Token)> Connect(string name, params string[] permissions)`. Besides coverage:
  - `Create_Execute_ReturnsTokenOnlyThere`: the preview body and the history payload do not contain `agt_`; the execute result has a token that `AgentTokens.TryRead` accepts.
  - `Create_Preview_DoesNotShowLastUsed`: no change names `lastUsedAt`. If `ChangeSetReader` lists it, leave shadow properties that are no foreign key out there.
  - `Create_TwoWithSameName_ListsBoth`.
  - `Update_OtherUsersConnection_ReturnsNotFound`, also for an administrator.
  - `Disconnect_OtherUsersConnection_NeedsUsersManage`: a member gets `agent_connection.not_found`, an administrator succeeds.
  - `ListOwn_Admin_LeavesOutOthers`; `ListAll_Member_ReturnsForbidden`; `ListOwn_AfterLastDay_StatusIsEnded`.
  - `ListPermissions_Viewer_OnlyReadPermissions`; `ListPermissions_Admin_LeavesOutAgentsConnect`; `ListPermissions_ProjectsWrite_IsChange`.
  - `List_StoredPermissionUnknownNow_StillLists`: the row is inserted with `legacy.read`.
- [ ] **Step 3:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Agent"` → fails.
- [ ] **Step 4: Implement**, with `agents.connect` for `Member` and `Viewer`. Summaries: `Connect agent '{name}' until {lastDay:yyyy-MM-dd} with {permissions, comma separated}.`, `Change agent '{name}'.`, `Disconnect agent '{name}'. Its token stops working at once.`
- [ ] **Step 5:** Same command → PASS. Then `scripts/update-openapi.sh`, `cd src/web && npm run gen:api`, and `scripts/verify.sh api` → `STAGE OK`. Adjust existing tests that list every permission or operation.
- [ ] **Step 6: Commit** `feat(agents): create, limit, list and disconnect agent connections`.

### Task 4: Sign in with a token, limited on every call

**Files:**
- Create in `src/AppTemplate.Api/Auth/Agents/`: `AgentTokenHandler.cs`
- Create: `src/AppTemplate.Api/Data/AgentUsageStore.cs`
- Modify in `src/AppTemplate.Api/Auth/`: `AppPrincipal.cs`, `CallerIdentity.cs`, `CurrentUser.cs`, `CallerAuthorization.cs`, `AuthErrors.cs`, `RecordAccess.cs` (`SameAs`), `Agents/AgentSetup.cs`, `Dev/DevAuthSetup.cs`, `Dev/DevAuthHandler.cs`
- Modify: `src/AppTemplate.Api/Actions/ActionPipeline.cs`, `src/AppTemplate.Api/Mcp/McpInstructions.cs`, `tests/AppTemplate.Architecture.Tests/StateChangeTests.cs`
- Test: `tests/AppTemplate.Api.Tests/Auth/AgentSignInTests.cs`, `AgentLimitTests.cs`, `tests/AppTemplate.Api.Tests/Auth/Dev/DevAgentTokenTests.cs`

**Interfaces:**
- Consumes: `AgentTokens` and `AgentTestBase` (Task 3), `AuthPeopleOnly` (Task 1).
- Produces:
  - `AppPrincipal.ForAgent(UserId userId, AgentConnectionId connectionId)`: both scopes and the claim `app_agent_connection_id`.
  - `CallerIdentity(UserId UserId, IReadOnlySet<string> Scopes, AgentConnectionId? AgentConnectionId = null)`. A connection claim that does not parse makes `From` return null.
  - `CurrentUser(UserId Id, IReadOnlySet<Role> Roles, IReadOnlySet<string> Scopes, AgentLimit? Agent = null)`, `sealed record AgentLimit(AgentConnectionId ConnectionId, IReadOnlySet<string> Permissions)`, and `bool RolesGrant(string? permission)`, which holds today's rule of `Can`. `Can` is `RolesGrant(p) && (Agent is null || (p is not null && Agent.Permissions.Contains(p)))`.
  - `AuthTokenInvalid(string Reason)` with `unknown`, `ended`, `disconnected`, `not_allowed`; suggestion `"Ask the user to connect this agent again on the My agents page."`
  - `AuthAgentLimited(string Permission)`, suggestion `"Ask the user to allow '{Permission}' for this agent on the My agents page."`
  - `AgentUsageStore.TouchAsync(AgentConnectionId id, DateTimeOffset now, CancellationToken ct)`.

- [ ] **Step 1: Write failing sign-in tests** in `AgentSignInTests`. The helper sends `Authorization: Bearer <token>` with no test sign-in.
  - `Token_McpAndApi_RunAsOwner`: `list_projects` works on both.
  - `Token_Unusable_Returns401WithReason` (theory: changed → `unknown`; disconnected → `disconnected`; after the last day → `ended`; owner lost every role → `not_allowed`), with `WWW-Authenticate: Bearer`, on `/mcp`, `/api/queries/list_projects` and `/api/actions/create_project/preview`.
  - `Token_BadlyPasted_Returns401` (`Bearer Bearer agt_…`, cut off, two headers).
  - `Token_LastDayInOtherZone_EndsAtLocalMidnight` (Review Focus 3).
  - `Token_NoSigningKey_IsRefused`.
  - `Session_WithToken_IsSignedOut`; `Changes_WithToken_Returns401`.
  - `Api_CookieAndBasicHeader_UsesCookie`, on a host with the development sign-in; `Mcp_BasicHeader_Returns401`.
  - `Refusal_Log_HoldsNoToken`.
- [ ] **Step 2: Write failing limit tests** in `AgentLimitTests`:
  - `Admin_OnePermission_CanDoOnlyThat`: with `projects.read`, `list_projects` works and `create_project` gives `auth.agent_limited`; `tools/list` holds only operations with `projects.read`.
  - `Owner_LosesRole_AgentIsForbiddenOnNextCall`: a member turned viewer; `create_project` gives `auth.forbidden`.
  - `Execute_LimitNarrowedAfterPreview_IsRefused`; `Execute_DisconnectedAfterPreview_Returns401`.
  - `Owner_GainsRole_AgentGainsNothing`.
  - `PeopleOnly_TokenOnHttp_IsRefused`, theory over all six agent operations: `auth.people_only`.
  - `GetHistory_TypeOutsideLimit_IsForbidden`; `ListActivity_LeavesOutTypesOutsideLimit`.
  - `Can_NoPermissionDeclared_IsFalseForAdminsAgent`.
  - `Use_WithinFiveMinutes_StoresTimeOnce`; `Use_BetweenPreviewAndExecute_IsNotStale` for `update_agent_connection`.
- [ ] **Step 3: Write failing development tests** in `DevAgentTokenTests`: `Mcp_WrongToken_IsNotDevAgent` (401, and no user `dev-agent` exists); `Mcp_ValidToken_RunsAsOwner`; `Mcp_TokenAndDevHeader_IsRefused` (`request.malformed`).
- [ ] **Step 4:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Agent"` → fails.
- [ ] **Step 5: Implement the scheme.**
  - Its selector is registered in `AddAgentConnections`, which runs before `AddProvider`, so it is asked first. It claims `/mcp` with any `Authorization` header, and `/api/actions` and `/api/queries` with a `Bearer` one, in any case.
  - Like `DevAuthHandler`, it implements `IAuthenticationRequestHandler` and answers a refusal itself with the problem body.
  - It checks in this order: signature, connection exists and is not disconnected, last day, the owner's roles grant `agents.connect`. After success it calls `TouchAsync` when the stored time is null or at least 5 minutes old.
  - `DevAuthSetup.Claims` no longer claims a header-less `/mcp` call that has an `Authorization` header. `DevAuthHandler` refuses `X-Dev-*` together with `Authorization`.
- [ ] **Step 6: Implement the limits.** `CallerAuthorization.LoadAsync` reads the connection untracked when the identity has one, and returns null when it is gone, disconnected or another user's. `Check` returns `AuthAgentLimited` when `RolesGrant` is true and `Can` is false. `AuthForbidden.For` names the agent's limit instead of the roles in that case. `AuthorizeAsync` also refuses `PeopleOnly` when the identity has a connection. `SameAs` compares the agent limits.
- [ ] **Step 7: Implement `AgentUsageStore`** with one `ExecuteUpdateAsync` on `LastUsedAt`. An exception is logged as a warning without the token, and the call continues. Add the class to both tests in `StateChangeTests` as the second named exception.
- [ ] **Step 8:** Add `auth.token_invalid`, `auth.agent_limited` and `auth.people_only` to `McpInstructions.Text`. `dotnet test` with the filter → PASS; `scripts/verify.sh api` → `STAGE OK`.
- [ ] **Step 9: Commit** `feat(agents): sign in with an agent token, limited on every call`.

### Task 5: Agents in history

**Files:**
- Modify: `src/AppTemplate.Api/Actions/ActionPipeline.cs` (`HistoryRows`, `InstrumentAsync`), `src/AppTemplate.Api/Actions/Telemetry/ActionTelemetry.cs`
- Modify in `src/AppTemplate.Api/Features/History/`: `HistoryEntryDtos.cs`, the `HistoryEntryDto` record, `ListActivity.cs`
- Test: `tests/AppTemplate.Api.Tests/Features/Agents/AgentHistoryTests.cs`, `tests/AppTemplate.Api.Tests/Features/History/ListActivityTests.cs`

**Interfaces:**
- Consumes: `HistoryEntry.AgentConnectionId` (Task 2), `CallerIdentity.AgentConnectionId` (Task 4).
- Produces: `Guid? AgentConnectionId` and `string? AgentName` on `HistoryEntryDto`; `ActionTelemetry.TagAgentId = "agent.id"`.

- [ ] **Step 1: Write failing tests.**
  - `GetHistory_ChangeByAgent_NamesAgentAndUser`, and after a rename it shows the new name. After a disconnect the name stays.
  - `GetHistory_ChangeByPerson_HasNoAgent`.
  - `ListActivity_MadeByAgent_IncludesTokenOnHttp`; `ListActivity_MadeByPerson_LeavesOutTokenOnHttp`.
  - `Execute_WithToken_TagsAgentId`.
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~AgentHistoryTests|FullyQualifiedName~ListActivityTests"` → fails.
- [ ] **Step 3: Implement.** Read the names in one query per page, as user names are. In `ListActivity`, `person` is the HTTP channel without a connection, `agent` is the MCP channel or any connection, `system` stays. Update the summaries on `MadeBy`.
- [ ] **Step 4:** Same command → PASS. `scripts/update-openapi.sh`, `cd src/web && npm run gen:api`, `scripts/verify.sh api` → `STAGE OK`.
- [ ] **Step 5: Commit** `feat(history): say which agent made a change`.

### Task 6: The web pages

**Files:**
- Create: `src/web/src/components/ui/radio-group.tsx` with `npx shadcn@latest add radio-group`
- Create: `src/web/src/lib/agent-areas.ts`, `agent-areas.test.ts`, `src/web/src/lib/agent-commands.ts`, `agent-commands.test.ts`
- Create: `src/web/src/components/agent-form-dialog.tsx`, `agent-token-dialog.tsx`, `copy-field.tsx` (taken out of `webhook-secret-dialog.tsx`, which then uses it)
- Create: `src/web/src/pages/agents-page.tsx`, `all-agents-page.tsx`
- Modify: `src/web/src/main.tsx`, `src/web/src/api/queries.ts`, `src/web/src/lib/nav.ts`, `records.ts`, `change-labels.ts`, `src/web/src/components/history-entry.tsx`, `src/web/e2e/fixtures.ts`
- Test: `src/web/e2e/agents.spec.ts`

**Interfaces:**
- Consumes: the operations of Task 3 and the history fields of Task 5.
- Produces:
  - `agentList = definePagedList('AgentConnection', 'list_agent_connections')`, `allAgentList = definePagedList('AgentConnection', 'list_all_agent_connections', { alsoShows: ['User'] })`, and `agentPermissions` for `list_agent_permissions` (key `keys.app`, `staleTime: 0`). `historyOf` also shows `AgentConnection`.
  - `type Level = 'none' | 'read' | 'change'`; `type Area = { id: string; label: string; levels: { level: Level; permissions: string[] }[] }`; `areasOf(grantable): Area[]`; `initialLevels(areas): Record<string, Level>`; `levelsOf(permissions, areas): Record<string, Level>`; `permissionsOf(levels, areas): string[]`; `describe(permissions: string[]): string[]`.
  - `claudeCommand(origin: string, token: string): string`, `codexCommand(origin: string, token: string): string`.

- [ ] **Step 1: Write failing unit tests.**
  - An area has the level `read` when it has a read permission and `change` when it has a change permission; `change` holds all of the area's permissions. Order: projects, history, rules, settings, users, webhooks, outbox, then unknown areas by name.
  - `initialLevels` is `read` for projects, history, rules and settings where that level exists, and `none` elsewhere.
  - `levelsOf` ignores a permission no area has, so `permissionsOf(levelsOf(['projects.read', 'legacy.read'], areas), areas)` is `['projects.read']`.
  - `claudeCommand('https://app.example.com', 'agt_x')` is exactly `claude mcp add --transport http app https://app.example.com/mcp --header "Authorization: Bearer agt_x"`.
- [ ] **Step 2: Settle the Codex command.** Read the current Codex MCP documentation. If `codex mcp add` has a flag for the token's environment variable, use `export APP_MCP_TOKEN=<token>` and that command. Otherwise show a `config.toml` block with `url` and `bearer_token_env_var = "APP_MCP_TOKEN"`. Write the exact text into the unit test.
- [ ] **Step 3:** `cd src/web && npm run test` → fails; implement both files → PASS.
- [ ] **Step 4: Write failing browser tests** in `agents.spec.ts`. Add `agents.connect` to alice in `fixtures.ts`, and empty pages for both lists to `byThemselves`.
  - `connects an agent and shows its token once`: fill in, review, confirm; the dialog shows both commands; after "I have stored it" the page holds no `agt_`.
  - `starts with read access and 90 days`: check the `create_agent_connection` input, with the browser clock set.
  - `edits the limits`; `disconnects an agent`.
  - `shows an ended agent with its status`.
  - `offers only what the user has`: a viewer sees no "Read and change".
  - `shows an administrator everyone's agents without editing`: "Disconnect" and "History" only.
  - `leaves the menu item out without the permission`.
  - `names the agent in history`: "Claude Code on laptop, for Simon".
  - `expectAccessible` for both pages, the form and the token dialog, in the light and the dark theme.
- [ ] **Step 5: Implement.**
  - `/agents`: "My agents", menu group `main`, permission `agents.connect`, button "Connect agent". `/admin/agents`: "Agents", group `admin`, permission `users.read`, with the column "User".
  - Columns: Name (with a `<StatusBadge>` "Ended"), May do (`describe`, such as "Projects: read and change"), Last used (`<RelativeTime>` or "never"), Ends. Row menu: Edit limits, History (needs `users.read`), Disconnect last and destructive.
  - The form is a `<FormDialog>` with one radio group per area. Under the name: "Others see this name in history." It is incomplete while every area is None. The last day is a date input.
  - The token dialog closes only with its own button, like the webhook one, and keeps the token in the page's state only. It says: "Shown only now. If you lose it, disconnect the agent and connect it again."
  - `MadeBy` shows `{agentName}, for {userName}` when there is an agent, instead of the user's name alone.
- [ ] **Step 6:** `scripts/verify.sh web` → `STAGE OK`; `scripts/verify.sh e2e` → `STAGE OK`.
- [ ] **Step 7: Commit** `feat(web): connect, limit and disconnect agents`.

### Task 7: Documentation and the final check

**Files:**
- Modify: `AGENTS.md` (architecture map, "Auth" with a part "Agents", "History", "Errors", "Security", the state-change exceptions), `README.md` (todo list and decisions), `docs/roadmap.md`, `.claude/skills/remove-example/SKILL.md` (framework tables and the list of paths), `.claude/skills/add-action/SKILL.md` (`PeopleOnly`)

- [ ] **Step 1: Update the documents.** `AGENTS.md` says at least: what a connection is, that both checks must allow a call, `PeopleOnly` and when to use it, the token and `Agents:SigningKey`, where tokens work, the three new `auth.*` codes, and that an agent area gets its label in `agent-areas.ts`. In `README.md`, "API keys and service accounts" becomes "service accounts", and "OAuth for MCP clients" says it builds on agent connections. `docs/roadmap.md` notes that the app itself will issue that access.
- [ ] **Step 2: Try it by hand.** Start the AppHost, connect real Claude Code with the shown command, list projects, make a change, narrow the limits and see `auth.agent_limited`, disconnect and see the next call fail. Do the same with Codex if it is installed. Report what was not tried.
- [ ] **Step 3:** `scripts/verify.sh` → `VERIFY OK`.
- [ ] **Step 4: Commit** `docs: describe agent connections`.
