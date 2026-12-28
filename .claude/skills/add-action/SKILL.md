---
name: add-action
description: Use when adding a new action (mutation) or query to an existing aggregate, end to end from value object to UI. Generates the HTTP endpoints, MCP tools and preview flow from one class.
---

# Add an action or query

One `[Action]` or `[Query]` class in `src/AppTemplate.Api/Features/<Aggregate>/` becomes HTTP endpoints, MCP tools, OpenAPI operations and, for mutations, the preview → confirm → execute flow. Never hand-write an endpoint, controller, `MapPost` or `[McpServerTool]` for it. Do not use the kit's `/scaffold`.

Worked example: `rename_building`. Read its files side by side as you go:

| Step | Worked example |
|---|---|
| Value object | `src/AppTemplate.Domain/Buildings/BuildingName.cs` |
| Aggregate behavior | `src/AppTemplate.Domain/Buildings/Building.cs` (`Rename`) |
| Domain errors | `src/AppTemplate.Domain/Buildings/BuildingErrors.cs` |
| Domain events | `src/AppTemplate.Domain/Buildings/BuildingEvents.cs` |
| Validator | `src/AppTemplate.Api/Features/Buildings/BuildingValidators.cs` (`RenameBuildingInputValidator`) |
| Action class | `src/AppTemplate.Api/Features/Buildings/RenameBuilding.cs` |
| DB-dependent lookup | `src/AppTemplate.Api/Features/Buildings/BuildingLookup.cs` |
| EF mapping | `src/AppTemplate.Api/Data/BuildingConfiguration.cs` |
| Tests | `tests/AppTemplate.Api.Tests/Features/Housing/Buildings/RenameBuildingTests.cs` |
| UI | `src/web/src/pages/building-detail-page.tsx` |

If `skill:remove-example` has already deleted these files, read them from Git history: `git log --diff-filter=D --oneline -- src/AppTemplate.Api/Features/Buildings/RenameBuilding.cs` gives the deleting commit; `git show <commit>^:src/AppTemplate.Api/Features/Buildings/RenameBuilding.cs` prints the file.

A new aggregate root needs `skill:add-aggregate` first.

## Order

Write the test class (step 6) first and watch it fail (`skill:tdd`). Then build steps 1 to 5 in order, go green, and finish with steps 7 to 9.

### 1. Value objects (`skill:domain-modeling`)

One per input value with rules, in `src/AppTemplate.Domain/<Aggregate>/`. A `sealed record` with a private constructor, `static OneOf<TVo, ValidationError> Create(string? raw)` and, for a single value, `IValueObject<TSelf, TValue>` with `FromTrusted`. Field error codes are `<vo_snake>.<problem>`, for example `building_name.too_long`. Reuse an existing VO when the rules are the same.

### 2. Aggregate behavior and domain errors (`skill:domain-modeling`)

- Add a method on the aggregate that returns `OneOf<Success, E1, …>` with only the errors it can produce. Example: `Building.Rename(BuildingName name, BuildingId? currentHolderOfName)` returns `OneOf<Success, BuildingIsArchived, BuildingNameTaken>`.
- The method takes value objects, never raw input. Data that needs the database (uniqueness, existence of another row) is loaded by the action and passed in as a parameter.
- A no-op (same value) returns `Success` without changing state or raising an event, so the preview shows empty `changes` and `Version` does not move.
- Raise a past-tense event (`BuildingRenamed`) with `Raise(...)` whenever state changes, and give it `[Event("<aggregate>.<verb>", 1)]`. A state change without an event fails as `internal.unexpected`; the event becomes the history row an agent reads later.
- Each new error is a `sealed record` deriving from `AppError` with `[Error("area.snake_case", ErrorKind.X, "Title")]`, plus `Message`, `Suggestion` and optional `Details`.

### 3. Validator

Add `public sealed class <ActionClass>InputValidator : AbstractValidator<<ActionClass>Input>` to `src/AppTemplate.Api/Features/<Aggregate>/<Aggregate>Validators.cs`. AddActions registers every public validator in the Api assembly. The pipeline runs it before `Load` or `Run` and returns all failures as one `validation.failed`.

- VO-backed fields: `RuleFor(x => x.Name).MustBeValid(BuildingName.Create);`. The VO's code, message and suggestion flow through.
- Input-only rules: `RuleFor(x => x.BuildingId).NotEmpty().WithSuggestion("Use an id returned by list_buildings or get_building.");`. The default field code is `<property_snake>.<validator_snake>` (`building_id.not_empty`); set your own with `.WithErrorCode("area.code")`.
- Never `ValidateAndThrow`, never `ValidationException`.
- A validator adds `validation.failed` to the action's declared error codes, so the tests must cover it.

### 4. The action or query class

One file per action in `src/AppTemplate.Api/Features/<Aggregate>/`, holding its input record and handler, both `public`. A mutation's input must not declare a property named `reason` or `acknowledgedRules`: they are optional execute fields, and registration fails if an input shadows them. If someone outside the code decided when the action is allowed, add that as a business rule: `skill:add-business-rule`.

**Mutation** (shape of `src/AppTemplate.Api/Features/Buildings/RenameBuilding.cs`):

```csharp
public sealed record RenameBuildingInput(Guid BuildingId, string Name);

[Action("rename_building", "Rename an active building. Names are unique among active buildings, ignoring case. Warns building.unchanged when the name is the same.", Permission = "buildings.manage")]
public sealed class RenameBuilding : IMutation<RenameBuildingInput, Building>
{
    public async Task<OneOf<Building, BuildingNotFound>> Load(RenameBuildingInput input, ActionContext ctx) => …;
    public async Task<OneOf<Success, ValidationFailed, BuildingIsArchived, BuildingNameTaken>> Apply(Building target, RenameBuildingInput input, ActionContext ctx) => …;
    public string Summarize(Building target, RenameBuildingInput input) => $"Rename building '{target.Name.Value}' to '{input.Name.Trim()}'.";
    public object ToResult(Building target) => BuildingDto.From(target);
}
```

- Every input parameter without a default is required: omitting it, or sending `null` for a non-nullable one, returns `400 request.malformed` with the field path. Give optional fields a default (`BuildingStatus? Status = null`) so the MCP and OpenAPI schemas mark them optional.
- The name is snake_case (`^[a-z][a-z0-9_]*$`), unique, and never starts with `preview_` (reserved for the generated preview tools). The description is written for an agent: what it does, the rules it enforces, and any warning codes.
- `Permission` is required, as `<area>.<verb>`: `<area>.read` for queries and `<area>.write` for mutations, or a verb of its own for something fewer people may do (`users.manage`). Reuse the aggregate's existing ones first. Then decide who gets it: `admin` always has every permission; for any other role, add it to that role's row in `src/AppTemplate.Api/Auth/RolePermissions.cs`. If the user named nobody, ask who may do this.
- Agents get every action and query as a tool, within the limits their user set. `PeopleOnly = true` on the attribute keeps one from them: only for an operation that decides what agents may do, or that a person must answer for. Changing data is no reason; the preview already asks the user.
- The pipeline checks the permission before anything else. For a rule about the caller ("only the owner"), read `ctx.User`; it is null when the system calls through `ActionRunner`. Code outside an event handler that calls `ActionRunner` passes a cause: `cause: Cause.Job("nightly-close")` or `Cause.External("mail-import", messageId)`; it throws without one (AGENTS.md, "History").
- `Load` and `Apply` are convention methods named exactly that. The OneOf error arguments of `Load` plus `Apply` are the action's declared error codes. They appear in the MCP tool description and OpenAPI, and `CoverageTests` requires a `[Covers]` test for each.
- `Load` finds the tracked aggregate (with `Include` for children) or returns `*NotFound`. A **create** builds the aggregate in `Load` instead, takes its id from `ctx.NewId()` and adds it to `ctx.Db`; `Apply` then returns `new Success()`. See `src/AppTemplate.Api/Features/Buildings/CreateBuilding.cs`.
- Never use `AsNoTracking()` in `Load`. The change set comes from the change tracker, so the pipeline throws (`internal.unexpected`) when `Load` returns an untracked aggregate rather than silently saving nothing.
- `Apply` converts input to VOs (return `ValidationFailed.For("name", error)` if `Create` fails), loads DB-dependent data (`BuildingLookup.FindNameHolder`), calls the domain method and maps its OneOf with `.Match`. It never calls `SaveChanges`; the pipeline saves on execute only.
- Use `ctx.NewId()` for every new id (execute replays the preview's ids), `ctx.Time` for the clock, and `ctx.Warn("code", "message")` for non-blocking preview warnings. A property set to the current time in a domain method needs `[WhenSaved]`: preview and execute run at different moments, and the change set must match.
- When the action changes a value its caller may not read, call `ctx.Withhold(target, nameof(X.Field))` in `Apply`, or the preview shows the old value. See `src/AppTemplate.Api/Features/Repairs/ReopenRepair.cs`.
- Read a runtime setting with `await ctx.Settings.Get(<Aggregate>Settings.X, scope)` in `Load` or `Apply`, and pass the value into the domain method (`skill:add-setting`).
- `Summarize` runs after `Load` and before `Apply`, so it must not assume `Apply` succeeded.
- `ToResult` returns the execute response body, usually the aggregate DTO.
- Destructive mutations set `Destructive = true` (see `src/AppTemplate.Api/Features/Buildings/ArchiveBuilding.cs`). `PreviewLifetimeSeconds` overrides the 300 s token lifetime.

**Query** (shape of `src/AppTemplate.Api/Features/Buildings/GetBuilding.cs`): `[Query("get_x", "…", Permission = "<area>.read")]` on a class implementing `IQuery<TInput, TOutput>` with `public async Task<OneOf<TOutput, E1, …>> Run(TInput input, ActionContext ctx)`. Read with `AsNoTracking()` and project with `.Select(...)` into DTOs.

**Paged list** (shape of `src/AppTemplate.Api/Features/Buildings/ListBuildings.cs`). Use it for every list whose number of rows grows with use; AGENTS.md, "Lists", says which do not.

```csharp
public enum BuildingSort { Name, Status }

public sealed record ListBuildingsInput(
    IReadOnlyList<BuildingStatus>? Status = null, // the filters first, then the shared fields
    int? Page = null, int? PageSize = null, string? Search = null, BuildingSort? Sort = null, bool? Descending = null, bool? IncludeCounts = null)
    : IListInput<BuildingSort>;

private static readonly ListDefinition<Building, ListBuildingsInput, BuildingSort> List =
    ListDefinition.For<Building, ListBuildingsInput, BuildingSort>(p => p.Id)
        .Search(p => p.Name)
        .Filter(i => i.Status, p => p.Status)
        .Sort(BuildingSort.Name, p => p.Name) // the first one is the default
        …
        .Build();

public async Task<OneOf<Page<BuildingSummaryDto>>> Run(ListBuildingsInput input, ActionContext ctx)
    => await List.ToPage(ctx.Db.Buildings.AsNoTracking(), input, p => new BuildingSummaryDto(…), ctx.CancellationToken);
```

- The validator extends `ListInputValidator<TInput, TSort>` and calls `Filter(x => x.Status)` for each filter. It brings the limits of the shared fields.
- `Filter` is for one value per row. `FilterAny` is for a row that holds several, such as a user's roles (`src/AppTemplate.Api/Features/Users/ListUsers.cs`). To also find the rows that hold none, give the filter its own enum with the same members plus one more, such as `UserRoleFilter.None`, and pass that one as `none:`.
- Sort by a column, or by a number the database can compute, and never by a value that can be null: the providers place nulls differently. Name the members after the row's fields, because the web table sorts by those. Map text people sort by with `.IsCaseInsensitive()`.
- A condition that needs no count, such as a date range, is an extra input field and a `Where` on the source. Never page, count or search by hand.
- The tool description says by itself that the result is one page. Yours says what the search covers and what each filter does.
- Test the default order with `total`, each filter, the counts while a filter is set, the search in another case, each computed sort, and an undefined filter value (`status[0]`, `status.enum`). Paging itself is tested on the fixture in `tests/AppTemplate.Api.Tests/Lists/`.

When the aggregate implements `IAccessGrouped`, the pipeline checks the tracked records of a mutation. The action itself must do two more things: a lookup that projects, such as a check for a unique name, must not return the id or name of a record in another group; and for a group from the input, load what it stands for, such as the team, and check `ctx.Access.CanSeeGroup(group)`. The check alone is not enough: an administrator passes it for a group that does not exist. Refuse both cases with the same error of the aggregate, such as `<area>.group_not_available`.

A query over such an aggregate gets no check from the pipeline. A list adds `.VisibleTo(ctx)` (`src/AppTemplate.Api/Data/AccessGroupMapping.cs`) before `.Select(...)`. A query for one record checks `ctx.Access.CanSeeAny(record.AccessGroups)` and returns `AuthRecordForbidden`, declared in its OneOf. Test both with a user outside the group.

**Something must happen later by itself**, such as a reminder, an expiry or a closing: plan an action for it in `Apply`, after the domain method succeeded, with `await ctx.Schedule(target, new …Input(…), new() { … })`. Mark the planned action `[Schedulable(1)]`, declare its group in `<Aggregate>Schedules.cs`, and call `ctx.CancelRuns` in each action that takes the reason away. The planned action runs months later as the system, so its `Load` and `Apply` must still be right then. `src/AppTemplate.Api/Features/Repairs/RepairSchedule.cs` is the example, and AGENTS.md, "Scheduled runs", has the rules. Choose `OnPause` by what the date means: a period that somebody should have in full, such as 14 days to answer, is `MoveDate`; a date that others agreed on or that the law sets, such as the start of a contract, is `KeepDate`.

The registry checks every rule above when the app starts and throws `ActionRegistrationException` listing each violation. `Registry_ApiAssembly_BuildsWithoutViolations` in `tests/AppTemplate.Architecture.Tests` runs the same check.

### 5. EF mapping and migration (`skill:ef-core`)

Only when the persisted shape changed (new property, child entity or index). Edit the aggregate's `IEntityTypeConfiguration<T>` in `src/AppTemplate.Api/Data/`, then:

```bash
scripts/add-migration.sh <Name>
```

`PersistenceTests.Model_AfterMigrations_HasNoPendingChanges` fails if you forget the migration.

### 6. Integration test class (`skill:tdd`)

`tests/AppTemplate.Api.Tests/Features/<Aggregate>/<ActionClass>Tests.cs`, deriving from the aggregate's test base, with `[Covers]` for `Case.HappyPath`, each declared error code (including `validation.failed`) and, for mutations, `Case.Stale`.

### 7. Contract artifacts

```bash
scripts/update-openapi.sh
cd src/web && npm run gen:api
```

Commit `src/web/openapi.json` and `src/web/src/api/schema.d.ts` with the action. Changing an existing action's input, output or error codes is a contract change: follow `skill:change-action-contract`.

### 8. Optional UI (`skill:frontend-feature`)

A paged list is shown with `<PagedListView>`, a list that loads in full with `<ListView>`.

A list can load the records of its rows before the user opens one. To load a whole page of them, add a batch query beside the one for a single record, so that it is one request and not 25: `src/AppTemplate.Api/Features/Buildings/GetBuildings.cs` with its validator is the example. It takes at most 100 ids, returns the same DTO as the single query, and leaves out ids that do not exist. Over an `IAccessGrouped` aggregate it adds `.VisibleTo(ctx)`.

### 9. Verify

`scripts/verify.sh` must print `VERIFY OK`. The tests already drive the action through the real pipeline. Call it through the `app` MCP server as well (`dotnet run --project src/AppTemplate.AppHost`) only when the user asks, or when it does something the tests cannot show, such as reaching an external system.

## Done when

- [ ] The test class covers every declared code, and `CoverageTests` passes.
- [ ] No endpoint, controller or MCP tool was hand-written.
- [ ] `src/web/openapi.json` and `src/web/src/api/schema.d.ts` are regenerated and committed.
- [ ] `scripts/verify.sh` printed `VERIFY OK`.
