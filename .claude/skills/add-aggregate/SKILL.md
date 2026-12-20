---
name: add-aggregate
description: Use when adding a new aggregate root (a new kind of thing with its own id, table and actions), including its id value object, EF configuration, migration and first action.
---

# Add an aggregate root

Replace `<Aggregate>` with the singular PascalCase name (`Invoice`), `<Aggregates>` with the plural (`Invoices`) and `<area>` with the snake_case error area (`invoice`). Mirror the Projects example file for file. Details per step are in `skill:domain-modeling`, `skill:ef-core`, `skill:add-action` and `skill:tdd`. Write the tests of step 5 before the code they test.

## 1. Domain: `src/AppTemplate.Domain/<Aggregates>/`

| File | Content | Example |
|---|---|---|
| `<Aggregate>Id.cs` | `public readonly record struct <Aggregate>Id : IValueObject<<Aggregate>Id, Guid>` with a private constructor, `Value`, `From(Guid)` and `FromTrusted(Guid)` | `src/AppTemplate.Domain/Projects/ProjectId.cs` |
| One file per VO | `sealed record`, private constructor, `Create` returning `OneOf<TVo, ValidationError>`, `FromTrusted` | `src/AppTemplate.Domain/Projects/ProjectName.cs` |
| `<Aggregate>.cs` | `public sealed class <Aggregate> : AggregateRoot<<Aggregate>Id>`, a private EF constructor, a static `Create(...)` returning OneOf, behavior methods returning OneOf | `src/AppTemplate.Domain/Projects/Project.cs` |
| `<Aggregate>Errors.cs` | At least `[Error("<area>.not_found", ErrorKind.NotFound, "<Aggregate> not found")]` | `src/AppTemplate.Domain/Projects/ProjectErrors.cs` |
| `<Aggregate>Events.cs` | `<Aggregate>Created` and other past-tense events implementing `IDomainEvent`, or `IWebhookEvent` when webhooks may receive them | `src/AppTemplate.Domain/Projects/ProjectEvents.cs` |

Put `[ReadPermission("<area>.read")]` on the root. `get_history` and `check_rules` work on every aggregate, so they ask for this permission as well as their own. `AggregateRoots_AllDeclareWellFormedReadPermission` fails without it.

**Who may see a record?** Ask the user. Usually everyone with `<area>.read` sees every record, and nothing more is needed. When users may see only some records, such as those of their own team:

1. The root implements `IAccessGrouped`. Set its `AccessGroup` in `Create`, and change it only in a method that moves the record and raises an event (`project.moved`). EF maps the column by convention.
2. The app has one `IAccessGroups`, registered as a singleton with `services.AddSingleton<IAccessGroups, …>()`. If it is the first grouped aggregate, write it: `LoadAsync` returns the caller's groups with one small query, and `ChangedBy` names the aggregate type that holds the memberships (`Team`). Without it, only administrators see the records.
3. Every query over the type filters with `.VisibleTo(ctx)`, and the actions that create or move a record check that the caller is in the target group (`skill:add-action`). Decide with the user whether a unique name is unique within its group or everywhere; everywhere tells users that a hidden record exists.
4. Making an existing type grouped needs a migration that gives the old rows a group. Their history stays readable for administrators only, until the next change of each record.

The Domain project references only OneOf. Do not add packages to it.

## 2. Persistence: `src/AppTemplate.Api/Data/`

1. Add `<Aggregate>Configuration.cs`: an `internal sealed class` implementing `IEntityTypeConfiguration<<Aggregate>>`. Copy the checklist from `src/AppTemplate.Api/Data/ProjectConfiguration.cs`: `ToTable`, `HasKey`, `ValueGeneratedNever()` on the id, `Version` as concurrency token, `Ignore(x => x.DomainEvents)`, column lengths from the VO constants, child collections through their backing field.
2. Add the DbSet to `src/AppTemplate.Api/Data/AppDbContext.cs`: `public DbSet<<Aggregate>> <Aggregates> => Set<<Aggregate>>();`.
3. VOs implementing `IValueObject` are mapped by `ValueObjectConventions` automatically. Do not add converters for them.
4. Add the migration:

```bash
scripts/add-migration.sh Add<Aggregates>
```

Read the generated `Up`: one `CreateTable` for the root, one per child entity, and no changes to other tables.

## 3. Api: `src/AppTemplate.Api/Features/<Aggregates>/`

| File | Content | Example |
|---|---|---|
| `<Aggregate>Lookup.cs` | `internal static class` with `Find(Guid id, ActionContext ctx)` returning the tracked aggregate (with `Include` for children) or null | `src/AppTemplate.Api/Features/Projects/ProjectLookup.cs` |
| `<Aggregate>Dtos.cs` | `<Aggregate>Dto` with `static From(<Aggregate>)`, returned by mutations and the get query; a summary DTO for lists | `src/AppTemplate.Api/Features/Projects/ProjectDtos.cs` |
| `<Aggregate>Validators.cs` | One `AbstractValidator<TInput>` per input | `src/AppTemplate.Api/Features/Projects/ProjectValidators.cs` |
| `Create<Aggregate>.cs` | The first action. `Load` validates, calls `<Aggregate>.Create(<Aggregate>Id.From(ctx.NewId()), …)` and adds it to `ctx.Db.<Aggregates>`; `Apply` returns `new Success()` | `src/AppTemplate.Api/Features/Projects/CreateProject.cs` |
| `Get<Aggregate>.cs` | A `[Query]` returning the DTO or `<area>.not_found`, so agents can read what they created | `src/AppTemplate.Api/Features/Projects/GetProject.cs` |

Follow `skill:add-action` for each action. Nothing needs registering: the registry and the validator scan find them.

Give the queries `Permission = "<area>.read"` and the mutations `Permission = "<area>.write"`. Only `admin` has a new permission, so decide with the user which other roles get it and add it to their rows in `src/AppTemplate.Api/Auth/RolePermissions.cs`.

History is automatic: every committed event of the new aggregate is stored, and `get_history` accepts its CLR type name (`aggregateType: "<Aggregate>"`) at once. Its events need `[Event("<aggregate>.<verb>", 1)]` (`skill:domain-modeling`). Renaming the aggregate class later orphans its stored history, so pick the name with care.

## 4. The architecture guards turn on

If `skill:remove-example` ran, six architecture tests have been reporting as skipped. They re-enable automatically (`tests/AppTemplate.Architecture.Tests/GuardConditions.cs`): the aggregate guards once the Domain has a concrete `AggregateRoot<>` subclass, the action guards once the Api has an `[Action]` or `[Query]`. Do not edit them. Run `dotnet test --project tests/AppTemplate.Architecture.Tests` and expect 0 skipped. These tests must pass now: entities have no public setters, VOs are sealed, the registry builds, `Version` is a concurrency token, and every action has a covered test class.

## 5. Tests: `tests/AppTemplate.Api.Tests/Features/<Aggregates>/`

1. `<Aggregate>TestBase.cs`: `public abstract class <Aggregate>TestBase : ApiTestBase` with `protected override ApiFactory CreateFactory() => new(includeFixtures: false);` and arrange helpers that run real actions (`Create<Aggregate>(...)` returning the id). Copy `tests/AppTemplate.Api.Tests/Features/Projects/ProjectTestBase.cs`.
2. `Create<Aggregate>Tests.cs` and `Get<Aggregate>Tests.cs` with `[Covers]` for every case (`skill:tdd`). For a create, the stale case is a state change between preview and execute that makes the create fail, such as another create taking the same unique name: execute returns `preview.stale` (reason `domain_error`). See `Execute_SameNameCreatedSincePreview_ReturnsStale` in `tests/AppTemplate.Api.Tests/Features/Projects/CreateProjectTests.cs`. A create with no such rule still needs a `Case.Stale` test; executing its token twice returns `preview.already_executed`.
3. Optional VO unit tests in `tests/AppTemplate.Api.Tests/Domain/`.

## 6. Contract, UI, verify

```bash
scripts/update-openapi.sh
cd src/web && npm run gen:api
```

Add a page with `skill:frontend-feature`, with a `<HistoryButton aggregateType="<Aggregate>" …>` on each entity it shows. Then `scripts/verify.sh` must print `VERIFY OK`.

## Done when

- [ ] `AggregateRoots_VersionIsConcurrencyToken` and `CoverageTests` pass and none of them is skipped.
- [ ] `PersistenceTests.Model_AfterMigrations_HasNoPendingChanges` passes.
- [ ] `scripts/verify.sh` printed `VERIFY OK`.
