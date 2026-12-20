# Auth foundation: design

Date: 2026-12-18. Status: approved and implemented.

## Intent

Every call to the app has a known user, every action states which permission it needs, and the app's own database says who has which role. Local development needs no login server: you type a username, pick roles and you are in.

This is the first of two pieces of work:

1. **This spec.** Current user, permissions, roles in the database, and the dev sign-in.
2. **Later spec.** Real sign-in over OpenID Connect, with presets for Keycloak, WorkOS and Entra ID, and OAuth for MCP agents.

The split rule behind both: **the provider answers "who is this?"; the app answers "what may they do?"**. So the template can swap providers without touching permissions, and permissions can be built and tested before any provider exists.

## Decisions by the user

- Auth provider is chosen per app by configuration: Keycloak, WorkOS or Entra ID (2026-12-18).
- One organisation per app for now. No organisation ids.
- A user can have many roles.
- Local development uses a fake provider: type a username and roles, default `Admin`, no password.

Points marked **(my call)** were not discussed in detail. Check those while reading.

## Goals

- `ActionPipeline` refuses a call without a user, and a call whose user or agent lacks the needed permission, on preview, execute and query. HTTP and MCP share the check.
- An action without a declared permission fails startup.
- A preview can be executed only by the user who requested it.
- Every history row says which user made the change.
- Roles are changed through actions, so they get preview, confirmation and history.
- A changed role applies on the next call, not at the next sign-in.
- `tools/list` shows an agent only the tools its user and scopes allow.
- The dev sign-in is the Development default and cannot run in production.
- Adding a real provider later changes no action, no permission and no page in the web app.

## Non-goals

- Real sign-in, OAuth, agent registration, tokens, `WWW-Authenticate` and protected resource metadata. All of it is in the later spec.
- API keys and service accounts.
- Custom roles edited at runtime. Roles and what they allow are code.
- Several organisations in one app.
- Generic per-record access lists. An action can read the current user and apply its own rule, such as "only the owner", but this spec adds no such rule.
- Disabling or deleting users. A user without roles can do nothing, which covers the need for now (my call).
- Linking one user to a second provider login. The table allows it; no action does it yet.

## Anti-goals

These would make the work a failure even if it technically runs:

- **Any way to reach the dev sign-in outside Development.**
- **An unprotected action.** Forgetting the permission must stop the app from starting, not leave a hole.
- **A check that only HTTP or only MCP has.**
- **Provider details in features or in the web app.**
- **Roles read from a provider token or the cookie.** The database is the only source.

## Constraints

- The golden rules in `AGENTS.md` hold. In particular, users and roles change only through actions (rule 10).
- No new NuGet package is needed: cookie authentication ships with ASP.NET Core.
- The MCP transport is stateless, so every MCP request is authenticated on its own.
- `feat/business-rules` is not merged and changes the same files (`ActionPipeline`, `ActionRegistry`, `get_history`). Whichever lands second must give `list_rules` and `check_rules` a permission, and `check_rules` the same per-type read check as `get_history` (§7).

**Consequence to accept:** after this piece, the app does not start outside Development and the test host, because no real provider exists yet. `AGENTS.md` already forbids exposing the app today, so nothing supported is lost, but the template cannot be deployed until the later spec is built.

## Approaches considered

**A. Check permissions in `ActionPipeline`; roles in the app's database.** Chosen.
- For: one check covers HTTP, MCP and every phase. The permission sits on the action, next to its name. The outcome lands on the action's span and metrics. Role changes get preview and history for free.
- Against: each call costs one extra small query to read the user's roles.

**B. ASP.NET Core authorization policies on the endpoints.** Rejected. MCP has one endpoint for all tools, so a policy there cannot tell tools apart. The MCP SDK's own `[Authorize]` filters work on SDK tool classes, and this app builds its tools from the registry. We would end up with two checks.

**C. Roles in the provider, read from the token.** Rejected. Each provider models roles differently, which would undo the swappable design. A removed role would stay valid until the token expires. WorkOS also gives every self-registered agent all default scopes, [even beyond the user's permissions](https://workos.com/docs/authkit/connect/token-claims), so the app must check the user anyway.

## The design

### 1. How a call flows

```
request ──> origin check ──> authentication ──> endpoint ──> ActionPipeline
                             (cookie or dev)                  1. who: user id + scopes
                                                              2. load roles from the DB
                                                              3. permission and scope check
                                                              4. input, preview token, load, apply, save
```

- Authentication gives a `ClaimsPrincipal` with two facts only: the app's **user id** and the **scopes**. No roles.
- `/api` (except the paths in §8) and `/mcp` require an authenticated user at the endpoint, so an anonymous call gets HTTP `401`, also on `/mcp`. The pipeline checks again, so a new entry point that forgets this still fails closed.
- The origin check must run **before** authentication. The dev agent default (§9) relies on it to stop web pages from calling a local `/mcp`.
- The permission check is the first step inside the instrumented phase, before the input is read. A refused caller therefore learns nothing from validation messages, and the refusal is counted as the action's outcome.

### 2. The caller

`ActionCaller` gains the user. Preview and query take it too; today only execute does.

```csharp
public sealed record ActionCaller(string Channel, string? Client, CallerIdentity? User);
public sealed record CallerIdentity(UserId UserId, IReadOnlySet<string> Scopes);
```

- `http` and `mcp` callers must have a user. Without one, the result is `auth.required`.
- **The system** is a separate, explicit caller for `ActionRunner`: channel `in_process`, no user, all permissions. Scheduled jobs, imports and event handlers run as the system. Only this caller skips the check; a missing user on any other channel never does.
- `ActionContext` exposes `User`: id, roles and effective permissions, or null for the system. Handlers use it for rules about the current user.

### 3. Permissions on actions

```csharp
[Action("rename_project", "Rename an active project. …", Permission = "projects.write")]
[Query("get_project", "Get one project with its tasks.", Permission = "projects.read")]
```

- A permission is a lowercase string, `^[a-z_]+\.[a-z_]+$`, named `<area>.<verb>`. It is written as a literal on the action, like the action's name. There is no separate constants file (my call).
- `ActionRegistry` reports a missing or malformed permission as a violation, so the app does not start.
- The list of permissions is whatever the registered actions and `[ReadPermission]` attributes (§7) declare.

| Permission | Actions |
|---|---|
| `projects.read` | `get_project`, `list_projects` |
| `projects.write` | `create_project`, `rename_project`, `archive_project`, `add_task`, `complete_task` |
| `webhooks.read` | `list_webhook_subscriptions`, `list_webhook_events` |
| `webhooks.manage` | `create_webhook_subscription`, `delete_webhook_subscription` |
| `outbox.read` | `list_outbox_deliveries` |
| `history.read` | `get_history` (plus the check in §7) |
| `users.read` | `list_users` |
| `users.manage` | `register_user`, `grant_role`, `revoke_role` |

### 4. Roles and scopes

**Roles** say what a user may do. They are an enum in the domain, with one code table in the Api that maps each role to permissions:

| Role | Permissions |
|---|---|
| `admin` | All, including any added later |
| `member` | `projects.read`, `projects.write`, `history.read` |
| `viewer` | `projects.read`, `history.read` |

A user's permissions are the union of all their roles. Adding a role means one enum member and one table row. A test fails if the table names a permission that no action uses, or if a role has no row.

**Scopes** limit what an agent may do on the user's behalf:

| Scope | Allows |
|---|---|
| `app.read` | Queries |
| `app.write` | Previews and executes, and everything in `app.read` (my call) |

A preview needs `app.write` although it saves nothing: an agent that cannot execute has no use for it (my call). Web sessions always have both scopes.

**The check:** the user's roles must grant the action's permission **and** the caller's scopes must allow its kind.

Roles are read from the database in every phase, untracked. They must not enter the change tracker: a tracked user would join the preview's aggregate versions and make unrelated previews stale.

### 5. Errors

| Code | Status | When | `details` |
|---|---|---|---|
| `auth.required` | 401 | No user, or a session whose user no longer exists | none |
| `auth.forbidden` | 403 | The roles do not grant the permission | `permission`, `roles` |
| `auth.insufficient_scope` | 403 | The agent's scopes do not allow the call | `requiredScope`, `scopes` |

- `ErrorKind` gains `Unauthenticated`, mapped to 401.
- These are framework errors, so actions do not declare them and need no `[Covers]` for them. The one exception is `get_history` (§7).
- `ProblemDetailsSetup` maps a bare framework 401 to `auth.required`. Today any status other than 404 becomes `request.malformed`.
- Nothing under `/api` or `/mcp` ever answers with a redirect to a login page.
- Suggestions name the next step, for example: "Ask an administrator to grant a role with 'projects.write'. list_users shows who has the admin role." The second sentence appears only when the caller may call `list_users`.
- OpenAPI lists the three codes on every action and query. The snapshot and the web client are regenerated.

### 6. Previews belong to a user

`PreviewTokenPayload` gains the user id, null for the system. Execute compares it with the caller right after the signature check.

- A different user gets `preview.token_mismatch`. The message says the preview was made by a different user, without naming either one. The suggestion is to request a new preview.
- Roles and scopes are not in the token. Execute checks them again, so a role removed after the preview blocks the execute with `auth.forbidden`.
- Tokens issued before the deploy carry no user and fail the same way. They live 300 seconds, so no migration is needed.

### 7. History

- `History` gains a nullable `UserId`. Null means the system, or a row from before this change. Rows store the id, not the name, so history does not collect names.
- `get_history` returns `userId` and `userName`. The name is looked up when reading, so it is the current one.
- The history panel in the web app shows the name, or "System" for `in_process` rows without a user.

**Who may read which history.** `get_history` reaches every aggregate, so `history.read` alone would show a viewer the role changes and webhook URLs. Each aggregate root therefore names the permission that reading it needs (my call):

```csharp
[ReadPermission("projects.read")]
public sealed class Project : AggregateRoot<ProjectId>
```

- `get_history` requires `history.read` and the type's read permission. Otherwise it returns `auth.forbidden`, declared on the query and covered by a test.
- `WebhookSubscription` uses `webhooks.read`; `User` uses `users.read`. In the shipped roles only `admin` has those.
- An architecture test requires the attribute on every aggregate root. At runtime, a type without it is readable by `admin` only.
- `history.unknown_aggregate_type` keeps listing all type names. They are not secret: they are in the docs and in OpenAPI.

### 8. Sign-in, sign-out and session

The web app knows no provider. It sends the browser to one address, and the active provider takes over from there.

| Endpoint | Access | Purpose |
|---|---|---|
| `GET /api/auth/session` | anonymous | `{ provider, user }`; `user` is null or `{ id, name, roles, permissions }` |
| `GET /api/auth/sign-in?returnUrl=…` | anonymous | Starts sign-in with the active provider |
| `POST /api/auth/sign-out` | anonymous | Clears the cookie |

- These are framework endpoints, not actions, like `/health`. `AGENTS.md` rule 5 still bans hand-written endpoints for actions.
- `session` and `sign-out` are in OpenAPI. `sign-in` is a page, so it is not.
- `returnUrl` accepts only a local path. Anything else becomes `/`.
- **Cookie:** HttpOnly, `SameSite=Lax`, `Secure` on https, 8 hours sliding. It holds the user id only. The existing origin check, POST-only actions and `SameSite` together cover cross-site request forgery, so no extra token is added.
- A cookie whose user is not in the database, for example after a database reset, counts as signed out.
- `/health`, `/openapi`, static files and the app shell stay public. They hold no business data.

### 9. The dev provider

Active when `Auth:Provider` is `Dev`, which is set only in `appsettings.Development.json`.

**In the browser.** `GET /api/auth/sign-in` returns a plain page rendered by the Api:

```
  Dev sign-in. No password: development only.

  Username  [ admin            ]
  Roles     [x] Admin  [ ] Member  [ ] Viewer
            [ Sign in ]
```

The page comes from the Api, not from React, so the production web bundle contains no dev sign-in code and the web app already follows the redirect that a real provider needs.

**For agents.** A call to `/mcp` without credentials runs as the user `dev-agent` with `admin` and both scopes, so the current `.mcp.json` keeps working. Optional headers, on `/mcp` and `/api`:

| Header | Meaning |
|---|---|
| `X-Dev-User: alice` | Act as this user, created on first use |
| `X-Dev-Roles: Member,Viewer` | Set exactly these roles, ignoring case; needs `X-Dev-User` |
| `X-Dev-Scope: app.read` | Limit this request's scopes; default both |

- `/api` without a header or cookie is not signed in, so the web app shows the real flow.
- A malformed header, an unknown role or `X-Dev-Roles` without `X-Dev-User` returns `request.malformed` naming the header.

**Only the sign-in is fake.** The dev provider creates real users and sets real roles by calling `register_user`, `grant_role` and `revoke_role` through `ActionRunner`, with the reason "Dev sign-in". Everything after that is the production path.

- Usernames are trimmed and lowercased: `Alice` and `alice` are one user.
- The form sets exactly the ticked roles. Headers change roles only when `X-Dev-Roles` is present. A new user without stated roles gets `admin`.
- No roles ticked is allowed: it shows what a user without access sees.
- `dev-agent` is reserved. It always exists and always has `admin`; the provider creates or repairs it before changing anyone else's roles. Otherwise, signing in again as a viewer could hit the last-admin rule (§10). The form and `X-Dev-User` refuse the name.
- Parallel first calls for the same new user must not fail. The loser of the race reads the winner's row.

**Guards:**

1. The app refuses to start when `Auth:Provider` is `Dev` and the environment is not Development.
2. The app refuses to start outside Development and Testing when no provider is configured. The message names the setting.
3. The dev page, its form handler and the header handling are registered only when `Dev` is active. Elsewhere they do not exist, rather than being switched off.
4. The web app shows a "Dev sign-in" badge while `provider` is `dev`.

Anyone who can reach a development instance is an administrator. That matches today's app, which has no auth. A localhost-only check would add nothing: behind the Vite proxy, every request already looks local.

### 10. Users in the database

`User` is an aggregate in `src/AppTemplate.Domain/Users/`. It is framework code, so `skill:remove-example` keeps it.

| Table | Columns | Rules |
|---|---|---|
| `Users` | `Id`, `Name`, `Version` | Name is 1 to 100 characters, for display only |
| `UserLogins` | `UserId`, `Issuer`, `Subject` | `(Issuer, Subject)` is unique |
| `UserRoles` | `UserId`, `Role` | Key is `(UserId, Role)`; `Role` is stored as text |

- `Issuer` and `Subject` are the provider's stable identity for a person. The dev provider uses `dev` and the username. People are never matched by email, because emails change and get reused.
- Dev users have the issuer `dev`, so no real provider can ever sign in as one of them.

| Action or query | Input | Own errors |
|---|---|---|
| `register_user` | `name`, `issuer`, `subject` | `user.login_taken`, `validation.failed` |
| `grant_role` | `userId`, `role` | `user.not_found` |
| `revoke_role` | `userId`, `role` | `user.not_found`, `user.last_admin` |
| `list_users` | none | none |

- Granting a role the user has, or revoking one they lack, is a no-op with the warning `user.unchanged`.
- `revoke_role` refuses to remove the last `admin` in the app. The action loads whether another admin exists and passes it to the domain method.
- Events: `user.registered`, `user.role_granted` and `user.role_revoked`. Payloads hold ids and the role, not names, issuers or subjects. None is an `IWebhookEvent`.
- `register_user` gives no roles. It lets an administrator prepare access before someone's first sign-in.
- A shared provisioning service turns `(issuer, subject, name)` into a user id, creating the user when needed. The dev provider uses it now; real providers use it later.

### 11. MCP

- `tools/list` contains only the tools the caller may use: permission and scope both pass. An administrator with both scopes sees every tool.
- A hidden tool called by name returns `auth.forbidden` or `auth.insufficient_scope`, not "not found", so the agent can tell its user what to ask for.
- An agent may keep an old tool list after a role change. That is harmless, because the call itself is always checked.
- `McpInstructions` explains the three `auth.*` codes in two or three sentences.

### 12. Web app

- On load the app reads the session. Without a user it goes to `sign-in` with the current path as `returnUrl`. Any later `auth.required` does the same.
- The header shows the user's name, the dev badge when it applies, and "Sign out".
- Buttons, links and pages the user has no permission for are hidden. This is only for convenience; the server decides.
- `<HistoryButton>` is hidden without `history.read`.
- A signed-in user without any role sees "You have no access yet. Ask an administrator for a role."
- **New page `/admin/users`** (my call): a `<DataTable>` of users with their roles, grant and revoke through `<PreviewConfirmDialog>`, and a `<HistoryButton>` per user. Creating users stays with sign-in and `register_user`.

### 13. Telemetry

- Action spans get the tag `user.id` with the app's user id. Metrics do not, because it has too many values.
- Names, issuers and subjects are never logged at Information or above.

### 14. Docs and skills

- `AGENTS.md`: a new "Auth" section; the Security section, the architecture map, the framework error codes and the "Auth is deferred" notes; the rule that every action declares a permission and every aggregate root a `[ReadPermission]`. `README.md` line 40.
- `skill:add-action`, `skill:add-aggregate`, `skill:tdd`, `skill:change-action-contract` (a changed permission changes who can call the tool), `skill:frontend-feature`, `skill:investigate`.
- `skill:remove-example`: remove the `projects.*` entries from the role table. The `member` and `viewer` roles then hold `history.read` only.

## Tests

**Test sign-in.** The test host runs as `Testing`, where the app registers no provider. `ApiFactory` and `PostgresApiFactory` add a small scheme that lives in the test project and reads a user id and scopes from a header. The default client is an administrator, so existing feature tests keep their shape. Test users are inserted directly, without events, so existing assertions on history and outbox rows still hold. Fixture actions and the `Note` root get `notes.read` and `notes.write`.

**Pipeline, with the Note fixture:**
- Preview, execute and query each return `auth.required` without a user, `auth.forbidden` without the permission and `auth.insufficient_scope` without the scope. None of them saves anything.
- Permissions of several roles add up.
- A role removed between preview and execute blocks the execute. A role added applies on the next call.
- Another user's preview token returns `preview.token_mismatch`.
- A refused call with invalid input returns the auth error, not the validation error.
- `ActionRunner` works without a user and writes a null `UserId`. An `http` or `mcp` caller without a user never passes.
- An unrelated preview does not go stale when the caller's own roles change.

**MCP:** `tools/list` for an administrator, a viewer and an `app.read` agent; a hidden tool called by name; HTTP 401 on `/mcp` without a user.

**Registry and architecture:** a missing or malformed permission is a violation; every aggregate root has `[ReadPermission]`; the role table matches the known permissions. Tests over collections assert the size first.

**Dev provider, on a host in Development:**
- Startup fails for `Dev` in Production, for `Dev` in Testing, and for no provider in Production.
- Without `Dev`, the dev page and the headers have no effect.
- Form sign-in creates the user, sets exactly the ticked roles and sets the cookie. Signing in again changes the roles.
- `/mcp` without headers is `dev-agent` with `admin`. Each header works, and each malformed header is refused.
- A web page from another origin cannot use the `/mcp` default.
- `returnUrl` refuses `//evil.example`, `https://evil.example` and `/\evil.example`.

**Features:** `{ActionClass}Tests` with `[Covers]` for the four user operations, including the last-admin rule; `get_history` for a type the caller may not read.

**Postgres:** the unique login under two parallel registrations; both migration sets.

**By hand:** sign in as `admin` and as `viewer` in the running app, and say so in the PR. The web app has no component tests.

`scripts/verify.sh` prints `VERIFY OK`.

## Risks

- **Two administrators who revoke each other at the same moment can leave no administrator.** The check reads another user's row, which the version check does not guard. The chance is very small. The later spec adds an administrator named in configuration, which is also the way back in. In Development, `dev-agent` is repaired on the next call.
- **The change touches every action and many tests.** Adding the permission and the test sign-in first, as one mechanical step, keeps the rest reviewable.
- **A development database used in production** would contain dev administrators. They cannot sign in, but they count for the last-admin rule. The docs say to start production with an empty database.
- **Cookie keys.** ASP.NET Core stores the keys that protect cookies on the machine. Several production instances need a shared store. That belongs to the later spec.

## What the later spec adds

Only these pieces, if the seams above are right:

- A shared OpenID Connect sign-in and token validation, with a preset each for Keycloak, WorkOS and Entra ID. A preset maps the provider's claims to `(issuer, subject, name)` and scopes.
- The MCP side of OAuth: protected resource metadata, `WWW-Authenticate`, and HTTP 403 for a missing scope, which the MCP spec recommends.
- The first administrator from configuration, and an optional mapping from provider groups to app roles.
- Keycloak as an opt-in container in the AppHost, and `skill:choose-auth-provider`.

## Left to the builder

- Type, file and folder names within the conventions above, such as `src/AppTemplate.Api/Auth/`.
- How authentication schemes are combined for cookie and dev headers.
- How the active provider is chosen at startup. Settings that `ApiFactory` adds through `ConfigureAppConfiguration` are not visible while `Program.cs` runs, so the choice must either read configuration late or be set with `UseSetting`.
- How the dev form is read. Form binding in minimal APIs expects an antiforgery token by default; the origin check already covers this page.
- How dev-provider tests run in the Development environment, where `Program.cs` also migrates the database at startup and `ApiFactory` migrates it again.
- Whether the role lookup and the `tools/list` filter share one service. They must share one rule.
- Task order and commit boundaries.
