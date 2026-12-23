# Roadmap notes

Background for the [todo list](../README.md#todo): what an item means, what it depends on and what is easy to get wrong. The list says what is open; this file only adds what the code does not show. Delete an item's notes when it is built.

An item without a design needs one first when it touches the action pipeline, permissions or history.

## Designed, not built

| Item | Design | Status |
|---|---|---|
| Runtime settings | [design](superpowers/specs/2026-12-20-runtime-settings-design.md), [plan](superpowers/plans/2026-12-20-runtime-settings.md) | Design approved; the plan awaits approval |
| Durable scheduler | [design](superpowers/specs/2026-12-20-durable-scheduler-design.md) | Awaiting approval |
| The cause of every change in history | [design](superpowers/specs/2026-12-20-history-change-causes-design.md) | Awaiting approval |

- The project owner approves a design or plan before anyone builds it.
- They were written on 2026-12-20. Check them against the current code first; lists, history and the web app have changed since.
- They refer to each other, but none blocks another. Each names what it needs from the others.
- **Recurring and background jobs** come after the scheduler, on the same table: a finished run plans the next one. Jobs call actions through `ActionRunner`, so history and rules stay complete.

## Cheaper features

- **Typed execute results.** `result` in the execute response has no type in OpenAPI, so the TypeScript client sees `unknown`, and integers are exported as `number | string`. This changes a contract: follow `skill:change-action-contract`.
- **Complete input kit.** Each input has a label, a hint and an error, as `TextField` does, and is composed on shadcn components. Build it before generated forms.
- **Record picker.** Reuse the server search of a paged query. Pick one record or several, with full keyboard support.
- **Validation while typing.** Publish simple limits from the value objects, such as required, length and pattern. The server stays the authority.
- **Generated forms.** Build the fields of a `<FormDialog>` from the action's input schema. A page can override any field. The schema needs labels and limits first, which also help agents.
- **More list filters.** `ListDefinition` filters on enum values only; anything else needs a hand-written `Where`.
- **Generated admin console.** A page that lists every action and query the user may use, fills in the input and runs it through the normal preview dialog. Build it after generated forms.

## Small wins

- **Access overview page.** A matrix of roles, permissions and the actions they open. The registry and `RolePermissions.cs` hold all the data.
- **"New version available" notice.** Send a build id in a response header and offer a reload when it changes. Tabs stay open for a long time because pages update by themselves, so old clients are likely after a deploy.
- **API reference page.** The OpenAPI document exists; Scalar only shows it. Development only.
- **MCP hints.** Tools send the read-only and destructive hints today, in `McpToolFactory.cs`.
- **Demo data command.** Development only, and through actions, so that history and the Activity page have content too.

## Help for projects made from the template

- **Upgrade route.** Every project holds its own copy of the framework code, so a fix here never reaches it. This gets harder the longer it waits. The skill compares versions and ports framework changes.
- **Roslyn analyzers.** They move feedback from the test run to the build. Start with two or three rules that agents break most, such as a missing permission or a hand-written endpoint.
- **`dotnet new` template.** It replaces the rename and remove steps. Every option adds combinations to test, so keep the list short.

## Needed for production

- **Real sign-in.** The [auth design](superpowers/specs/2026-12-18-auth-foundation-design.md) lists what this adds, under "What the later spec adds". `IAuthProvider` and `UserProvisioning` are ready for it. A first sign-in gives no roles and production starts with an empty database, so without an administrator from configuration nobody can grant a role.
- **Deployment path.** Migrations run automatically in development only, so production needs a step that runs before the app starts. Keep the choice of cloud open. `AGENTS.md`, "Security", lists the settings a deployment needs.
- **Error boundary.** Show a message and a reload button when a page crashes.
- **Personal data in history.** Rows keep event payloads and the free-text `reason`, also after the record is gone. The options are to encrypt per person and delete the key, or to redact payloads.
- **History retention.** Consider what reads old rows before removing any: `get_history`, the Activity page and the change stream, which resumes from a position in the table.
- **Unique index for project names.** The action checks the name, but no index enforces it. The error for the losing request should still be `project.name_taken`.

## Common product needs

- **File upload and download.** Store files behind an interface and check access on download. A preview must not store the file for good, and agents need a way to send one.
- **Email from events.** An `IEmailSender`, a development version that only logs, and one example event handler. The outbox already retries, so a handler must be idempotent.
- **Change many records at once.** One preview for the batch, a result per record, a limit on the batch size, and row selection in lists. Agents gain as well: one confirmation instead of fifty.
- **Security per property.** Leaving a field out of the response is not enough. Sorting, search, previews, history payloads and webhooks can reveal the value too.
