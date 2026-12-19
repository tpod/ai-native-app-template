# Auth Foundation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every call has a known user, every action declares the permission it needs, and the app's own database says who has which role, with a password-free dev sign-in for local work.

**Architecture:** ASP.NET Core authentication produces a principal holding only the app's user id and scopes. `ActionPipeline` loads the user's roles from the database on every preview, execute and query, and refuses before it reads the input. Users and roles are a normal aggregate changed through normal actions; the dev provider drives those same actions.

**Tech Stack:** .NET 10, ASP.NET Core cookie authentication (shared framework), EF Core 10 (Postgres and SQLite), MCP C# SDK 2.4.1, React 19 + TanStack Query + shadcn/ui, xUnit v3 + Shouldly.

**Spec:** `docs/superpowers/specs/2026-12-18-auth-foundation-design.md`. Read it with this plan; `§n` below points into it.

## Decisions that refine the spec

1. **Unique violations become `preview.stale`.** Today a unique-index violation at save is an unhandled 500. The pipeline will return `preview.stale` with reason `concurrent_write` instead. Two parallel `register_user` calls, or two parallel grants of one role, then get an answer the caller can act on.
2. **The cookie carries no scopes.** A principal whose authentication type is the session type gets both scopes when it is read. Any other principal without a scope claim has no scopes, so a future token scheme fails closed.
3. **Schemes combine through one policy scheme.** It asks a list of selectors which scheme handles this request and falls back to the cookie. The test scheme and the dev scheme each add a selector; a real token scheme will do the same.
4. **Without an active provider** (possible in Development and Testing) `GET /api/auth/sign-in` returns `request.not_found`.
5. **`X-Dev-Scope` or `X-Dev-Roles` without `X-Dev-User`:** on `/mcp`, `X-Dev-Scope` alone applies to `dev-agent`. Every other case is `request.malformed`.
6. **A malformed dev header on an anonymous endpoint** (session, sign-in, sign-out) is ignored, because no challenge happens there.
7. **`issuer` and `subject` are 1 to 255 characters** and stored exactly as given, without trimming. Both are case-sensitive.

## Global Constraints

- Start from current `main`. `feat/business-rules` is unmerged and touches the same files. Whichever lands second gives `list_rules` and `check_rules` a permission, and `check_rules` the per-type read check from Task 5.
- No new NuGet or npm package.
- Permission format: `^[a-z_]+\.[a-z_]+$`, written as a literal on the attribute. No constants file.
- Roles: `admin`, `member`, `viewer`. Scopes: `app.read`, `app.write`. `app.write` implies `app.read`.
- Error codes: `auth.required` 401, `auth.forbidden` 403, `auth.insufficient_scope` 403. Actions do not declare them, except `get_history` with `auth.forbidden`.
- Nothing under `/api` or `/mcp` redirects to a login page.
- Roles are read from the database, untracked, in every phase. Never from a token or cookie.
- The dev sign-in exists only when `Auth:Provider` is `Dev` and the environment is Development.
- Names, issuers and subjects are never logged at Information or above, and never appear in event payloads.
- Framework tests never reference the Projects example (`AGENTS.md`, "Test rules"), so `skill:remove-example` keeps working.
- Add migrations only with `scripts/add-migration.sh <Name>`. After a contract change run `scripts/update-openapi.sh`, then `npm run gen:api` in `src/web`, and commit both files.
- Every task ends with `scripts/verify.sh` printing `VERIFY OK` and one Conventional Commit. Do not push.
- Between Task 3 and Task 9 the app has no way to sign in by hand. That is expected on the branch.

## Review Focus

Inputs the spec implies but does not list as tests, most likely first. Each has a test in the named task.

1. A browser still holds a cookie after the development database was reset. Expected: signed out, then the sign-in page; not a 500 or a redirect loop (Tasks 4 and 8).
2. Two administrators, or one double-click, grant the same role at the same moment. Expected: one succeeds, the other gets `preview.stale`; not a 500 (Task 6).
3. A viewer asks `get_history` for `user` or `USER`. The type match ignores case, so the permission check must use the matched type. Expected: `auth.forbidden` (Task 5).
4. `returnUrl` hides a host behind a control character, such as `/%09/evil.example`. Browsers drop the tab. Expected: `/` (Task 8).
5. A username or `returnUrl` containing markup is shown again on the dev page. Expected: encoded text, never markup (Task 9).

## File Structure

| Path | Responsibility |
|---|---|
| `src/AppTemplate.Domain/Users/` | `User` aggregate, its value objects, `Role`, events, errors |
| `src/AppTemplate.Domain/Common/ReadPermissionAttribute.cs` | The permission needed to read an aggregate type |
| `src/AppTemplate.Api/Auth/` | Caller identity, scopes, role table, the one access rule, errors, schemes, endpoints, provisioning |
| `src/AppTemplate.Api/Auth/Dev/` | The dev provider, all of it |
| `src/AppTemplate.Api/Features/Users/` | `register_user`, `grant_role`, `revoke_role`, `list_users` |
| `src/AppTemplate.Api/Data/` | User mapping, `History.UserId`, unique-violation detection |
| `tests/AppTemplate.Api.Tests/Infrastructure/` | Test scheme and directly inserted users, linked into the Postgres tests |
| `src/web/src/api/session.ts`, `src/web/src/lib/session-context.ts`, `src/web/src/components/session-gate.tsx` | Session in the web app |

---

### Task 1: The `User` aggregate and its tables

**Files:**
- Create in `src/AppTemplate.Domain/Users/`: `User.cs`, `UserId.cs`, `UserName.cs`, `LoginIssuer.cs`, `LoginSubject.cs`, `UserLogin.cs`, `UserRole.cs`, `Role.cs`, `UserEvents.cs`, `UserErrors.cs`
- Create: `src/AppTemplate.Api/Data/UserConfiguration.cs`
- Modify: `src/AppTemplate.Api/Data/AppDbContext.cs` (add `public DbSet<User> Users => Set<User>();`)
- Create by script: migration `AddUsers` for both providers
- Test: `tests/AppTemplate.Api.Tests/Domain/UserTests.cs`, `tests/AppTemplate.Api.Tests/Data/UserPersistenceTests.cs`

**Interfaces:**
- Produces:

```csharp
public enum Role { Admin, Member, Viewer }
// UserId follows WebhookSubscriptionId. UserName, LoginIssuer, LoginSubject follow ProjectName (Create / FromTrusted).
public sealed class UserLogin { public LoginIssuer Issuer { get; } public LoginSubject Subject { get; } }
public sealed class UserRole { public Role Role { get; } }

public sealed class User : AggregateRoot<UserId>
{
    public UserName Name { get; private set; }
    public IReadOnlyList<UserLogin> Logins { get; }
    public IReadOnlyList<UserRole> Roles { get; }
    public bool HasRole(Role role);
    public static OneOf<User, UserLoginTaken> Register(UserId id, UserName name, LoginIssuer issuer, LoginSubject subject, UserId? currentHolderOfLogin);
    public OneOf<Success> GrantRole(Role role);
    public OneOf<Success, UserLastAdmin> RevokeRole(Role role, bool anotherAdminExists);
}

[Event("user.registered", 1)]   public sealed record UserRegistered(Guid UserId) : IDomainEvent;
[Event("user.role_granted", 1)] public sealed record UserRoleGranted(Guid UserId, string Role) : IDomainEvent;
[Event("user.role_revoked", 1)] public sealed record UserRoleRevoked(Guid UserId, string Role) : IDomainEvent;

public sealed record UserLoginTaken(UserId ExistingUserId) : AppError;  // user.login_taken, Conflict
public sealed record UserNotFound(UserId UserId) : AppError;            // user.not_found, NotFound
public sealed record UserLastAdmin(UserId UserId) : AppError;           // user.last_admin, Conflict
```

- Event `Role` values are the lowercase names `admin`, `member`, `viewer`. None of the events implements `IWebhookEvent`.
- Value object codes: `user_name.empty`, `user_name.too_long` (trimmed, 1 to 100), `login_issuer.empty`, `login_issuer.too_long`, `login_subject.empty`, `login_subject.too_long` (not trimmed, 1 to 255; whitespace only counts as empty).
- Suggestions: `user.login_taken` "Use the existing user; list_users shows every user.", `user.not_found` "Check the id; list_users returns valid user ids.", `user.last_admin` "Grant admin to another user first, then revoke this one."

- [ ] **Step 1: Write the failing domain tests** in `UserTests.cs`

| Test | Assertion |
|---|---|
| `Register_FreeLogin_RaisesRegisteredWithIdOnly` | one event, equal to `new UserRegistered(id.Value)`; `Roles.ShouldBeEmpty()`; one login |
| `Register_LoginHeldByOther_ReturnsLoginTaken` | `AsT1.ExistingUserId.ShouldBe(other)` |
| `GrantRole_NewRole_AddsItAndRaises` | `HasRole(Role.Member).ShouldBeTrue()`; last event equals `new UserRoleGranted(id.Value, "member")` |
| `GrantRole_AlreadyHeld_RaisesNothing` | events empty after `ClearDomainEvents()`; `Roles.Count.ShouldBe(1)` |
| `GrantRole_SecondRole_KeepsFirst` | both `HasRole` calls are true |
| `RevokeRole_LastAdmin_ReturnsLastAdmin` | `anotherAdminExists: false` gives `IsT1`, role still held, no event |
| `RevokeRole_AdminWithAnother_Removes` | role gone, event is `UserRoleRevoked(id.Value, "admin")` |
| `RevokeRole_NotHeld_IsNoOpEvenForAdmin` | user without admin, `RevokeRole(Role.Admin, false)` gives `IsT0`, no event |
| `LoginSubject_SurroundingSpaces_AreKept` | `LoginSubject.Create(" a ").AsT0.Value.ShouldBe(" a ")` |
| `UserName_LengthLimits_AreEnforced` (theory) | 100 characters pass after trimming, 101 and `"  "` fail with the codes above |

- [ ] **Step 2: Run them, expect a compile failure** for the missing `Users` namespace

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~UserTests"`

- [ ] **Step 3: Implement the domain types** with the signatures above, then rerun. Expected: PASS.

- [ ] **Step 4: Write the failing persistence tests** in `UserPersistenceTests.cs`, using `SqliteTestDatabase`

- `SaveAndReload_UserWithLoginAndTwoRoles_RoundTrips`: reload with both `Include`s; name, login and both roles match.
- `Save_SameIssuerAndSubjectTwice_Throws`: `Should.ThrowAsync<DbUpdateException>`.
- `Save_SubjectDifferingOnlyInCase_IsAllowed`.

- [ ] **Step 5: Map it in `UserConfiguration.cs`** (one `IEntityTypeConfiguration` per type, like `ProjectConfiguration.cs`)

- `Users`: key `Id`, `ValueGeneratedNever`, `Version` concurrency token, `Name` max 100.
- `UserLogins`: key `(Issuer, Subject)`, which makes the pair unique; shadow `UserId` foreign key, required, cascade; both columns max 255.
- `UserRoles`: key `("UserId", Role)`; `Role` as text, max 20; shadow `UserId` foreign key, required, cascade.
- Both collections use field access, as `Project.Tasks` does.

- [ ] **Step 6: Run `scripts/add-migration.sh AddUsers`.** Expected: `Done.` twice, and only the three tables in each `Up`.

- [ ] **Step 7: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.

- [ ] **Step 8: Commit** `feat(users): add the user aggregate with logins and roles`

---

### Task 2: Every action and aggregate declares a permission

Mechanical. Nothing is enforced yet.

**Files:**
- Modify: `src/AppTemplate.Api/Actions/ActionAttribute.cs`, `QueryAttribute.cs`, `ActionDescriptor.cs`, `ActionRegistry.cs`
- Create: `src/AppTemplate.Domain/Common/ReadPermissionAttribute.cs`, `src/AppTemplate.Api/Auth/RolePermissions.cs`, `src/AppTemplate.Api/Auth/KnownPermissions.cs`
- Modify: every class found by `grep -rlE "\[(Action|Query)\(" src tests --include=*.cs`; `Project.cs`, `WebhookSubscription.cs`, `User.cs`, and `tests/AppTemplate.Api.Tests/Fixtures/Notes/Note.cs`
- Test: `tests/AppTemplate.Api.Tests/Actions/ActionRegistryTests.cs`; create `tests/AppTemplate.Architecture.Tests/PermissionTests.cs`

**Interfaces:**
- Produces:

```csharp
// on both ActionAttribute and QueryAttribute
public string? Permission { get; init; }
// ActionDescriptor gains a last positional parameter
string Permission

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ReadPermissionAttribute(string permission) : Attribute { public string Permission { get; } }

public static class RolePermissions
{
    // Member and Viewer only: Admin holds every permission, including ones added later.
    public static IReadOnlyDictionary<Role, IReadOnlySet<string>> Table { get; }
    public static bool Grants(IEnumerable<Role> roles, string permission);
}

public static class KnownPermissions
{
    /// Sorted and distinct: every action's permission plus every root's [ReadPermission].
    public static IReadOnlyList<string> From(ActionRegistry registry, IEnumerable<Type> aggregateRoots);
}
```

- Use the permission map in spec §3 and the role table in §4 exactly. Root attributes: `Project` `projects.read`, `WebhookSubscription` `webhooks.read`, `User` `users.read`, `Note` `notes.read`. Note queries use `notes.read`, Note mutations `notes.write`. The handlers in `ActionRegistryTests` use `sample.write`.
- Admin's missing row is deliberate. `PermissionTests` treats `Role.Admin` as the one role without a row.

- [ ] **Step 1: Write the failing registry tests**

Add to the violation theory in `ActionRegistryTests`:

```csharp
[InlineData(typeof(MissingPermission), "must declare a Permission")]
[InlineData(typeof(MalformedPermission), "^[a-z_]+\\.[a-z_]+$")]   // Permission = "Projects.Write"
[InlineData(typeof(QueryMissingPermission), "must declare a Permission")]
```

and `Build_ValidMutation_DescriptorCarriesPermission`: `d.Permission.ShouldBe("sample.write")`.

- [ ] **Step 2: Run them, expect a failure** (`Permission` does not exist)

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~ActionRegistryTests"`

- [ ] **Step 3: Implement** the attribute property, the descriptor parameter and the registry check beside the description check. Exactly one violation per handler: `must declare a Permission, for example "projects.write".` or `permission '{p}' must match ^[a-z_]+\.[a-z_]+$.` Then add permissions to every real, fixture and sample handler, so the existing tests keep their exact violation counts.

- [ ] **Step 4: Write `PermissionTests`**, asserting every collection is non-empty before looping

- `AggregateRoots_AllDeclareWellFormedReadPermission`: over concrete `IAggregateRoot` types in the Domain assembly. Guard it with `GuardConditions.DomainHasAggregate`, like its neighbours.
- `RolePermissions_EveryRoleExceptAdmin_HasRow`: `Enum.GetValues<Role>()` without `Admin` equals the table's keys.
- `RolePermissions_Table_NamesOnlyKnownPermissions`: each entry is in `KnownPermissions.From(registry, domainRoots)`. `users.read` is known through `User`'s attribute before Task 6 adds the actions.
- `Grants_TwoRoles_IsTheUnion`: for each known permission `p`, `Grants([Member, Viewer], p)` equals `Grants([Member], p) || Grants([Viewer], p)`.
- `Grants_Admin_AllowsUnknownPermission`: `Grants([Role.Admin], "future.thing").ShouldBeTrue()`.
- `Grants_NoRoles_AllowsNothing`.

- [ ] **Step 5: Implement `RolePermissions`, `KnownPermissions` and the root attributes.** Run `dotnet test --project tests/AppTemplate.Architecture.Tests`. Expected: PASS.

- [ ] **Step 6: Run `scripts/verify.sh`.** Expected: `VERIFY OK`, with no OpenAPI drift.

- [ ] **Step 7: Commit** `feat(auth): declare a permission on every action and aggregate root`

---

### Task 3: Authentication at the endpoints, and the test sign-in

**Files:**
- Create in `src/AppTemplate.Api/Auth/`: `AppScopes.cs`, `AppPrincipal.cs`, `CallerIdentity.cs`, `AuthErrors.cs`, `AuthSetup.cs`
- Modify: `src/AppTemplate.Domain/Common/ErrorKind.cs` (`Unauthenticated`), `src/AppTemplate.Api/Actions/Http/AppErrorProblemDetails.cs` (401), `ProblemDetailsSetup.cs`, `ActionEndpoints.cs`, `src/AppTemplate.Api/Mcp/McpSetup.cs`, `src/AppTemplate.Api/Program.cs`, the `- Framework codes:` line in `AGENTS.md`
- Create in `tests/AppTemplate.Api.Tests/Infrastructure/`: `TestAuth.cs`, `TestUsers.cs`
- Modify: `ApiFactory.cs`, `ApiTestBase.cs`; `PostgresApiFactory.cs`, `PostgresTestBase.cs`, and `AppTemplate.Api.PostgresTests.csproj` (link the two new files with `<Compile Include="…" Link="…" />`)
- Test: create `tests/AppTemplate.Api.Tests/Auth/AuthenticationTests.cs`, `tests/AppTemplate.Api.Tests/Auth/CallerIdentityTests.cs`

**Interfaces:**
- Consumes: `User`, `Role` (Task 1)
- Produces:

```csharp
public static class AppScopes { public const string Read = "app.read"; public const string Write = "app.write"; public static IReadOnlySet<string> All { get; } }

public sealed record CallerIdentity(UserId UserId, IReadOnlySet<string> Scopes)
{
    /// Null when unauthenticated or without a valid user id claim.
    public static CallerIdentity? From(ClaimsPrincipal? principal);
}

public static class AppPrincipal
{
    public static ClaimsPrincipal ForSession(UserId userId);                                            // cookie; user id only
    public static ClaimsPrincipal Create(UserId userId, IEnumerable<string> scopes, string authenticationType);
}

public sealed record AuthRequired : AppError;   // auth.required, Unauthenticated

public sealed class RequestSchemeOptions { public List<Func<HttpContext, string?>> Selectors { get; } }

public static class AuthSetup
{
    public const string PolicyScheme = "App";
    public const string CookieScheme = "AppSession";
    public static WebApplicationBuilder AddAppAuth(this WebApplicationBuilder builder);
    public static WebApplication UseAppAuth(this WebApplication app);   // UseAuthentication, then UseAuthorization
}

// tests
public static class TestUsers
{
    public static Guid Insert(AppDbContext db, string name, params Role[] roles);      // issuer "test", subject = name; saved directly
    public static void SetRoles(AppDbContext db, Guid userId, params Role[] roles);    // exact set, no history, no version bump
}
// ApiFactory: Guid AdminId; Guid CreateUser(string name, params Role[] roles); void SetRoles(Guid userId, params Role[] roles)
// ApiTestBase: void SignInAs(Guid userId, params string[] scopes)   // none given = both; changes Client's default headers
//              void SignOut()
```

- Test headers: `X-Test-User` (guid) and `X-Test-Scopes` (space separated).
- `auth.required`: message "This call needs a signed-in user.", suggestion "Sign in and send the call again.", details null.

- [ ] **Step 1: Write the failing `CallerIdentityTests`**

- `From_Session_HasBothScopes`
- `From_OtherSchemeWithoutScopeClaim_HasNoScopes`
- `From_OtherSchemeWithReadScope_HasOnlyRead`
- `From_Anonymous_IsNull`, `From_MalformedUserId_IsNull`

- [ ] **Step 2: Write the failing `AuthenticationTests`** (`ApiTestBase`, Note fixture)

| Test | Assertion |
|---|---|
| `Post_AnonymousActionPreviewOrQuery_Returns401AuthRequired` (theory over the three routes) | `ShouldFailWith("auth.required", HttpStatusCode.Unauthorized)`, `X-Trace-Id` present, no `Location` header |
| `Post_AnonymousMcp_Returns401AuthRequired` | same, on `/mcp` |
| `Get_AnonymousPublicPaths_StayOpen` (theory: `/health`, `/openapi/v1.json`) | 200 |
| `Post_AnonymousEvilOrigin_FailsOnOriginFirst` | `request.forbidden_origin`, so the origin check runs before authentication |
| `Endpoints_UnderApiAndMcp_AllStateTheirAccess` | every `RouteEndpoint` in `EndpointDataSource` whose pattern starts with `/api` or `/mcp` has `IAuthorizeData` or `IAllowAnonymous` metadata; assert the count first |

- [ ] **Step 3: Run both classes, expect failures**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Api.Tests.Auth"`

- [ ] **Step 4: Implement the app side**

- `AddAppAuth`: the default scheme is the policy scheme. Its `ForwardDefaultSelector` returns the first non-null selector result, else `CookieScheme`.
- Cookie: name `app.session`, HttpOnly, `SameSite=Lax`, `SecurePolicy = SameAsRequest`, `ExpireTimeSpan` 8 hours, `SlidingExpiration`. `OnRedirectToLogin` sets 401 and `OnRedirectToAccessDenied` sets 403; neither redirects.
- `Program.cs`: call `builder.AddAppAuth()` after `AddServiceDefaults()`, and `app.UseAppAuth()` directly after `app.UseAppProblemDetails()`. Call `UseAuthentication` explicitly: otherwise `WebApplication` inserts it at the start of the pipeline, before the origin check.
- `RequireAuthorization()` on every mapped action route and on `MapMcp`. `AllowAnonymous()` on the 405 route for `/mcp` and on both 404 fallbacks.
- `ProblemDetailsSetup.Customize` maps 401 to `AuthRequired`.
- Add `auth.required` to the framework codes line in `AGENTS.md`; `FrameworkErrorCodes_MatchAgentsMd` compares it exactly.

- [ ] **Step 5: Implement the test side**

- `TestAuth.Register(IServiceCollection)` adds the scheme `Test` and a selector that picks it when `X-Test-User` is present.
- `ApiFactory` gains two constructor parameters, `bool testSignIn = true` and `string environment = "Testing"`, and a `Dictionary<string, string> HostSettings` applied with `UseSetting`. `CreateHost` inserts the administrator `test-admin` after migrating, only when `testSignIn` is true.
- `ApiTestBase.InitializeAsync` calls `SignInAs(Factory.AdminId)`. MCP tests reuse `Client`, so they are signed in too.
- `PostgresTestBase` does the same through `TestUsers` and `NewContext()`.

- [ ] **Step 6: Run the filter from Step 3, then the fast suite.** Expected: PASS. Existing feature tests must not need edits; if one does, the default client is not signed in correctly.

- [ ] **Step 7: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.

- [ ] **Step 8: Commit** `feat(auth): require an authenticated user on /api and /mcp`

---

### Task 4: The pipeline checks permission and scope

**Files:**
- Create: `src/AppTemplate.Api/Auth/CurrentUser.cs`, `src/AppTemplate.Api/Auth/CallerAuthorization.cs`
- Modify: `AuthErrors.cs`; in `src/AppTemplate.Api/Actions/`: `ActionCaller.cs`, `ActionContext.cs`, `ActionPipeline.cs`, `ActionRunner.cs`, `Telemetry/ActionTelemetry.cs`, `Http/ActionEndpoints.cs`, `Http/ActionErrorResponses.cs`; `src/AppTemplate.Api/Mcp/McpSetup.cs`; the framework codes line in `AGENTS.md`; `src/web/openapi.json` and `src/web/src/api/schema.d.ts` (regenerated)
- Test: create `tests/AppTemplate.Api.Tests/Actions/AuthorizationTests.cs`; modify `PipelineTests.cs`, `ActionCallerTests.cs`, `ActionRunnerTests.cs`, `ActionTelemetryTests.cs`, `OpenApiSnapshotTests.cs`

**Interfaces:**
- Consumes: `CallerIdentity`, `AppScopes` (Task 3); `RolePermissions.Grants`, `ActionDescriptor.Permission` (Task 2)
- Produces:

```csharp
public sealed record ActionCaller(string Channel, string? Client, CallerIdentity? User)
{
    public static ActionCaller Http(CallerIdentity? user);
    public static ActionCaller Mcp(string? client, CallerIdentity? user);
    public static ActionCaller InProcess { get; }   // the system
    public bool IsSystem { get; }                   // in_process and no user
}

public sealed record CurrentUser(UserId Id, IReadOnlySet<Role> Roles, IReadOnlySet<string> Scopes)
{
    public bool IsAdmin { get; }
    public bool Can(string? permission);   // null permission: admin only
}

public static class CallerAuthorization
{
    /// Untracked. Null when the user does not exist.
    public static Task<CurrentUser?> LoadAsync(AppDbContext db, CallerIdentity identity, CancellationToken ct);
    /// The one access rule, shared by the pipeline and tools/list. Null means allowed. Checks permission, then scope.
    public static AppError? Check(ActionDescriptor action, CurrentUser user);
}

public sealed record AuthForbidden(string? Permission, IReadOnlyList<string> Roles, bool CanListUsers) : AppError
{
    public static AuthForbidden For(string? permission, CurrentUser user);
}
public sealed record AuthInsufficientScope(string RequiredScope, IReadOnlyList<string> Scopes) : AppError;

// ActionContext
public CurrentUser? User { get; internal init; }   // null for the system
// ActionPipeline: all three methods take the caller
PreviewAsync(ActionDescriptor action, JsonElement body, ActionCaller caller, CancellationToken ct)
ExecuteAsync(ActionDescriptor action, JsonElement body, ActionCaller caller, CancellationToken ct)
QueryAsync(ActionDescriptor action, JsonElement body, ActionCaller caller, CancellationToken ct)
```

- `roles` and `scopes` in `details` are lowercase strings, sorted.
- `auth.forbidden` suggestion: "Ask an administrator to grant a role with '{permission}'." plus " list_users shows who has the admin role." only when `CanListUsers`. For a null permission: "Ask an administrator; only the admin role may do this."
- `auth.insufficient_scope` suggestion: "Reconnect with the scope '{requiredScope}'."

- [ ] **Step 1: Write the failing `AuthorizationTests`** (Note fixture, HTTP unless stated)

| Test | Assertion |
|---|---|
| `Call_ViewerWithoutNotesPermission_ReturnsForbidden` (preview, execute, query) | `auth.forbidden`, 403; `details.permission` is `notes.write` or `notes.read`; `details.roles` is `["viewer"]` |
| `Call_ReadScopeOnMutation_ReturnsInsufficientScope` (preview, execute) | `auth.insufficient_scope`, 403; `details.requiredScope` is `app.write` |
| `Query_WriteScopeOnly_Succeeds` | `app.write` implies `app.read` |
| `Query_NoScopes_ReturnsInsufficientScope` | `requiredScope` is `app.read` |
| `Query_ViewerAndAdminRoles_Succeeds` | roles add up |
| `Query_RoleGrantedBetweenCalls_AppliesOnNextCall` | forbidden, `Factory.SetRoles(id, Role.Admin)`, then success |
| `Execute_RoleRemovedAfterPreview_ReturnsForbiddenAndSavesNothing` | `auth.forbidden`; no Note row and no history row |
| `Preview_ForbiddenWithInvalidInput_ReturnsAuthErrorNotValidation` | viewer sends `{ text = "" }`; code is `auth.forbidden` |
| `Execute_CallerRolesChangeAfterPreview_DoesNotGoStale` | admin previews; `SetRoles(id, Admin, Member)`; execute succeeds |
| `Call_UserNotInDatabase_ReturnsAuthRequired` | `SignInAs(Guid.NewGuid())` gives `auth.required` (Review Focus 1) |
| `Pipeline_HttpOrMcpCallerWithoutUser_ReturnsAuthRequired` (theory) | calls the pipeline directly with `User: null`, all three phases |
| `Forbidden_Suggestion_NamesListUsersOnlyWhenAllowed` | unit test on `AuthForbidden.For` |
| `CallTool_Viewer_ReturnsSameProblemAsHttp` | over MCP: `isError`, `code` is `auth.forbidden`, `status` is 403 |

Extend existing tests: `ActionRunnerTests` already proves the system works without a user. `ActionTelemetryTests` gains `Span_SignedInCaller_HasUserId` (`user.id` equals `Factory.AdminId`, and the metric tags do not contain it). `OpenApi_Operations_DocumentFrameworkErrorStatusesWithCodes` also expects 401 with `auth.required` and 403 with both other codes on every operation.

- [ ] **Step 2: Run them, expect failures**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~AuthorizationTests"`

- [ ] **Step 3: Implement**

- In each `*CoreAsync`, authorize right after the scope opens and before `ReadInputAsync`: system passes; no user gives `AuthRequired`; `LoadAsync` null gives `AuthRequired`; otherwise `Check`.
- `LoadAsync` projects the roles with `AsNoTracking`, so the user never enters `AggregateVersions`.
- Set `user.id` (constant `ActionTelemetry.TagUserId`) in `InstrumentAsync` when the caller has a user. Leave `ActionMetrics` unchanged.
- HTTP passes `CallerIdentity.From(http.User)`; MCP passes `CallerIdentity.From(request.User)`.
- `ActionErrorResponses.Always` gains the three auth errors. Add the two new codes to `AGENTS.md`.

- [ ] **Step 4: Run the filter again, then the fast suite.** Expected: PASS except the OpenAPI snapshot.

- [ ] **Step 5: Run `scripts/update-openapi.sh`, then `npm run gen:api` in `src/web`.** The diff must add only 401 and 403 responses.

- [ ] **Step 6: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.

- [ ] **Step 7: Commit** `feat(auth): check permission and scope in the action pipeline`

---

### Task 5: Previews and history belong to a user

**Files:**
- Modify: `src/AppTemplate.Api/Actions/Preview/PreviewToken.cs`, `ActionPipeline.cs`, `FrameworkErrors.cs`; `src/AppTemplate.Api/Data/HistoryEntry.cs`, `HistoryEntryConfiguration.cs`; `src/AppTemplate.Api/Features/History/GetHistory.cs`; the regenerated OpenAPI files
- Create by script: migration `AddHistoryUserId`
- Test: `PipelineTests.cs`, `PreviewTokenSignerTests.cs`, `HistoryRecordingTests.cs`, `HistoryPersistenceTests.cs`, `GetHistoryTests.cs`, `ActionRunnerTests.cs`

**Interfaces:**
- Consumes: `ActionContext.User`, `CurrentUser.Can`, `AuthForbidden.For` (Task 4); `ReadPermissionAttribute` (Task 2)
- Produces:
  - `PreviewTokenPayload` gains a last parameter `Guid? UserId`.
  - `HistoryEntry` gains `Guid? UserId`, as a constructor parameter after `client`. Nullable column, no foreign key.
  - `HistoryEntryDto` gains `Guid? UserId, string? UserName` after `Client`.
  - `GetHistory.Run` returns `OneOf<IReadOnlyList<HistoryEntryDto>, UnknownAggregateType, AuthForbidden>`.
  - `PreviewTokenMismatch` gets a factory `OtherUser()`: message "The preview was made by a different user.", suggestion "Request a new preview and execute that one.", details null.

- [ ] **Step 1: Write the failing tests**

| Test | Assertion |
|---|---|
| `Execute_OtherUsersToken_ReturnsTokenMismatch` (`PipelineTests`) | admin A previews, admin B executes: `preview.token_mismatch`, 409; the body contains neither user's id nor name |
| `Execute_OtherUsersTokenWithDifferentInput_StillReportsUser` | the user check comes first, right after the signature check |
| `Execute_TokenWithoutUser_ReturnsTokenMismatchForUser` | sign a payload with `UserId: null`, execute over HTTP |
| `Execute_SignedInUser_WritesUserIdOnRow` (`HistoryRecordingTests`, HTTP and MCP) | `row.UserId.ShouldBe(Factory.AdminId)` |
| `RunAsync_CreateNote_WritesNullUserId` (`ActionRunnerTests`) | null |
| `Query_EditedNote_ReturnsUserIdAndName` (`GetHistoryTests`) | `userName` is `test-admin` |
| `Query_InProcessRow_ReturnsNullUser` | both null |
| `Query_TypeCallerMayNotRead_ReturnsForbidden` with `[Covers("get_history", "auth.forbidden")]` | a viewer asks for `Note`: 403, `details.permission` is `notes.read` |
| `Query_OtherCasingOfForbiddenType_ReturnsForbidden` (theory: `user`, `USER`) | Review Focus 3; `details.permission` is `users.read` |
| `Query_UnknownTypeAsViewer_ListsKnownTypes` | `history.unknown_aggregate_type` |

- [ ] **Step 2: Run them, expect failures**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~History|FullyQualifiedName~PipelineTests"`

- [ ] **Step 3: Implement.** In `get_history`, find the entity type first, then read `[ReadPermission]` from its CLR type. A missing attribute passes null to `Can`, which means admin only. The system (`ctx.User` null) may read everything. Look the names up in one query over the page's distinct user ids.

- [ ] **Step 4: Run `scripts/add-migration.sh AddHistoryUserId`.** Expected: one nullable column per provider.

- [ ] **Step 5: Regenerate OpenAPI and the client, then run `scripts/verify.sh`.** Expected: `VERIFY OK`.

- [ ] **Step 6: Commit** `feat(auth): bind previews and history to the user`

---

### Task 6: Actions for users and roles

**Files:**
- Create in `src/AppTemplate.Api/Features/Users/`: `RegisterUser.cs`, `GrantRole.cs`, `RevokeRole.cs`, `ListUsers.cs`, `UserDto.cs`, `UserLookup.cs`, `UserValidators.cs`
- Create: `src/AppTemplate.Api/Data/UniqueViolation.cs`, `src/AppTemplate.Api/Auth/UserProvisioning.cs`
- Modify: `ActionPipeline.cs` (the `DbUpdateException` handler), `AuthSetup.cs` (register `UserProvisioning` as a singleton), the regenerated OpenAPI files
- Test: create in `tests/AppTemplate.Api.Tests/Features/Users/`: `RegisterUserTests.cs`, `GrantRoleTests.cs`, `RevokeRoleTests.cs`, `ListUsersTests.cs`; `tests/AppTemplate.Api.Tests/Auth/UserProvisioningTests.cs`; `tests/AppTemplate.Api.PostgresTests/UserConcurrencyTests.cs`

**Interfaces:**
- Consumes: `User` (Task 1), `ActionRunner`
- Produces:

```csharp
public sealed record RegisterUserInput(string Name, string Issuer, string Subject);   // register_user, users.manage
public sealed record GrantRoleInput(Guid UserId, Role Role);                          // grant_role, users.manage
public sealed record RevokeRoleInput(Guid UserId, Role Role);                         // revoke_role, users.manage, Destructive
public sealed record ListUsersInput;                                                  // list_users, users.read, ordered by name
public sealed record UserDto(Guid Id, string Name, IReadOnlyList<Role> Roles);        // result of all three mutations; roles sorted

internal static class UniqueViolation { public static bool Is(DbUpdateException e); }

public sealed record ProvisionedUser(UserId Id, bool Created);
public sealed class UserProvisioning
{
    public Task<OneOf<ProvisionedUser, AppError>> EnsureAsync(string issuer, string subject, string name, string reason, CancellationToken ct);
}
```

- [ ] **Step 1: Write the failing feature tests.** Follow `RenameProjectTests` for shape and `[Covers]`.

| Action | Cases |
|---|---|
| `register_user` | HappyPath: result has no roles, history has `user.registered` whose payload holds only `userId`. `user.login_taken`: `details.existingUserId`. `validation.failed`: empty name gives field code `user_name.empty`. Stale: the same login is registered between preview and execute; reason `domain_error` |
| `grant_role` | HappyPath: adds to existing roles. `user.not_found`. `validation.failed`: empty `userId`, and role `99` as a number. Stale: another role was granted in between; reason `version_changed`. Held role: empty `changes`, warning `user.unchanged` |
| `revoke_role` | HappyPath. `user.not_found`. `user.last_admin`: revoking `test-admin`'s admin. Succeeds once a second admin exists. `validation.failed`. Stale. Role not held: warning `user.unchanged` |
| `list_users` | HappyPath: ordered by name, with roles as `["admin"]`. A viewer gets `auth.forbidden` |

Also `RoleEvents_AreNotWebhookEvents`: `list_webhook_events` contains no name starting with `user.`.

- [ ] **Step 2: Run them, expect failures**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Features.Users"`

- [ ] **Step 3: Implement the four operations.** `RevokeRole.Apply` loads whether another admin exists with an untracked query and passes it to `User.RevokeRole`. Rerun. Expected: PASS.

- [ ] **Step 4: Write the failing provisioning and concurrency tests**

- `EnsureAsync_NewLogin_CreatesUserOnce`: the first call has `Created` true, the second false with the same id; the history row has channel `in_process` and the given reason.
- `EnsureAsync_InvalidName_ReturnsValidationFailed`.
- Postgres `RegisterUser_SameLoginInParallel_OneWinsOneIsStale`: two tokens from two previews, executed together. One success and one `preview.stale` with `details.reason` `concurrent_write` or `domain_error`; exactly one login row.
- Postgres `GrantRole_SameRoleInParallel_OneWinsOneIsStale` (Review Focus 2): the loser gets `preview.stale`, not 500; one `UserRoles` row and one `user.role_granted` history row.
- Postgres `EnsureAsync_SameLoginInParallel_BothReturnOneUser`: eight parallel calls, one distinct id.

- [ ] **Step 5: Implement**

- `UniqueViolation.Is`: the inner exception is `PostgresException` with `SqlState` `23505`, or `SqliteException` with `SqliteExtendedErrorCode` 2067 or 1555.
- Pipeline: keep the already-executed check first; then `UniqueViolation.Is(e)` returns `Stale(action, StaleReasons.ConcurrentWrite, null)`; otherwise rethrow. Update the comment there.
- `EnsureAsync`: look the login up; when absent run `register_user`; on `user.login_taken` or `preview.stale` start again, at most three times; return any other error.

- [ ] **Step 6: Regenerate OpenAPI and the client, then run `scripts/verify.sh`.** Expected: `VERIFY OK`, Postgres tests included.

- [ ] **Step 7: Commit** `feat(users): manage users and roles through actions`

---

### Task 7: `tools/list` shows what the caller may use

**Files:**
- Modify: `src/AppTemplate.Api/Mcp/McpSetup.cs`, `McpToolFactory.cs`, `McpInstructions.cs`
- Test: create `tests/AppTemplate.Api.Tests/Mcp/McpAuthorizationTests.cs`

**Interfaces:**
- Consumes: `CallerAuthorization.LoadAsync`, `CallerAuthorization.Check` (Task 4)
- Produces: `McpToolFactory.Build(IEnumerable<ActionDescriptor> actions, JsonSerializerOptions json)`

- [ ] **Step 1: Write the failing tests**

- `ListTools_Viewer_OnlyPermittedTools`: contains `get_history`; contains none of `fixture_list_notes`, `fixture_create_note`, `preview_fixture_create_note`, `list_users`, `grant_role`.
- `ListTools_AdminWithReadScope_OnlyQueries`: non-empty, and every tool has `ReadOnlyHint` true and no `preview_` prefix.
- `ListTools_UserNotInDatabase_IsEmpty`.
- `CallTool_HiddenTool_ReturnsForbiddenNotNotFound`: a viewer calls `fixture_create_note`.
- `CallTool_UnknownTool_StillReturnsNotFound`.
- `Instructions_ExplainAuthCodes`: the text contains all three codes.

The existing `ListTools_Registry_ExactlyOneEntryPerToolName` covers an administrator with both scopes.

- [ ] **Step 2: Run them, expect failures**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~McpAuthorizationTests"`

- [ ] **Step 3: Implement.** Open a DI scope for the database read, keep `registry.All.Where(a => CallerAuthorization.Check(a, user) is null)`, and pass that to `Build`. Add this paragraph to `McpInstructions`:

```text
tools/list shows only the tools your user and scopes allow. auth.required means the call has no signed-in
user. auth.forbidden means the user's roles lack a permission: tell the user which one (details.permission)
and that an administrator can grant a role. auth.insufficient_scope means this connection lacks a scope
(details.requiredScope): reconnecting with it helps, retrying does not.
```

- [ ] **Step 4: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.

- [ ] **Step 5: Commit** `feat(mcp): list only the tools the caller may use`

---

### Task 8: Session endpoints and the provider seam

**Files:**
- Create in `src/AppTemplate.Api/Auth/`: `IAuthProvider.cs`, `AuthEndpoints.cs`, `LocalPath.cs`
- Modify: `AuthSetup.cs`, `Program.cs` (`app.MapAppAuth()` after `MapActions()`), the regenerated OpenAPI files
- Test: create in `tests/AppTemplate.Api.Tests/Auth/`: `SessionTests.cs`, `LocalPathTests.cs`, `AuthStartupTests.cs`

**Interfaces:**
- Consumes: `CallerIdentity.From`, `CallerAuthorization.LoadAsync`, `KnownPermissions.From`, `AppPrincipal.ForSession`
- Produces:

```csharp
/// Registered by the active provider; absent when none is configured.
public interface IAuthProvider
{
    string Name { get; }                                              // "dev"
    Task<IResult> SignInAsync(HttpContext http, string returnUrl);    // returnUrl is already a safe local path
}

public sealed record SessionResponse(string? Provider, SessionUser? User);
public sealed record SessionUser(Guid Id, string Name, IReadOnlyList<Role> Roles, IReadOnlyList<string> Permissions);

public static class LocalPath { public static string OrRoot(string? returnUrl); }
public static class AuthEndpoints { public static IEndpointRouteBuilder MapAppAuth(this IEndpointRouteBuilder app); }
```

- [ ] **Step 1: Write the failing tests**

`LocalPathTests.OrRoot` (theory):

| Input | Result |
|---|---|
| `/projects/1?tab=a` | unchanged |
| null, `""`, `projects`, `~/x`, `//evil.example`, `https://evil.example`, `/\evil.example`, `"/\t/evil.example"`, `"/\n/evil.example"` | `/` |

`SessionTests`:
- `Get_Anonymous_ReturnsNullUserAndProvider`: 200, both null, `Cache-Control: no-store`.
- `Get_Admin_ReturnsEveryKnownPermission`: contains `users.manage` and `history.read`; `roles` is `["admin"]`.
- `Get_Viewer_ReturnsOnlyViewerPermissions`: contains `history.read`, not `users.read`.
- `Get_UserNotInDatabase_ReturnsNullUser` (Review Focus 1).
- `SignOut_Post_Returns204AndExpiresCookie`.
- `SignIn_NoProvider_ReturnsNotFound`: `request.not_found`.

`AuthStartupTests`, with `WebApplicationFactory<Program>` configured like `DatabaseRegistrationTests`:
- `Start_ProductionWithoutProvider_Fails`: `Should.Throw<InvalidOperationException>(() => factory.Services)`, message contains `Auth:Provider`.
- `Start_UnknownProvider_FailsNamingIt`: `Auth:Provider` is `Okta`; the message contains `Okta`.
- `Start_TestingWithoutProvider_Starts`.

- [ ] **Step 2: Run them, expect failures**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Api.Tests.Auth"`

- [ ] **Step 3: Implement**

- `LocalPath.OrRoot`: starts with `/`, `RedirectHttpResult.IsLocalUrl` is true, and no control character or backslash anywhere.
- `AddAppAuth` reads `builder.Configuration["Auth:Provider"]` while `Program.cs` runs, so tests set it with `UseSetting` (`HostSettings`). Empty outside Development and Testing: throw "Auth:Provider is not set. Outside Development the app needs a sign-in provider." Unknown value: throw, naming it.
- All three routes `AllowAnonymous()`. `session` is `WithName("get_session")`, `sign-out` is `WithName("sign_out")`, `sign-in` is `ExcludeFromDescription()`.

- [ ] **Step 4: Regenerate OpenAPI and the client, then run `scripts/verify.sh`.** Expected: two new paths in the snapshot; `VERIFY OK`.

- [ ] **Step 5: Commit** `feat(auth): add session, sign-in and sign-out endpoints`

---

### Task 9: The dev provider

**Files:**
- Create in `src/AppTemplate.Api/Auth/Dev/`: `DevAuthSetup.cs`, `DevAuthProvider.cs`, `DevAuthHandler.cs`, `DevInput.cs`, `DevUsers.cs`, `DevSignInPage.cs`
- Modify: `AuthSetup.cs`, `src/AppTemplate.Api/appsettings.Development.json` (`"Auth": { "Provider": "Dev" }`)
- Test: create in `tests/AppTemplate.Api.Tests/Auth/Dev/`: `DevTestBase.cs`, `DevSignInTests.cs`, `DevHeaderTests.cs`, `DevGuardTests.cs`

**Interfaces:**
- Consumes: `IAuthProvider`, `LocalPath` (Task 8); `UserProvisioning`, `grant_role`, `revoke_role` (Task 6); `RequestSchemeOptions` (Task 3)
- Produces (internal): `DevUsers.SignInAsync(string username, IReadOnlySet<Role>? roles, CancellationToken ct)` and `DevUsers.EnsureAgentAsync(CancellationToken ct)`, both returning `Task<OneOf<UserId, AppError>>`
- `DevTestBase` builds `new ApiFactory(includeFixtures: false, testSignIn: false, environment: "Development")`. Without fixtures, `Program.cs`'s own `Migrate()` works on SQLite and the factory's second migration does nothing. Its client handles cookies and does not follow redirects.

- [ ] **Step 1: Write the failing guard tests** in `DevGuardTests`

- `Start_DevInProduction_Fails` and `Start_DevInTesting_Fails`: the message names `Auth:Provider` and `Development`.
- `SignInPage_WithoutDev_DoesNotExist`: in Testing, GET gives `request.not_found`; a form POST gives 404 or 405 and no `Set-Cookie`.
- `DevHeaders_WithoutDev_AreIgnored`: `/mcp` and `/api` with `X-Dev-User: alice` give 401, and no user is created.
- `AppSettings_OnlyDevelopment_NamesDevProvider`: read both files; only the Development file has `Auth:Provider`.

- [ ] **Step 2: Write the failing form tests** in `DevSignInTests`

| Test | Assertion |
|---|---|
| `Get_SignIn_ShowsFormWithAdminDefault` | `text/html`; value `admin`; Admin checked; text "Dev sign-in. No password: development only." |
| `Post_NewUser_CreatesUserRolesAndCookie` | `Alice ` with Member and Viewer: 302 to `returnUrl`; session shows `alice` with exactly those roles; `Set-Cookie` has `httponly` and `samesite=lax` |
| `Post_OverHttps_CookieIsSecure` | base address `https://localhost` |
| `Post_SameUserOtherRoles_ReplacesRoles` | `ALICE` with Viewer: same user id, roles exactly `["viewer"]` |
| `Post_NoRoles_SignsInWithoutAccess` | session `roles` and `permissions` are empty |
| `Post_AdminAgainAsViewer_IsAllowed` | `dev-agent` keeps the last-admin rule satisfied |
| `Post_InvalidUsername_ShowsFormAgain` (theory: `""`, 101 characters, `dev-agent`) | 400, HTML, no cookie |
| `Post_MarkupInUsernameOrReturnUrl_IsEncoded` (Review Focus 5) | the body does not contain `<script>` |
| `Post_EvilReturnUrl_RedirectsToRoot` (theory: `//evil.example`, `https://evil.example`, `/\evil.example`) | `Location` is `/` |
| `Post_EvilOrigin_Returns403` | `request.forbidden_origin` |
| `History_RoleChange_HasDevReason` | rows have reason `Dev sign-in`, channel `in_process`, null `userId` |
| `Post_NewUser_LogsNoUsername` | no log line at Information or above contains `zz-secret-name`; capture logs as `WebhookLoggingTests` does |
| `Cookie_AfterEightIdleHours_IsSignedOut` | advance `Factory.Time` by 8 h 1 min; session user is null |

- [ ] **Step 3: Write the failing header tests** in `DevHeaderTests`, using `list_users` (admin only) and `get_history`

| Request | Result |
|---|---|
| `/mcp`, no headers | runs as `dev-agent`; `grant_role` is listed |
| `/api`, no headers | 401 `auth.required` |
| `X-Dev-User: alice` on `/api`, new user | succeeds as admin |
| `X-Dev-User: alice`, `X-Dev-Roles: Member,VIEWER` | `auth.forbidden` with `details.roles` `["member","viewer"]` |
| same user, later without `X-Dev-Roles` | roles unchanged |
| `X-Dev-Roles` present but empty | no roles |
| `/mcp`, `X-Dev-Scope: app.read` | only queries are listed, as `dev-agent` |
| unknown role, unknown scope, `X-Dev-User: dev-agent`, empty or repeated `X-Dev-User`, `X-Dev-Roles` without user, `X-Dev-Scope` without user on `/api` | 400 `request.malformed`; `details.path` is the header's name |
| `/mcp` with `Origin: http://evil.example` | `request.forbidden_origin`, and no `dev-agent` user was created |
| cookie for `bob` plus `X-Dev-User: alice` | the header wins |

Also `DevAgent_AdminRemoved_IsRepairedOnNextCall`, and `SignInAsync_InParallel_CreatesOneUser`: ten parallel calls to `DevUsers.SignInAsync("alice", null, ct)` all return the same id. Call the service, not HTTP: every context in the fast suite shares one SQLite connection, and only the service serializes its work.

- [ ] **Step 4: Run the folder, expect failures**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Auth.Dev"`

- [ ] **Step 5: Implement**

- `AddAppAuth`: value `Dev` (ignoring case) outside Development throws "Auth:Provider is 'Dev', which is allowed only in the Development environment." Otherwise it calls `AddDevAuth`, the only place that registers dev services, scheme and selector. The form's POST route is mapped only when `DevAuthProvider` is registered.
- The selector picks the dev scheme when any `X-Dev-*` header is present, or when the path is `/mcp` and no session cookie is sent.
- `DevAuthHandler`: a bad header fails authentication and keeps the `RequestMalformed`; `HandleChallengeAsync` writes it through `AppErrorProblemDetails`, otherwise it sets 401.
- `DevUsers`: one `SemaphoreSlim(1, 1)` around all work, since Development is a single process. Order: ensure `dev-agent` exists with admin; provision with issuer `dev` and subject = username; grant missing roles, then revoke extra ones. `roles` null means leave them alone, except that a newly created user gets `admin`.
- `DevInput` holds parsing only: username trimmed and lowercased, 1 to 100 characters, not `dev-agent`; roles split on commas, ignoring case; scopes split on spaces or commas.
- Read the form with `http.Request.ReadFormAsync(ct)` from a handler that takes only `HttpContext`, so no antiforgery metadata is added. Build the page with `HtmlEncoder.Default` on every value.

- [ ] **Step 6: Run the filter again.** Expected: PASS.

- [ ] **Step 7: Run the app and check both entry points by hand**

Run `dotnet run --project src/AppTemplate.AppHost` in the background, wait for `/health`, then:

```bash
curl -s http://localhost:5180/api/auth/session
curl -s -X POST http://localhost:5180/api/queries/list_users -H 'Content-Type: application/json' -H 'X-Dev-User: alice' -d '{}'
```

Expected: `{"provider":"dev","user":null}`, then a list holding `alice` and `dev-agent`. Stop the AppHost.

- [ ] **Step 8: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.

- [ ] **Step 9: Commit** `feat(auth): add the dev sign-in for local development`

---

### Task 10: The web app follows the session

Read `skill:frontend-feature` first. The web app has no component tests, so this task ends with a check in the running app.

**Files:**
- Create: `src/web/src/api/session.ts`, `src/web/src/lib/session-context.ts`, `src/web/src/components/session-gate.tsx`, `src/web/src/components/require-permission.tsx`, `src/web/src/pages/users-page.tsx`
- Modify: `src/web/src/api/actions.ts`, `main.tsx`, `App.tsx`, `components/history-button.tsx`, `components/history-panel.tsx`, `pages/projects-page.tsx`, `pages/project-detail-page.tsx`, `pages/webhooks-page.tsx`

**Interfaces:**
- Consumes: `GET /api/auth/session`, `POST /api/auth/sign-out`, the `list_users`, `grant_role`, `revoke_role` operations, `userId` and `userName` on history entries
- Produces:

```ts
// api/session.ts
export type Session = components['schemas']['SessionResponse']
export function fetchSession(): Promise<Session>
export function redirectToSignIn(): void        // /api/auth/sign-in?returnUrl=<current path and query>; only the first call navigates
export function signOut(): Promise<void>        // then loads "/"
// lib/session-context.ts
export function useSession(): { provider: string | null; user: SessionUser }
export function useCan(): (permission: string) => boolean
// components
<SessionGate>…</SessionGate>
<RequirePermission permission="users.read">…</RequirePermission>
```

- [ ] **Step 1: Add the session layer.** Query key `['session']`, so `PreviewConfirmDialog`'s refetch also refreshes the user's own permissions. `SessionGate` has five states:

| State | Shows |
|---|---|
| loading | "Loading…" |
| request failed | the error and a "Try again" button; never a redirect, which would loop while the Api is down |
| no user, provider set | calls `redirectToSignIn()` |
| no user, no provider | "No sign-in provider is configured. Set Auth:Provider." |
| user | the app |

`post()` in `actions.ts` calls `redirectToSignIn()` when the problem's code is `auth.required`, and still returns the problem.

- [ ] **Step 2: Update the header in `App.tsx`:** user name, a "Dev sign-in" `Badge` when `provider` is `dev`, a "Sign out" button, and links only for permitted pages. A user with no roles sees "You have no access yet. Ask an administrator for a role." instead of the page.

- [ ] **Step 3: Hide what the user may not do**

| Element | Permission |
|---|---|
| Create, rename, archive, add task, complete task | `projects.write` |
| Webhooks link and page | `webhooks.read` |
| Create and delete webhook | `webhooks.manage` |
| `WebhookDeliveriesButton` | `outbox.read` |
| `HistoryButton` (inside the component) | `history.read` |
| Users link and page | `users.read` |
| Grant and revoke | `users.manage` |

`RequirePermission` shows "You do not have access to this page." on a direct visit. Remove the "Not access-controlled" comment in `webhooks-page.tsx`.

- [ ] **Step 4: Show who did it in `history-panel.tsx`:** `userName` when present; "System" for `in_process` without a user; nothing for other rows without a user, which are older than this change.

- [ ] **Step 5: Add `/admin/users`:** a `<DataTable>` with the name, one column per role holding a "Grant" or "Revoke" button in a `<PreviewConfirmDialog>` (revoke is destructive), and `<HistoryButton aggregateType="User">`.

- [ ] **Step 6: Run `npm run typecheck && npm run lint && npm run build` in `src/web`.** Expected: exit 0.

- [ ] **Step 7: Check in the running app** (AppHost, then the Vite URL)

1. Opening `/projects/<id>` signed out leads to the form, and signing in returns to that page.
2. As `admin`: every link shows; grant `member` to a user and see your own name in that user's history.
3. As a viewer: no write buttons and no admin links; `/admin/users` shows the no-access text.
4. With no roles ticked: the "no access yet" text.
5. Sign out leads back to the form.

Record the result of each in the commit body. If no browser is available, say so; do not claim the check.

- [ ] **Step 8: Run `scripts/verify.sh`, then commit** `feat(web): sign in, hide by permission and manage users`

---

### Task 11: Docs, skills and the example-free template

**Files:**
- Modify: `AGENTS.md`, `README.md` (line 40), `.claude/rules/architecture.md`, `.claude/rules/error-handling.md`, and `SKILL.md` in `.claude/skills/` for `add-action`, `add-aggregate`, `tdd`, `change-action-contract`, `frontend-feature`, `investigate`, `remove-example`
- Modify: the spec's status line, to "approved and implemented"

- [ ] **Step 1: Update `AGENTS.md`**

- New "Auth" section after "Preview protocol": provider answers who, the app answers what; permission on every action; roles and the table in `src/AppTemplate.Api/Auth/RolePermissions.cs`; scopes; `[ReadPermission]`; the three error codes; the system caller; how to add a role; the dev sign-in with its headers and the `dev-agent` user; the guards.
- Golden rule 1: `Permission` is required. Golden rule 8 or the aggregate steps: every root has `[ReadPermission]`.
- Architecture map: `Users/`, `Auth/`, `Features/Users/`. Preview protocol: a token works only for the user who previewed. History: `userId`, `userName`. Tests: `SignInAs`, `SignOut`, `CreateUser`, `SetRoles`.
- Security: replace "Auth is deferred in v1" (line 149) and the same claim in the webhooks bullet (148) and the kit table (217). State that the app does not start outside Development until a real provider exists, that anyone who can reach a development instance is an administrator, and that production must start with an empty database.

- [ ] **Step 2: Update the rules, README and skills**

- `architecture.md`: the sample `[Action]` shows `Permission`. `error-handling.md`: add `Unauthenticated` to the `ErrorKind` list.
- `add-action` and `add-aggregate`: choose the permission, and decide which roles get it. `tdd`: the sign-in helpers; the `auth.*` codes need no `[Covers]`. `change-action-contract`: a changed permission changes who can call the tool. `frontend-feature`: `useCan` and `RequirePermission`. `investigate`: start with `auth.*`, then `user.id` on the span.
- `remove-example`: new rows for Users and Auth (keep); a step that removes `projects.read` and `projects.write` from `RolePermissions.cs`; the framework tables now include `Users`, `UserLogins` and `UserRoles`; 17 OpenAPI paths remain (the eight listed today, seven for users, two for auth); the kept routes, header and imports in `main.tsx` and `App.tsx`.

- [ ] **Step 3: Prove the template still works without the example**

Commit Steps 1 and 2 as `docs: describe auth, roles and the dev sign-in`. Then clone the branch into the scratchpad with `git clone`, follow `remove-example` exactly in the clone, and run `scripts/verify.sh` there.

Expected: `VERIFY OK`. Where a step of the skill is wrong, fix the skill in this branch and repeat that step. Where a framework test needs Projects, fix the test here.

- [ ] **Step 4: Check that no stale claim is left**

Run: `git grep -nE "Auth is deferred|auth is deferred|Not access-controlled|has no access control" -- AGENTS.md README.md .claude src || true`
Expected: no output.

- [ ] **Step 5: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.

- [ ] **Step 6: Commit** any fixes from Steps 3 and 4 as `docs(skills): keep remove-example working with auth`
