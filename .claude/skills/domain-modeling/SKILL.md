---
name: domain-modeling
description: Use when designing or changing value objects, aggregate behavior, domain errors or domain events in src/AppTemplate.Domain. Template-specific delta on the kit's ddd skill.
---

# Domain modeling

Base: `dotnet-claude-kit:ddd`. Differences in this template:

- **OneOf, never `Result`.** Domain methods return `OneOf<Success, E1, …>` or `OneOf<T, E1, …>`. Never define or use a `Result`/`Result<T>` type, including `OneOf.Types.Result`. `NoResultType_IsDefinedOrUsed` fails the build if you do.
- **Value objects validate in `Create`, not in a constructor.** Private constructor, `static Create(...)` returning `OneOf<TVo, ValidationError>`.
- **Errors are `AppError` records with `[Error]`**, not exceptions and not strings.
- **Events implement our `IDomainEvent`**, not Mediator `INotification`. The Domain project references only OneOf (`Domain_References_OnlyOneOf`).
- **No repositories, no domain services that query.** Actions load data and pass it in.

Building blocks live in `src/AppTemplate.Domain/Common/`: `AggregateRoot<TId>`, `Entity<TId>`, `IValueObject<TSelf, TValue>`, `AppError`, `ErrorAttribute`, `ErrorKind`, `ValidationError`, `ValidationFailed`, `IDomainEvent`.

## Value objects

The shape, with the checks written out. `src/AppTemplate.Domain/Buildings/BuildingName.cs` gets them from `PlainText.Check` (`src/AppTemplate.Domain/Common/PlainText.cs`), which also refuses control characters; use that for a line of text:

```csharp
public sealed record BuildingName : IValueObject<BuildingName, string>
{
    public const int MaxLength = 100;
    private BuildingName(string value) => Value = value;
    public string Value { get; }

    public static OneOf<BuildingName, ValidationError> Create(string? raw)
    {
        var trimmed = raw?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            return new ValidationError("building_name.empty", "Building name is empty.", "Provide a non-blank building name.");
        …
        return new BuildingName(trimmed);
    }

    public static BuildingName FromTrusted(string value) => new(value); // persistence only, skips validation
}
```

- `sealed`, no public constructor with parameters. `ValueObjects_AreSealedWithoutPublicParameterizedConstructors` enforces it.
- Normalize in `Create` (trim, case rules) so equality is meaningful.
- `ValidationError(Code, Message, Suggestion)`: the code is `<vo_snake>.<problem>` and matches `^[a-z_]+\.[a-z_]+$`.
- Expose limits as constants (`MaxLength`). EF mapping and validators reuse them.
- Implementing `IValueObject<TSelf, TValue>` is what lets `ValueObjectConventions` map the VO to one column automatically (`skill:ef-core`). The validator reuses `Create` through `MustBeValid` (`skill:add-action`).
- Ids are `readonly record struct` VOs with `From` and `FromTrusted`. See `src/AppTemplate.Domain/Buildings/BuildingId.cs`.
- Multi-value VOs (an address, a money amount) are `sealed record`s with `Create` too, but they do not implement `IValueObject`. Map them as EF complex types (`skill:ef-core`).

## Aggregates and entities

Copy `src/AppTemplate.Domain/Buildings/Building.cs`:

- Derive from `AggregateRoot<TId>`. It provides `Id`, `Version`, `DomainEvents` and `Raise`. Never touch `Version`; the pipeline increments it on execute when something changed.
- Properties use `{ get; private set; }`. `DomainEntities_HaveNoPublicSetters` rejects public setters and init accessors.
- A private parameterless constructor for EF (`private Building() => Name = null!;`), plus a private constructor used by the static factory.
- Creation is a static factory returning OneOf: `Building.Create(BuildingId id, BuildingName name, BuildingAddress address, BuildingId? currentHolderOfName)`.
- Child collections: a private `List<T>` field exposed as `IReadOnlyList<T>`. Child entities (`src/AppTemplate.Domain/Contractors/Certificate.cs`, in `Contractor`) have `internal` constructors and mutators, so only the aggregate changes them.
- Each behavior method checks invariants in order and returns the first error, for example wrong status, then a missing row (`Repair.Close`, `Contractor.RemoveCertificate`).
- A no-op returns `Success` without changing state or raising an event.

### DB-dependent checks are parameters

The domain never queries. The action loads what the rule needs and passes it in:

```csharp
// Action (Api): src/AppTemplate.Api/Features/Buildings/RenameBuilding.cs
var holder = await BuildingLookup.FindNameHolder(name, ctx);
return target.Rename(name, holder) …

// Domain: the rule itself
if (currentHolderOfName is { } holder && holder != Id) return new BuildingNameTaken(name.Value, holder);
```

Name the parameter after what it means (`currentHolderOfName`), not how it was fetched.

## Domain errors

In `src/AppTemplate.Domain/<Aggregate>/<Aggregate>Errors.cs`, like `src/AppTemplate.Domain/Buildings/BuildingErrors.cs`:

```csharp
[Error("building.name_taken", ErrorKind.Conflict, "Building name already taken")]
public sealed record BuildingNameTaken(string Name, BuildingId ExistingBuildingId) : AppError
{
    public override string Message => $"An active building named '{Name}' already exists.";
    public override string Suggestion => "Choose a different name; search list_buildings for the name to see which exist.";
    public override object? Details => new { name = Name, existingBuildingId = ExistingBuildingId.Value };
}
```

- Code `area.snake_case`, unique across the solution (`ErrorCodes_AreUniqueAndWellFormed`). The title is stable; never put data in it.
- `ErrorKind` sets the HTTP status: Validation 422, NotFound 404, Conflict 409 (state clash), Precondition 409 (a precondition the caller must refresh), BadRequest 400, Forbidden 403, Unexpected 500.
- `Message` is for humans and may include values. `Details` is a small camelCase object an agent can act on: ids, the conflicting value. Never put secrets or whole entities in it.
- **A good `Suggestion`** is the next step the caller can take, names the tool that helps, and never restates the error:
  - Good: "Choose a different name; search list_buildings for the name to see which exist."
  - Good: "Check the ids; get_contractor lists the contractor's certificates."
  - Bad: "The building name is already taken." (restates the error)
  - Bad: "Try again." (retrying cannot help a conflict)
- Do not create an error for something the validator already guarantees. Do create one for every rule the aggregate enforces.

## Domain events

In `src/AppTemplate.Domain/<Aggregate>/<Aggregate>Events.cs`: past-tense `sealed record`s implementing `IDomainEvent`, carrying primitive ids and values. Each has a stable name and payload version:

```csharp
[Event("building.renamed", 1)]
public sealed record BuildingRenamed(Guid BuildingId, string OldName, string NewName) : IDomainEvent;
```

- **Choose the marker.** `IWebhookEvent` (an `IDomainEvent`) lets webhooks receive the event, so its whole payload may leave the app. Use plain `IDomainEvent` for anything a receiver must not see; handlers, publishers and history still get it.
- **Every method that changes state raises an event.** A preview or execute that changes state without one fails as `internal.unexpected` and commits nothing, because history must be complete.
- Raise them inside the behavior method, only when state changed.
- They appear in the preview as `sideEffects`, and every committed one is stored as a history row (`get_history`).
- Name events `<aggregate>.<past_tense_verb>`; child-entity events use the root's prefix (`contractor.certificate_added`). `EventNameTests` requires `[Event]`, a well-formed name and uniqueness.
- The name and payload are a history contract: rows keep them forever. Never rename an event's `[Event]` name. When the payload changes incompatibly (a field removed, renamed or retyped), bump the version; adding an optional field does not need a bump.
- **Put the grounds of a decision in the payload.** History stores what set a change off (its cause) by itself, but not why the domain decided as it did. When a rule, a limit or a wait decided it, the event says so, for example `[Event("ticket.escalated", 1)] TicketEscalated(Guid TicketId, string Rule, int WaitedHours, int LimitHours)`. A branch not taken or a wait leaves no row unless it raises an event of its own.
- Carry the ids a reader needs to filter on, such as `TaskId` on task events; the UI's history filter matches on them.
- Handlers implement `IDomainEventHandler<TEvent>` (`src/AppTemplate.Api/Actions/Events/IDomainEventHandler.cs`) in the Api, carry `[Subscriber("stable-name")]` and register in `src/AppTemplate.Api/Program.cs` with `builder.Services.AddEventHandler<NotifyOnRename>();`.
- Handlers run after the commit, delivered by the outbox worker in their own scope, at least once and in order per aggregate. A failure is retried with backoff and never affects the execute's response. Make handlers idempotent (AGENTS.md, "Outbox and side effects"). A handler that changes state calls `ActionRunner` without a cause: the change is linked to the event it handles.

## Anti-patterns

| Don't | Do |
|---|---|
| Anemic entity with public setters; the action sets fields | A behavior method on the aggregate that enforces the rule |
| Business rules in the action's `Apply` (`if (target.Status == Archived) return …`) | Rules in the domain method; the action only converts input, loads data and calls it |
| The domain calling the database or a service | The action loads the data and passes it in as a parameter |
| `throw new InvalidOperationException` for a rule violation | Return an `AppError` record through OneOf |
| Public VO constructor or validation in the constructor | Private constructor + `Create` returning OneOf |
| One generic `DomainError(string code)` | One record per code with typed `Details` |
| Calling `IncrementVersion` or `SaveChanges` from the domain | Leave both to the pipeline |
