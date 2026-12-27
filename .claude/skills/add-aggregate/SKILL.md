---
name: add-aggregate
description: Use when adding a new aggregate root (a new kind of thing with its own id, table and actions), including its id value object, EF configuration, migration and first action.
---

# Add an aggregate root

Replace `<Aggregate>` with the singular PascalCase name (`Invoice`), `<Aggregates>` with the plural (`Invoices`) and `<area>` with the snake_case error area (`invoice`). Mirror the Buildings example file for file. Details per step are in `skill:domain-modeling`, `skill:ef-core`, `skill:add-action` and `skill:tdd`. Write the tests of step 5 before the code they test.

## 1. Domain: `src/AppTemplate.Domain/<Aggregates>/`

| File | Content | Example |
|---|---|---|
| `<Aggregate>Id.cs` | `public readonly record struct <Aggregate>Id : IValueObject<<Aggregate>Id, Guid>` with a private constructor, `Value`, `From(Guid)` and `FromTrusted(Guid)` | `src/AppTemplate.Domain/Buildings/BuildingId.cs` |
| One file per VO | `sealed record`, private constructor, `Create` returning `OneOf<TVo, ValidationError>`, `FromTrusted` | `src/AppTemplate.Domain/Buildings/BuildingName.cs` |
| `<Aggregate>.cs` | `public sealed class <Aggregate> : AggregateRoot<<Aggregate>Id>`, a private EF constructor, a static `Create(...)` returning OneOf, behavior methods returning OneOf | `src/AppTemplate.Domain/Buildings/Building.cs` |
| `<Aggregate>Errors.cs` | At least `[Error("<area>.not_found", ErrorKind.NotFound, "<Aggregate> not found")]` | `src/AppTemplate.Domain/Buildings/BuildingErrors.cs` |
| `<Aggregate>Events.cs` | `<Aggregate>Created` and other past-tense events implementing `IDomainEvent`, or `IWebhookEvent` when webhooks may receive them | `src/AppTemplate.Domain/Buildings/BuildingEvents.cs` |

Put `[ReadPermission("<area>.read")]` on the root. `get_history` and `check_rules` work on every aggregate, so they ask for this permission as well as their own. `AggregateRoots_AllDeclareWellFormedReadPermission` fails without it.

**Who may see a record?** Ask the user. Usually everyone with `<area>.read` sees every record, and nothing more is needed. When users may see only some records, such as those of their own team, follow `skill:add-access-groups` beside this skill: it changes the root, the queries, the create action and the page.

The Domain project references only OneOf. Do not add packages to it.

## 2. Persistence: `src/AppTemplate.Api/Data/`

1. Add `<Aggregate>Configuration.cs`: an `internal sealed class` implementing `IEntityTypeConfiguration<<Aggregate>>`. Copy the checklist from `src/AppTemplate.Api/Data/BuildingConfiguration.cs`: `ToTable`, `HasKey`, `ValueGeneratedNever()` on the id, `Version` as concurrency token, `Ignore(x => x.DomainEvents)`, column lengths from the VO constants, child collections through their backing field.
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
| `<Aggregate>Lookup.cs` | `internal static class` with `Find(Guid id, ActionContext ctx)` returning the tracked aggregate (with `Include` for children) or null | `src/AppTemplate.Api/Features/Buildings/BuildingLookup.cs` |
| `<Aggregate>Dtos.cs` | `<Aggregate>Dto` with `static From(<Aggregate>)`, returned by mutations and the get query; a summary DTO for lists | `src/AppTemplate.Api/Features/Buildings/BuildingDtos.cs` |
| `<Aggregate>Validators.cs` | One `AbstractValidator<TInput>` per input | `src/AppTemplate.Api/Features/Buildings/BuildingValidators.cs` |
| `Create<Aggregate>.cs` | The first action. `Load` validates, calls `<Aggregate>.Create(<Aggregate>Id.From(ctx.NewId()), …)` and adds it to `ctx.Db.<Aggregates>`; `Apply` returns `new Success()` | `src/AppTemplate.Api/Features/Buildings/CreateBuilding.cs` |
| `Get<Aggregate>.cs` | A `[Query]` returning the DTO or `<area>.not_found`, so agents can read what they created | `src/AppTemplate.Api/Features/Buildings/GetBuilding.cs` |

Follow `skill:add-action` for each action. Nothing needs registering: the registry and the validator scan find them.

Give the queries `Permission = "<area>.read"` and the mutations `Permission = "<area>.write"`. Only `admin` has a new permission, so decide with the user which other roles get it and add it to their rows in `src/AppTemplate.Api/Auth/RolePermissions.cs`.

History is automatic: every committed event of the new aggregate is stored, and `get_history` accepts its CLR type name (`aggregateType: "<Aggregate>"`) at once. Its events need `[Event("<aggregate>.<verb>", 1)]` (`skill:domain-modeling`). Renaming the aggregate class later orphans its stored history, so pick the name with care.

Give its records a name for `list_activity` and the Activity page: a class that implements `IRecordNames` in the feature folder, as `src/AppTemplate.Api/Features/Buildings/BuildingRecordNames.cs`. It is found by itself. The name reaches everyone who may read the record's history, so leave out what may be secret, such as the path of a URL.

## 4. The architecture guards turn on

If `skill:remove-example` ran, one architecture test reports as skipped: `CaseInsensitiveText_IsMappedOnBothProviders`. It re-enables automatically (`tests/AppTemplate.Architecture.Tests/GuardConditions.cs`) once a property uses `IsCaseInsensitive()`; do not edit it. The aggregate and action guards already run on the framework's own aggregates. Run `dotnet test --project tests/AppTemplate.Architecture.Tests` and expect no other skipped test. These tests must pass now: entities have no public setters, VOs are sealed, the registry builds, `Version` is a concurrency token, and every action has a covered test class.

## 5. Tests: `tests/AppTemplate.Api.Tests/Features/<Aggregates>/`

1. `<Aggregate>TestBase.cs`: `public abstract class <Aggregate>TestBase : ApiTestBase` with `protected override ApiFactory CreateFactory() => new(includeFixtures: false);` and arrange helpers that run real actions (`Create<Aggregate>(...)` returning the id). Copy `tests/AppTemplate.Api.Tests/Features/Housing/HousingTestBase.cs`.
2. `Create<Aggregate>Tests.cs` and `Get<Aggregate>Tests.cs` with `[Covers]` for every case (`skill:tdd`). For a create, the stale case is a state change between preview and execute that makes the create fail, such as another create taking the same unique name: execute returns `preview.stale` (reason `domain_error`). See `Execute_SameNameCreatedSincePreview_ReturnsStale` in `tests/AppTemplate.Api.Tests/Features/Housing/Buildings/CreateBuildingTests.cs`. A create with no such rule still needs a `Case.Stale` test; executing its token twice returns `preview.already_executed`.
3. Optional VO unit tests in `tests/AppTemplate.Api.Tests/Domain/`.

## 6. Contract, UI, verify

```bash
scripts/update-openapi.sh
cd src/web && npm run gen:api
```

Add a page with `skill:frontend-feature`, with `<RecentChanges>` on the record's own page and `historyItem` in the menu of each row. Add the type to `recordTypes` in `src/web/src/lib/records.ts`. Its queries are defined in a file of their own, such as `src/web/src/api/housing-queries.ts`, under the aggregate's type name. Give the page's line in `src/web/src/lib/nav.ts` a `preload` with the list it opens on. Then `scripts/verify.sh` must print `VERIFY OK`.

## Done when

- [ ] `AggregateRoots_VersionIsConcurrencyToken` and `CoverageTests` pass and none of them is skipped.
- [ ] `PersistenceTests.Model_AfterMigrations_HasNoPendingChanges` passes.
- [ ] `scripts/verify.sh` printed `VERIFY OK`.
