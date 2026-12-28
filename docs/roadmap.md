# Roadmap notes

Background for the [todo list](../README.md#todo): what an item means, what it depends on and what is easy to get wrong. The list says what is open; this file only adds what the code does not show. Delete an item's notes when it is built.

An item without a design needs one first when it touches the action pipeline, permissions or history.

## Designed, not built

| Item | Design | Status |
|---|---|---|
| Durable scheduler | [design](superpowers/specs/2026-12-20-durable-scheduler-design.md) | Plans [1, core](superpowers/plans/2026-12-28-durable-scheduler-1-core.md), and [2, control](superpowers/plans/2026-12-28-durable-scheduler-2-control.md), are built (`AGENTS.md`, "Scheduled runs"). Still open: [3, web](superpowers/plans/2026-12-28-durable-scheduler-3-web.md) |

- The project owner approves a design or plan before anyone builds it.
- The design and plans match the code of 2026-12-28. Check them again if the pipeline, access groups or history change before they are built.
- **Recurring and background jobs** come after the scheduler, on the same table: a finished run plans the next one. Jobs call actions through `ActionRunner`, so history and rules stay complete.

## Cheaper features

- **Typed execute results.** `result` in the execute response has no type in OpenAPI, so the TypeScript client sees `unknown`, and integers are exported as `number | string`. This changes a contract: follow `skill:change-action-contract`.
- **Pick several records.** `<RecordPicker>` picks one. Show what is chosen as removable chips, and keep a choice that the current search does not find.
- **Validation while typing.** Publish simple limits from the value objects, such as required, length and pattern. The server stays the authority.
- **Generated forms.** Build the fields of a `<FormDialog>` from the action's input schema. A page can override any field. The schema needs labels and limits first, which also help agents.
- **More list filters.** `ListDefinition` filters on enum values only; anything else needs a hand-written `Where`.
- **Generated admin console.** A page that lists every action and query the user may use, fills in the input and runs it through the normal preview dialog. Build it after generated forms.

## Small wins

- **Access overview page.** A matrix of roles, permissions and the actions they open. The registry and `RolePermissions.cs` hold all the data.
- **"New version available" notice.** Send a build id in a response header and offer a reload when it changes. Tabs stay open for a long time because pages update by themselves, so old clients are likely after a deploy.
- **API reference page.** The OpenAPI document exists; Scalar only shows it. Development only.
- **MCP hints.** Tools send the read-only and destructive hints today, in `McpToolFactory.cs`.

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

## Common product needs

- **File upload and download.** Store files behind an interface and check access on download. A preview must not store the file for good, and agents need a way to send one.
- **Email from events.** An `IEmailSender`, a development version that only logs, and one example event handler. The outbox already retries, so a handler must be idempotent.
- **Change many records at once.** One preview for the batch, a result per record, a limit on the batch size, and row selection in lists. Agents gain as well: one confirmation instead of fifty.
- **Security per property.** Leaving a field out of the response is not enough. Sorting, search, previews, history payloads and webhooks can reveal the value too.
