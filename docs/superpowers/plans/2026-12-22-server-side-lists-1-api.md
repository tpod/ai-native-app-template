# Server-Side Lists, Part 1: Api Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `list_projects` and `list_users` page, search, filter, sort and count on the server, through one list definition that every later list can use.

**Architecture:** A list is declared once in a static `ListDefinition<T, TInput, TSort>` and called from an ordinary query's `Run`. The definition turns the input into a filtered, stably ordered page, a total and optional counts. Text search lives in `src/AppTemplate.Api/Data`, because its translation depends on the provider. The action registry does not change.

**Tech Stack:** .NET 10, EF Core 10 (Npgsql and SQLite), FluentValidation, OneOf, xUnit v3 on Microsoft.Testing.Platform, Shouldly, Testcontainers on Podman.

**Spec:** `docs/superpowers/specs/2026-12-21-server-side-lists-design.md`

This is the first of two plans. The plan for the web part is written when part 2 of the shared UX base ("Lists and states") is merged, because it builds on those components. **The two merge together:** the pull request of this part waits for the web pull request stacked on it.

## Global Constraints

- Input fields, all optional: `page` (from 1, default 1), `pageSize` (1 to 100, default 25), `search` (trimmed, blank means none, at most 200 characters), `sort`, `descending` (default false), `includeCounts` (default false).
- Output: `{ items, total, counts }`. `counts` is null unless `includeCounts` is true.
- An option's count respects the source, the search and the *other* filters, never its own filter. Options without rows are listed with 0.
- Every sort ends with the id.
- A page beyond the last returns empty `items` and the real `total`.
- Field error codes: `list.page_out_of_range`, `list.page_size_out_of_range`, `list.search_too_long`, `list.search_invalid_character`.
- Filters are enums. Values of one filter combine with "or", different filters and the search with "and". Omitted or empty means no filter.
- No provider-specific SQL outside `src/AppTemplate.Api/Data`. No raw SQL.
- Framework code and its tests never reference Projects. `list_users` is the example that stays after `skill:remove-example`.
- `get_history`, `list_outbox_deliveries`, `list_rules`, `list_webhook_events` and `list_webhook_subscriptions` do not change.
- Look up library APIs before using them (AGENTS.md, "Docs-lookup rule"). Tests come first; Shouldly only; warnings are errors.
- Commit after each task. Do not push.

## Review Focus

- A search of only spaces: it returns the whole list, not an empty one (Task 3).
- An empty filter list or the same value twice: no filter, and no doubled rows or total (Task 2).
- A row that matches two chosen values of a collection filter, such as an admin who is also a member: it appears once and counts once in `total` (Task 2).
- A backslash, `%` or `_` in the search text: ordinary characters on both providers (Task 1).
- An undefined number inside a filter list, such as `status: [7]`: a field error for `status[0]`, not an empty page (Task 6).

## File Structure

| File | Responsibility |
|---|---|
| `src/AppTemplate.Api/Data/TextSearch.cs` | Case-insensitive "contains" over text fields |
| `src/AppTemplate.Api/Actions/Lists/IListInput.cs` | The fields every paged input has, and the limits |
| `src/AppTemplate.Api/Actions/Lists/Page.cs` | The output |
| `src/AppTemplate.Api/Actions/Lists/ListDefinition.cs` | The definition, its builder and `ToPage` |
| `src/AppTemplate.Api/Actions/Lists/ListInputValidator.cs` | The shared rules, as a base class |
| `tests/AppTemplate.Api.Tests/Fixtures/Lists/ListedNote.cs` | Fixture entity, EF mapping and rows, also linked into the Postgres suite |
| `tests/AppTemplate.Api.Tests/Fixtures/Lists/PageNotes.cs` | Fixture input, sort and definition, also linked into the Postgres suite |
| `tests/AppTemplate.Api.Tests/Fixtures/Lists/PageNotesQuery.cs` | Fixture query `fixture_page_notes`, its validator and registration |
| `tests/AppTemplate.Api.Tests/Lists/` | `TextSearchTests`, `ListDefinitionTests`, `PagedQueryTests` |
| `tests/AppTemplate.Api.PostgresTests/ServerSideListTests.cs` | The same behaviour on Postgres |
| `tests/AppTemplate.Architecture.Tests/PagedQueryRuleTests.cs` | Every paged query has the shared rules and a definition that builds |

The translations used below were checked on 2026-12-22 against EF Core for both providers: a boxed id in `OrderBy`, a value object cast to `string`, `Contains` on a list of enums, `Any` over a child collection, and `GroupBy` after `SelectMany`.

---

### Task 1: Text search and the list fixture

**Files:**
- Create: `src/AppTemplate.Api/Data/TextSearch.cs`
- Create: `tests/AppTemplate.Api.Tests/Fixtures/Lists/ListedNote.cs`
- Create: `tests/AppTemplate.Api.Tests/Lists/TextSearchTests.cs`
- Create: `tests/AppTemplate.Api.PostgresTests/ServerSideListTests.cs`
- Modify: `tests/AppTemplate.Api.PostgresTests/AppTemplate.Api.PostgresTests.csproj` (link `ListedNote.cs`, `NoteId.cs` and `NoteText.cs`, as `TestUsers.cs` is linked)

**Interfaces:**
- Produces:

```csharp
// AppTemplate.Api.Data
public static class TextSearch
{
    /// <summary>Rows where at least one field contains the text, ignoring case.</summary>
    public static IQueryable<T> WhereContains<T>(this IQueryable<T> source, string text, IReadOnlyList<Expression<Func<T, object>>> fields);
}
```

```csharp
// AppTemplate.Api.Tests.Fixtures.Lists; public types only, because the file is linked into the Postgres suite
public enum NoteColour { Red, DarkGreen, Blue }
public enum NoteLabel { Urgent, Later }

public sealed class ListedNoteLabel { public NoteLabel Label { get; init; } }

public sealed class ListedNote : IAccessGrouped
{
    public required NoteId Id { get; init; }
    public required NoteText Title { get; init; }   // IsCaseInsensitive()
    public required NoteText Body { get; init; }    // plain text
    public NoteColour Colour { get; init; }         // stored as text
    public int Size { get; init; }
    public List<ListedNoteLabel> Labels { get; init; } = [];
    public required IReadOnlyList<AccessGroup> AccessGroups { get; init; }
    public static ListedNote Create(int number, string title, string body = "x", NoteColour colour = NoteColour.Red, int size = 0, NoteLabel[]? labels = null, string group = "team:a");
}

public abstract class ListedNoteContributor : IModelContributor;            // Configure is shared, SchemaSql abstract
public sealed class SqliteListedNoteContributor : ListedNoteContributor;    // TEXT ids; "Title" TEXT COLLATE NOCASE
public sealed class PostgresListedNoteContributor : ListedNoteContributor;  // uuid ids; "Title" citext; "AccessGroups" varchar(100)[]
```

`Create` derives the id from `number` (`new Guid(number, 0, 0, new byte[8])`), so ids sort in creation order on both providers. Tables: `ListedNotes`, and `ListedNoteLabels` with the key (`NoteId`, `Label`).

- [ ] **Step 1: Write the fixture and the failing tests**

`TextSearchTests` derives from `ApiTestBase` and registers `SqliteListedNoteContributor` in `ConfigureServices`. The Postgres class derives from `PostgresTestBase`, registers `PostgresListedNoteContributor` and runs its `SchemaSql` first, as `VisibleToTests` does. Both seed through `AppDbContext` and search `Title` and `Body`:

```csharp
[Theory]
[InlineData("PORTAL", new[] { "Portal" })]             // Title, another case
[InlineData("INVOICE", new[] { "Billing" })]           // Body, plain text, another case
[InlineData("100%", new[] { "100% done" })]            // not a wildcard: "1000 done" stays out
[InlineData("a_b", new[] { "a_b" })]                   // not a wildcard: "axb" stays out
[InlineData(@"c:\temp", new[] { @"C:\Temp" })]
[InlineData("nothing", new string[0])]
public async Task WhereContains_Text_MatchesLiterallyIgnoringCase(string text, string[] titles)
```

Seed the titles `Portal`, `100% done`, `1000 done`, `a_b`, `axb`, `C:\Temp`, and `Billing` with body `Customer invoice`. Compare titles with `ignoreOrder: true`. In the Postgres class add:

```csharp
[Fact]
public async Task WhereContains_LetterOutsideAscii_IgnoresCase()   // title "Ångström", text "ÅNG" and text "ång": both find it
```

- [ ] **Step 2: Run both and see them fail to compile on `WhereContains`**

Run: `dotnet build AppTemplate.slnx`
Expected: error CS1061 for `WhereContains`.

- [ ] **Step 3: Implement `WhereContains`**

Build one predicate: for each field `((string)(object)field).ToLower().Contains(text)`, joined with `OrElse`, with `text` lowered by `ToLowerInvariant()` and captured in a closure so EF sends a parameter. Strip the `Convert` to `object` that the lambda adds before casting. The cast is needed because `x.Name.Value` does not translate; say so in the comment, and that it turns `citext` into `text`, which is why both sides are lowered. Throw `ArgumentException` when `fields` is empty.

- [ ] **Step 4: Run the tests on both providers**

Run in parallel:
```bash
dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~TextSearchTests"
DOCKER_HOST=unix://$XDG_RUNTIME_DIR/podman/podman.sock dotnet test --project tests/AppTemplate.Api.PostgresTests --filter "FullyQualifiedName~ServerSideListTests"
```
Expected: both exit 0, with 6 and 7 tests. Exit code 8 means no test matched.

- [ ] **Step 5: Commit** — `feat(lists): search text in the database ignoring case`

---

### Task 2: The list definition

**Files:**
- Create: `src/AppTemplate.Api/Actions/Lists/IListInput.cs`, `Page.cs`, `ListDefinition.cs`
- Create: `tests/AppTemplate.Api.Tests/Fixtures/Lists/PageNotes.cs` (input, sort and definition; the query comes in Task 3)
- Create: `tests/AppTemplate.Api.Tests/Lists/ListDefinitionTests.cs`
- Modify: `tests/AppTemplate.Api.PostgresTests/ServerSideListTests.cs` and its csproj (link `PageNotes.cs`)

**Interfaces:**
- Consumes: `TextSearch.WhereContains`, `ListedNote`.
- Produces, in `AppTemplate.Api.Actions.Lists`:

```csharp
public static class ListLimits
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const int MaxPage = 1_000_000;
    public const int MaxSearchLength = 200;
}

public interface IListInput<TSort> where TSort : struct, Enum
{
    int? Page { get; }
    int? PageSize { get; }
    string? Search { get; }
    TSort? Sort { get; }
    bool? Descending { get; }
    bool? IncludeCounts { get; }
}

public sealed record Page<TRow>(
    IReadOnlyList<TRow> Items,
    int Total,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>? Counts);

public static class ListDefinition
{
    public static ListDefinitionBuilder<T, TInput, TSort> For<T, TInput, TSort>(Expression<Func<T, object>> id)
        where T : class where TInput : IListInput<TSort> where TSort : struct, Enum;
}

public sealed class ListDefinitionBuilder<T, TInput, TSort>
{
    public ListDefinitionBuilder<T, TInput, TSort> Search(params Expression<Func<T, object>>[] fields);
    public ListDefinitionBuilder<T, TInput, TSort> Filter<TValue>(Expression<Func<TInput, IReadOnlyList<TValue>?>> values, Expression<Func<T, TValue>> column) where TValue : struct, Enum;
    public ListDefinitionBuilder<T, TInput, TSort> FilterAny<TValue>(Expression<Func<TInput, IReadOnlyList<TValue>?>> values, Expression<Func<T, IEnumerable<TValue>>> column) where TValue : struct, Enum;
    public ListDefinitionBuilder<T, TInput, TSort> Sort<TKey>(TSort sort, Expression<Func<T, TKey>> key);
    /// <summary>Throws InvalidOperationException when a TSort member has no Sort or two, or a filter is declared twice.</summary>
    public ListDefinition<T, TInput, TSort> Build();
}

public sealed class ListDefinition<T, TInput, TSort>
{
    public Task<Page<TRow>> ToPage<TRow>(IQueryable<T> source, TInput input, Expression<Func<T, TRow>> row, CancellationToken ct);
}
```

`Build()` is not in the spec's sketch. It is what makes an undeclared sort fail when the definition is made. The first declared sort is the default.

- Produces, in the fixture:

```csharp
public enum NoteSort { Title, Size }

public sealed record PageNotesInput(
    IReadOnlyList<NoteColour>? Colour = null, IReadOnlyList<NoteLabel>? Label = null,
    int? Page = null, int? PageSize = null, string? Search = null, NoteSort? Sort = null, bool? Descending = null, bool? IncludeCounts = null)
    : IListInput<NoteSort>;

public sealed record PagedNoteDto(Guid Id, string Title, int Size);

public static class NoteList
{
    public static readonly ListDefinition<ListedNote, PageNotesInput, NoteSort> Definition;  // search Title and Body, filters Colour and Label
    public static readonly Expression<Func<ListedNote, PagedNoteDto>> Row;
}
```

- [ ] **Step 1: Write the failing tests** in `ListDefinitionTests`, against `NoteList.Definition` and a seeded context

| Test | Seed and input | Assert |
|---|---|---|
| `ToPage_NoInput_ReturnsFirst25ByDefaultSort` | 30 notes `n01`…`n30`, created in reverse | 25 items `n01`…`n25`, `Total` 30, `Counts` null |
| `ToPage_SecondPage_ReturnsTheRest` | same, `Page: 2` | `n26`…`n30`, `Total` 30 |
| `ToPage_PageBeyondLast_ReturnsNoItemsAndRealTotal` | same, `Page: 9` | empty, `Total` 30 |
| `ToPage_EqualSortValues_ReturnsEachRowOnce` | 30 notes, all `Size` 1; `Sort: Size, PageSize: 7`, pages 1 to 5 | the 30 distinct ids in creation order; same check with `Descending: true` gives 30 distinct ids |
| `ToPage_Descending_ReversesTheSort` | sizes 1, 2, 3 | 3, 2, 1 |
| `ToPage_SearchAndFilter_CombineWithAnd` | `Search: "por"`, `Colour: [Red]`; a red and a blue "Portal", a red "Other" | only the red Portal, `Total` 1 |
| `ToPage_SeveralFilterValues_CombineWithOr` | `Colour: [Red, Blue]`, one note of each colour | 2 rows |
| `ToPage_EmptyFilter_IsNoFilter` | `Colour: []`, one of each colour | 3 rows |
| `ToPage_RepeatedFilterValue_CountsRowsOnce` | `Colour: [Red, Red]`, one of each colour | 1 row, `Total` 1 |
| `ToPage_RowMatchesTwoValuesOfCollection_ReturnedOnce` | `Label: [Urgent, Later]`, one note with both labels, one with none | 1 row, `Total` 1 |
| `ToPage_GroupedSource_TotalAndCountsHideOtherGroups` | source `.VisibleTo(access)` for `team:a`; 2 notes in `team:a`, 1 in `team:b`, all red | `Total` 2, `counts.colour.red` 2 |
| `Build_SortMemberWithoutKey_Throws` | a builder with only `NoteSort.Title` | `InvalidOperationException` that names `Size` |
| `Build_SortDeclaredTwice_Throws` | `Title` twice | `InvalidOperationException` that names `Title` |

The count rule, in full:

```csharp
[Fact]
public async Task ToPage_IncludeCounts_IgnoresOnlyTheOptionsOwnFilter()
{
    await Seed(
        ListedNote.Create(1, "a", colour: NoteColour.Red, labels: [NoteLabel.Urgent, NoteLabel.Later]),
        ListedNote.Create(2, "a", colour: NoteColour.DarkGreen, labels: [NoteLabel.Urgent]),
        ListedNote.Create(3, "a", colour: NoteColour.Red),
        ListedNote.Create(4, "z", colour: NoteColour.Red, labels: [NoteLabel.Urgent]));

    var page = await ToPage(new PageNotesInput(Colour: [NoteColour.Red], Label: [NoteLabel.Urgent], Search: "a", IncludeCounts: true));

    page.Total.ShouldBe(1);
    var counts = page.Counts.ShouldNotBeNull();
    counts.Keys.ShouldBe(["colour", "label"], ignoreOrder: true);
    counts["colour"].ShouldBe(new Dictionary<string, int> { ["red"] = 1, ["dark_green"] = 1, ["blue"] = 0 }, ignoreOrder: true);
    counts["label"].ShouldBe(new Dictionary<string, int> { ["urgent"] = 1, ["later"] = 1 }, ignoreOrder: true);
}
```

`Create`'s default body is `x`, so the search `a` matches titles only.

In the Postgres class add one test each for: default page and total, every `NoteSort` in both directions, `EqualSortValues`, both filters, and the count rule above.

- [ ] **Step 2: Run `dotnet build AppTemplate.slnx`** — expected: errors for the missing types.

- [ ] **Step 3: Implement the three files**

- `ToPage` filters the source, then runs one count, one page query and, on request, one grouped query per filter, in that order.
- `Filter` becomes `values.Contains(column)`. `FilterAny` becomes `column.Any(v => values.Contains(v))`, never a join, so a row appears once. Its count uses `SelectMany` before `GroupBy`. A row holds each value of a collection at most once; say so in the doc comment.
- A count key is the input property's name in camelCase; an option is the enum member in `SnakeCaseLower`. Fill the options from `Enum.GetValues<TValue>()`, so those without rows get 0.
- `Descending` reverses the chosen sort. The id is always ascending.
- Doc comment on `ToPage`: a grouped type passes `.VisibleTo(ctx)`, and conditions without counts are a `Where` on the source. On `Sort`: nullable keys are not supported, because the providers place nulls differently.

- [ ] **Step 4: Run `ListDefinitionTests` and `ServerSideListTests`** with the two commands of Task 1, using the filter `FullyQualifiedName~ListDefinitionTests` in the SQLite one. Expected: exit 0 for both.

- [ ] **Step 5: Commit** — `feat(lists): page, sort, filter and count from one definition`

---

### Task 3: Validation, HTTP and MCP

**Files:**
- Create: `src/AppTemplate.Api/Actions/Lists/ListInputValidator.cs`
- Modify: `src/AppTemplate.Api/Mcp/ToolDescriptions.cs`, `src/AppTemplate.Api/Mcp/McpInstructions.cs`
- Create: `tests/AppTemplate.Api.Tests/Fixtures/Lists/PageNotesQuery.cs` (apart from `PageNotes.cs`, because the Postgres suite links only that one)
- Create: `tests/AppTemplate.Api.Tests/Lists/PagedQueryTests.cs`

**Interfaces:**
- Consumes: `IListInput<TSort>`, `ListLimits`, `Page<TRow>`, `NoteList`.
- Produces:

```csharp
// AppTemplate.Api.Actions.Lists
public abstract class ListInputValidator<TInput, TSort> : AbstractValidator<TInput>
    where TInput : IListInput<TSort> where TSort : struct, Enum
{
    protected ListInputValidator();                                   // the shared rules
    /// <summary>Every value of a filter must be a member of its enum. The suggestion names them in snake_case.</summary>
    protected void Filter<TValue>(Expression<Func<TInput, IReadOnlyList<TValue>?>> values) where TValue : struct, Enum;
}

// ToolDescriptions
public const string PagedNote = "Returns one page, not the whole list: total is the number of matching rows on all pages. Narrow with search and filters before reading more pages (page, pageSize up to 100). includeCounts adds the number of rows per filter option.";
```

- Produces in the fixture: `[Query("fixture_page_notes", "Test fixture: page through the notes the caller may see.", Permission = "history.read")] PageNotes`, `PageNotesInputValidator`, and `PageNotesFixture.Register(IServiceCollection)`, opt-in like `GroupedNoteFixture`, so the tool list of other tests stays the same. `Run` passes `ctx.Db.Set<ListedNote>().AsNoTracking().VisibleTo(ctx)`.

- [ ] **Step 1: Write the failing tests** in `PagedQueryTests : ApiTestBase`

```csharp
[Theory]
[InlineData("""{ "page": 0 }""", "page", "list.page_out_of_range")]
[InlineData("""{ "page": 1000001 }""", "page", "list.page_out_of_range")]
[InlineData("""{ "pageSize": 0 }""", "pageSize", "list.page_size_out_of_range")]
[InlineData("""{ "pageSize": 101 }""", "pageSize", "list.page_size_out_of_range")]
[InlineData("""{ "search": "a\u0000b" }""", "search", "list.search_invalid_character")]
[InlineData("""{ "sort": 9 }""", "sort", "sort.enum")]
[InlineData("""{ "colour": [0, 9] }""", "colour[1]", "colour.enum")]
public async Task Query_InvalidListInput_ReturnsFieldError(string json, string field, string code)
```

(`Query` takes an object: pass `JsonNode.Parse(json)!`.) And:

- `Query_SearchOf201Characters_ReturnsSearchTooLong`: `list.search_too_long`; 200 characters succeed.
- `Query_BlankSearch_ReturnsEverything`: `search = "   "` over 2 notes gives `total` 2.
- `Query_SearchWithSpacesAround_IsTrimmed`: `" portal "` finds `Portal`.
- `Query_NoInput_ReturnsPageShape`: the body has `items`, `total` and `counts`, and `counts` is `null`.
- `Query_MemberOfOneGroup_TotalAndCountsHideOtherGroups`: with `TestAccessGroups` as in `GroupedAccessTests`, 1 of 2 notes is visible, so `total` is 1 and the counts sum to 1.
- `CallTool_PagedQuery_ReturnsItemsTotalAndCounts`: over MCP with `includeCounts: true`, `structuredContent` holds all three at the top level, not nested under another `items`.
- `ListTools_PagedQuery_SaysItIsOnePageAndNeedsNoField`: the description contains `ToolDescriptions.PagedNote`, and the input schema has no `required` entries.
- `ListTools_FullList_DoesNotMentionPages`: `fixture_list_notes` does not contain `PagedNote`.

- [ ] **Step 2: Run `--filter "FullyQualifiedName~PagedQueryTests"`** — expected: it does not compile without the validator.

- [ ] **Step 3: Implement**

- The search length is measured after trimming, and `ToPage` trims too.
- Suggestions, exact: page "Use a page from 1; total and pageSize say how many there are.", pageSize "Use a pageSize from 1 to 100, or omit it for 25.", length "Search for at most 200 characters.", NUL "Remove the NUL character (U+0000).". Build the numbers from `ListLimits`.
- `ToolDescriptions.For` adds `PagedNote` after the action's description when `d.OutputType` is a closed `Page<>`. This covers MCP and OpenAPI, so no author can forget it.
- `McpInstructions`, after the paragraph on `items`: "Some lists are paged. Their result also has total, the number of matching rows on all pages; never treat one page as the whole list. Rows can move between pages while data changes, so reading every page is not an exact snapshot."

- [ ] **Step 4: Run `scripts/verify.sh api`** — expected: `STAGE OK`.

- [ ] **Step 5: Commit** — `feat(lists): validate paged input and tell agents about pages`

---

### Task 4: Sort users by name the same way everywhere

**Files:**
- Modify: `src/AppTemplate.Api/Data/UserConfiguration.cs`
- Create: migrations `UserNameCaseInsensitive` for both providers
- Test: `tests/AppTemplate.Api.Tests/Features/Users/ListUsersTests.cs`, `tests/AppTemplate.Api.PostgresTests/ServerSideListTests.cs`

- [ ] **Step 1: Write the failing test** `Query_MixedCaseNames_SortsIgnoringCase`: users `Zoe`, `bob` and `Anna` beside `test-admin` give `Anna`, `bob`, `test-admin`, `Zoe`. In the Postgres class, two users named `Sam` and `sam` can both exist, and the names sort the same way.

- [ ] **Step 2: Run it** with `--filter "FullyQualifiedName~ListUsersTests"`. Expected: FAIL on SQLite, where capitals sort first.

- [ ] **Step 3: Add `.IsCaseInsensitive()` to `Name`, then run `scripts/add-migration.sh UserNameCaseInsensitive`**

Read both migrations. Postgres: only `AlterColumn` on `Users.Name` to `citext`. SQLite: only a collation change; EF rebuilds the table, and `UserLogins` and `UserRoles` must keep their rows. `Down` restores `varchar(100)` on Postgres.

- [ ] **Step 4: Run `scripts/verify.sh api` and then `scripts/verify.sh db`** — expected: `STAGE OK` twice.

- [ ] **Step 5: Commit** — `feat(users): sort names without regard to case`

---

### Task 5: `list_users` (breaking)

Follow `skill:change-action-contract`.

**Files:**
- Modify: `src/AppTemplate.Api/Features/Users/ListUsers.cs`, `UserValidators.cs`
- Modify: `src/AppTemplate.Api/Auth/AuthErrors.cs`, `src/AppTemplate.Domain/Users/User.cs`, `src/AppTemplate.Domain/Users/UserErrors.cs` (suggestions)
- Create: `tests/AppTemplate.Architecture.Tests/PagedQueryRuleTests.cs`
- Modify tests: `ListUsersTests.cs`, `UserTestBase.cs`, `Auth/Dev/DevHeaderTests.cs`, `Actions/AuthorizationTests.cs`
- Modify web: `src/web/openapi.json`, `src/web/src/api/schema.d.ts`, `src/web/src/pages/users-page.tsx`, `src/web/e2e/{theme,accessibility,shell}.spec.ts`

**Interfaces:**
- Consumes: everything from Tasks 2 and 3.
- Produces:

```csharp
public enum UserSort { Name }

public sealed record ListUsersInput(
    IReadOnlyList<Role>? Role = null,
    int? Page = null, int? PageSize = null, string? Search = null, UserSort? Sort = null, bool? Descending = null, bool? IncludeCounts = null)
    : IListInput<UserSort>;
// ListUsers : IQuery<ListUsersInput, Page<UserDto>>; ListUsersInputValidator : ListInputValidator<ListUsersInput, UserSort>
```

- [ ] **Step 1: Write the failing tests**

In `ListUsersTests`: change the existing tests to read `items`, and add
- `Query_RoleFilter_ReturnsOnlyHolders`: `role = ["admin"]` returns only `test-admin`, `total` 1.
- `Query_IncludeCounts_CountsAUserUnderEachRole`: `zoe` is member and viewer, `bob` has no role: `admin` 1, `member` 1, `viewer` 1, `total` 3.
- `Query_Search_MatchesPartOfTheName`.
- `Query_UndefinedRole_ReturnsValidationFailed`: `role = [9]` gives `role[0]` / `role.enum`, with `[Covers("list_users", "validation.failed")]`.
- The existing check that roles come back in enum order stays, with a user granted `viewer` before `member`.

`UserTestBase.GetUser` finds the user on any page: `pageSize = 100` and assert `total` is at most 100.

`PagedQueryRuleTests`, over `CoverageTests.BuildRegistry()`:

```csharp
[Fact] public void PagedQueries_ValidatorExtendsListInputValidator()  // every query whose OutputType is Page<>
[Fact] public void PagedQueries_DefinitionBuilds()                    // RuntimeHelpers.RunClassConstructor(handler.TypeHandle) does not throw
```

Both first assert that there is at least one paged query. `list_users` stays in every app, so they need no skip.

- [ ] **Step 2: Run them** — expected: FAIL, because the body is an array and no query is paged.

- [ ] **Step 3: Implement**

- Search on `Name`, `FilterAny` on `Roles`, sort by `Name`. Put `Roles` in enum order in memory after `ToPage`: the database stores names as text, so ordering there would be alphabetical.
- Description: "List users with their roles, ordered by name. Search matches part of the name; role keeps users who hold at least one of the given roles."
- Suggestions that say "list_users shows who they are" or "who has the admin role" become "list_users with role [\"admin\"] shows who they are". "list_users returns valid user ids" becomes "search list_users for the user's name to find the id". Update the string that `AuthorizationTests` expects.

- [ ] **Step 4: Update the client**

```bash
scripts/update-openapi.sh
cd src/web && npm run gen:api
```

`git diff src/web/openapi.json` must show only `list_users`, its input, `Page` of users and `UserSort`. In `users-page.tsx` read `data.data.items` and type the row as `QueryResult<'list_users'>['items'][number]`. In the e2e specs mock `{ items: [...], total: n, counts: null }`. Nothing else in the web app changes here; paging controls belong to part 2.

- [ ] **Step 5: Run `scripts/verify.sh api`, `scripts/verify.sh web` and `scripts/verify.sh e2e`** — expected: `STAGE OK` three times.

- [ ] **Step 6: Commit** — `feat(users)!: page list_users on the server`, with the footer `BREAKING CHANGE: list_users returns one page as { items, total, counts } instead of an array of every user.`

---

### Task 6: `list_projects` (breaking)

**Files:**
- Modify: `src/AppTemplate.Api/Features/Projects/ListProjects.cs`, `ProjectValidators.cs`
- Modify: `src/AppTemplate.Domain/Projects/ProjectErrors.cs` (suggestions)
- Modify tests: `ListProjectsTests.cs`, `CreateProjectTests.cs`, `tests/AppTemplate.Api.PostgresTests/ProjectNamesTests.cs`
- Modify web: `openapi.json`, `schema.d.ts`, `src/web/src/pages/projects-page.tsx`, `src/web/e2e/projects.spec.ts`

**Interfaces:**
- Produces:

```csharp
public enum ProjectSort { Name, Status, TaskCount, OpenTaskCount }

public sealed record ListProjectsInput(
    IReadOnlyList<ProjectStatus>? Status = null,
    int? Page = null, int? PageSize = null, string? Search = null, ProjectSort? Sort = null, bool? Descending = null, bool? IncludeCounts = null)
    : IListInput<ProjectSort>;
// ListProjects : IQuery<ListProjectsInput, Page<ProjectSummaryDto>>
```

- [ ] **Step 1: Write the failing tests**

- Existing tests read `items`, and send `status = new[] { "archived" }`.
- `Query_UndefinedStatusNumber_ReturnsValidationFailed`: `status = [7]` gives `status[0]` / `status.enum`.
- `Query_SortByOpenTasksDescending_PutsMostOpenFirst`: `sort = "open_task_count"`, `descending = true`, with 2, 0 and 1 open tasks.
- `Query_Search_FindsProjectInAnotherCase`: `"PORT"` finds `Customer portal`.
- `Query_IncludeCounts_CountsBothStatuses`: `status = ["active"]` with 2 active and 1 archived gives `total` 2, `active` 2, `archived` 1.
- `Query_StatusAsPlainText_IsMalformed`: the old form `status = "archived"` answers `400 request.malformed`, so an old caller gets an error and not a wrong list.
- Postgres `ProjectNamesTests`: search `PORT` finds `Customer portal` on `citext`, and all four sorts return 200.

- [ ] **Step 2: Run `--filter "FullyQualifiedName~ListProjectsTests"`** — expected: FAIL.

- [ ] **Step 3: Implement** as in the spec's example, plus the sorts for `Status` and `TaskCount`. Description: "List projects, by default ordered by name. Search matches part of the name; status keeps projects in any of the given statuses (active, archived)." Suggestions: "Choose a different name; search list_projects for the name to see which exist." and "Search list_projects for the project's name to find its id."

- [ ] **Step 4: Update the client** as in Task 5, step 4. In `projects-page.tsx` send `status: status ? [status] : null` and read `items`.

- [ ] **Step 5: Run the stages `api`, `db`, `web` and `e2e`** — expected: `STAGE OK` four times.

- [ ] **Step 6: Commit** — `feat(projects)!: page list_projects on the server`, with the footer `BREAKING CHANGE: list_projects returns one page as { items, total, counts } instead of an array of every project, and status takes a list of values.`

---

### Task 7: Documentation and the final check

**Files:**
- Modify: `AGENTS.md`, `.claude/rules/error-handling.md`, `.claude/rules/testing.md`
- Modify: `.claude/skills/{add-action,add-access-groups,change-action-contract,domain-modeling,frontend-feature,remove-example}/SKILL.md`
- Modify: `docs/superpowers/specs/2026-12-18-live-updates-design.md`

- [ ] **Step 1: Update `AGENTS.md`**

- Architecture map: `Lists/` in the `Actions/` line; `Fixtures/Lists/` beside `Fixtures/Notes/`, also in the framework test rule.
- A new section "Lists" after "Preview protocol": when a list is paged and when it loads in full (the rule from the spec), the input and output, the count rule, that logs use a cursor, that the source carries `.VisibleTo(ctx)`, and that search scans the table.
- The example suggestion under "Errors" follows the new text of `ProjectErrors.cs`; so do `error-handling.md` and `domain-modeling`.

- [ ] **Step 2: Update the skills**

- `add-action`: a paged query, with the `ListProjects` files as the worked example, `ListInputValidator`, and the tests it needs (page shape, each filter, counts, an undefined filter value).
- `add-access-groups`: `VisibleTo` on the source covers `items`, `total` and `counts`; test all three with a user outside the group.
- `change-action-contract`: turning a full list into a paged one is breaking, also over MCP, where the shape looks the same.
- `frontend-feature`: rows are `QueryResult<'list_projects'>['items'][number]`. Leave the rest to part 2.
- `remove-example`: check its steps against the new files. The fixture and `list_users` stay.

- [ ] **Step 3: In the live updates spec**, under "Lists and prefetch", replace the first and last bullets with one line: "Paging, sorting and `DataTable` server mode: see `2026-12-21-server-side-lists-design.md`."

- [ ] **Step 4: Search for text that still describes the old lists**

Run: `git grep -nE "list_projects shows|list_users shows|list_users returns|list_projects returns" -- . ':!docs/superpowers'`
Expected: every hit is still true, or fixed.

- [ ] **Step 5: Run `scripts/verify.sh`** — expected: `VERIFY OK`.

- [ ] **Step 6: Try it as an agent**

Start `dotnet run --project src/AppTemplate.AppHost` in the background. Through the `app` MCP server, read the descriptions of `list_projects` and `list_users`, create three projects, then call `list_projects` with `pageSize: 2`, `includeCounts: true`, and again with `page: 2`. Expected: 2 rows, then 1, with `total` 3 both times on an empty database. Stop the AppHost.

- [ ] **Step 7: Commit** — `docs: describe server-side lists`

The branch then waits for part 2. Do not open a pull request that merges on its own.
