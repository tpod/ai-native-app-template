# Agent connections with tokens: design

Date: 2026-12-26. Status: approved 2026-12-26. Next step: `superpowers:writing-plans`.

## Context

Users of the app want to connect their own AI agents, such as Claude Code and Codex, to `/mcp`. Today that works only
through the development sign-in: an agent is a user with all of that user's roles, limited only by the scopes `app.read`
and `app.write`. There are no tokens, and nothing in the app shows which agents are connected.

This design adds **agent connections**: a user connects an agent in the web app, limits what it may do, and can
disconnect it.

## Decisions by the user

- Management happens inside the app.
- Users connect their own agents. An agent can do at most what its user can.
- Limits are set per connected agent.
- Start with tokens that the user copies (approach B). Browser sign-in (approach A) comes later, on the same base.

Points marked **(my call)** were not discussed. Check those while reading.

## Goals

- A user connects Claude Code or Codex with one pasted command.
- Each connection has a name, its own permissions and an end date.
- Losing a role, narrowing a limit or disconnecting takes effect on the agent's next call.
- History says which agent made a change, and for whom.
- An agent cannot create a connection or widen its own limits.

## Non-goals

- Browser sign-in (OAuth) and a plugin. See "What approach A adds".
- Agents that work for no user (service accounts).
- Limits per record, per single action, or on the number of calls.
- Real sign-in for people. The app still does not start in production without it.

**What would make this a failure:** an agent that can do something its user cannot, a token that still works after
Disconnect, or a refused agent that silently becomes someone else.

## Approaches

| | How | Trade-off |
|---|---|---|
| A. Browser sign-in | The app issues access through OAuth, with a consent screen | No secret to copy and the MCP standard; by far the most work |
| **B. Copied token (chosen first)** | The app shows a token once | Small, and also works for scripts; the user must keep a long-lived secret safe |
| C. The sign-in provider issues access | Keycloak, Entra ID or WorkOS | Little security code, but moves management out of the app. Dropped |

B comes first because connections, limits, the page and history are needed for A too.

## What the user sees

Page **My agents** (`/agents`), in the main menu:

```
My agents                                             [Connect agent]

Name                     May do                     Last used   Ends
Claude Code on laptop    Projects: read and change  2 min ago   26 Mar   [...]
                         Settings: read
Codex                    Projects: read             never       25 Jan   [...]
```

The row menu has **Edit limits**, **History** and **Disconnect**. Administrators also get a page **Agents**
(`/admin/agents`) with everyone's connections and the column "User". They can disconnect any connection, but not edit the
limits of another user's. An ended connection stays in the list, marked "Ended", until its user disconnects it. A
disconnected one is in no list; history keeps it.

**Connect agent** is a form with the normal review step:

```
Name        [Claude Code on laptop]   Others see this name in history.
Projects    ( ) None  ( ) Read  (•) Read and change
Settings    ( ) None  (•) Read
Users       (•) None  ( ) Read  ( ) Read and change
Ends on     [26 Mar 2027]
```

- Only areas and levels that the user has are shown.
- Projects, history, rules and settings start at Read, every other area at None **(my call)**.
- The end date starts at 90 days from today and is at most 365 days away **(my call)**.

After the last step a dialog shows the token once, with a ready command for Claude Code, one for Codex, and the bare
address and token for other clients. The address is the page's own origin plus `/mcp`.

## How it works

### The connection

`AgentConnection` is a new aggregate root in `src/AppTemplate.Domain/Agents/`. It is framework code, so it stays when the
Projects example is removed. It holds the user's id, a name, a set of permissions, the last day it works and whether it is
disconnected. It is never deleted, because history names it.

It stores no creation or disconnection time: a time taken again at execute would differ from the preview. History has
both. The connection works through the end of its last day in `Settings:TimeZone`.

`[ReadPermission("users.read")]`: only those who may read users see the history of connections. The History menu item is
left out for others **(my call)**.

### Actions

All but one need the new permission `agents.connect`, which `Member` and `Viewer` get **(my call)**. An administrator who
takes it from a role in the code thereby stops every connection of that role's users.

| Action | Does |
|---|---|
| `create_agent_connection` | Creates it for the caller. The execute result holds the token |
| `update_agent_connection` | Changes the name and permissions of the caller's own connection |
| `disconnect_agent_connection` | Ends it for good. Own ones, or anyone's with `users.manage` |
| `list_agent_connections` | Paged. The caller's own |
| `list_all_agent_connections` | Paged. Everyone's, with the user. Needs `users.read` instead of `agents.connect` |
| `list_agent_permissions` | What the caller may allow: each permission, whether it reads or changes, and its actions |

- A permission is a "change" permission when any mutation uses it. The page groups permissions by area.
- The end date cannot be moved. A user who needs longer connects again **(my call)**.
- Another user's connection answers `agent_connection.not_found`, so ids reveal nothing.
- Errors: `agent_connection.not_found`, `.permission_not_held`, `.end_out_of_range`, `.ended` and `.disabled`.

### Web app only

`[Action]` and `[Query]` get `PeopleOnly = true`. The pipeline refuses such a call when it comes over MCP or with an agent
token, with `auth.people_only` (403), and `tools/list` leaves the tool out. All six operations use it. Without this, an
agent could widen its own access, and the token would end up in its conversation.

### The token

`agt_<connection id>_<signature>`, where the signature is an HMAC of the id with `Agents:SigningKey`. This follows
`WebhookSecrets`: nothing secret is stored or enters a preview, and a copy of the database gives nobody a working token.

- `Agents:SigningKey` (at least 32 bytes) is generated by the AppHost. Without it the feature is off:
  `create_agent_connection` answers `agent_connection.disabled`, and every token is refused.
- Every instance needs the same key. Changing it stops all connections. Whoever has it can forge a token for any
  connection id, so it belongs in a secret store.
- A lost token cannot be shown again: disconnect and connect again.

### Signing in with it

A new authentication scheme claims every request to `/mcp` with an `Authorization` header, and every request to
`/api/actions` and `/api/queries` with a `Bearer` one. Other headers there are left alone, so a browser session keeps working
behind a proxy that adds its own. It works on HTTP too, for scripts. A token is not accepted elsewhere, so an agent gets neither the change
stream nor the browser's cache key from the session endpoint.

- **It must win over the development sign-in.** Otherwise a mistyped token on `/mcp` would silently become `dev-agent`, an
  administrator. A header that holds no valid token is always refused, never ignored. A request with both an
  `Authorization` header and `X-Dev-*` headers is refused too.
- Refusal is `auth.token_invalid` (401) with `WWW-Authenticate: Bearer`. For a token with a correct signature,
  `details.reason` says `ended`, `disconnected` or `not_allowed`; otherwise it says `unknown`.
- Tokens are never logged.

### Limits on every call

`CallerIdentity` carries the connection id. `CallerAuthorization.LoadAsync` reads the user's roles and the connection on
every call, as it does for roles today. A permission counts only when **the roles and the connection both** allow it.
`CurrentUser.Can` is the one place that decides, so history, activity, `check_rules` and `tools/list` follow it.

- `Can(null)`, which means "administrators only", is false for an agent.
- Access groups stay those of the user: an agent sees at most the records its user sees.
- A permission the user lacks gives `auth.forbidden`, as today. One that only the connection lacks gives the new
  `auth.agent_limited` (403), which tells the agent to ask its user to allow it on the My agents page.
- A role the user gains later adds nothing to a connection. A permission that is lost and regained works again.
- Tokens have both scopes; the permissions are the limit.
- `McpInstructions` explains the new codes.

### History

`History` gets a nullable `AgentConnectionId`. `get_history` and `list_activity` return it with the connection's current
name, and the web app shows "Claude Code on laptop, for Simon". In `list_activity`, `madeBy: agent` means MCP or any
connection, so a script with a token on HTTP counts as an agent. The call's span gets the tag `agent.id`.

### Last used

The time is a column that a small store updates directly, at most once per five minutes per connection. It is bookkeeping,
not business state: no event, no history, no new `Version`. The store becomes the second named exception in
`StateChangeTests`, after `OutboxStore`. A failed update never fails the call.

## Constraints

- Both migration sets, Postgres and SQLite, through `scripts/add-migration.sh`.
- Changed contracts: the history outputs and the new actions, so OpenAPI and the TypeScript client are regenerated.
- The token appears only in the execute result and that one dialog, never in a query cache or stored page.

## Testing

- `{ActionClass}Tests` with `[Covers]` for each action, including other users' connections.
- An agent never exceeds its user: the user loses a role; the limit is narrowed between preview and execute; the user is
  an administrator and the connection has one permission.
- Each `PeopleOnly` action is refused over MCP and with a token on HTTP, and is missing from `tools/list`.
- Every refused token, also in Development, where none may become `dev-agent`.
- Tokens do not work on the session endpoint or the change stream.
- Browser tests for the page in both themes: connect, token dialog, edit, disconnect, administrator view.
- By hand: connect real Claude Code and Codex, make a change, disconnect, and see the next call fail.
- `scripts/verify.sh` prints `VERIFY OK`.

## What approach A adds

Discovery documents, client registration, a consent screen with the same limits form, and short-lived tokens that name a
connection. Everything after "Signing in with it" stays the same. The earlier auth design expected the sign-in provider
to issue agent access; A replaces that part. It gets its own design.

## Left to the builder

- File and type names within the conventions, and the exact wording of texts.
- The exact Codex command, checked against its current documentation.
- Task order and commit boundaries. `PeopleOnly` and the token scheme can come before the page.
- Updating `AGENTS.md`, the README todo list and `docs/roadmap.md`.
