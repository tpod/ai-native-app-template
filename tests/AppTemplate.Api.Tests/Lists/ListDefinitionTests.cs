using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Lists;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Lists;

public sealed class ListDefinitionTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IModelContributor, SqliteListedNoteContributor>();

    [Fact]
    public async Task ToPage_NoInput_ReturnsFirst25ByDefaultSort()
    {
        await Seed(Thirty());

        var page = await ToPage(new PageNotesInput());

        page.Items.Select(n => n.Title).ShouldBe(Titles(1, 25));
        page.Total.ShouldBe(30);
        page.Counts.ShouldBeNull();
    }

    [Fact]
    public async Task ToPage_SecondPage_ReturnsTheRest()
    {
        await Seed(Thirty());

        var page = await ToPage(new PageNotesInput(Page: 2));

        page.Items.Select(n => n.Title).ShouldBe(Titles(26, 5));
        page.Total.ShouldBe(30);
    }

    [Fact]
    public async Task ToPage_PageBeyondLast_ReturnsNoItemsAndRealTotal()
    {
        await Seed(Thirty());

        var page = await ToPage(new PageNotesInput(Page: 9));

        page.Items.ShouldBeEmpty();
        page.Total.ShouldBe(30);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ToPage_EqualSortValues_ReturnsEachRowOnce(bool descending)
    {
        // Added in reverse, so that insertion order cannot pass for the id order.
        var notes = Enumerable.Range(1, 30).Reverse().Select(i => ListedNote.Create(i, $"n{i:00}", size: 1)).ToArray();
        await Seed(notes);

        List<Guid> ids = [];
        for (var page = 1; page <= 5; page++)
        {
            ids.AddRange((await ToPage(new PageNotesInput(Page: page, PageSize: 7, Sort: NoteSort.Size, Descending: descending))).Items.Select(n => n.Id));
        }

        ids.ShouldBe(notes.Reverse().Select(n => n.Id.Value));
    }

    [Fact]
    public async Task ToPage_Descending_ReversesTheSort()
    {
        await Seed(ListedNote.Create(1, "a", size: 2), ListedNote.Create(2, "b", size: 3), ListedNote.Create(3, "c", size: 1));

        var page = await ToPage(new PageNotesInput(Sort: NoteSort.Size, Descending: true));

        page.Items.Select(n => n.Size).ShouldBe([3, 2, 1]);
    }

    [Theory]
    [InlineData(false, new[] { "one", "two", "without" })]
    [InlineData(true, new[] { "two", "one", "without" })]
    public async Task ToPage_SortNullsLast_PutsRowsWithoutTheValueLast(bool descending, string[] titles)
    {
        await Seed(ListedNote.Create(1, "without", size: 0), ListedNote.Create(2, "two", size: 2), ListedNote.Create(3, "one", size: 1));

        var page = await ToPage(new PageNotesInput(Sort: NoteSort.Size, Descending: descending), definition: NoteList.SizeCanBeMissing);

        page.Items.Select(n => n.Title).ShouldBe(titles);
    }

    [Fact]
    public async Task ToPage_SearchAndFilter_CombineWithAnd()
    {
        await Seed(
            ListedNote.Create(1, "Portal", size: 1), ListedNote.Create(2, "Portal", colour: NoteColour.Blue, size: 2), ListedNote.Create(3, "Other", size: 3));

        var page = await ToPage(new PageNotesInput(Colour: [NoteColour.Red], Search: "por"));

        page.Items.ShouldHaveSingleItem().Size.ShouldBe(1);
        page.Total.ShouldBe(1);
    }

    [Fact]
    public async Task ToPage_SeveralFilterValues_CombineWithOr()
    {
        await Seed(OneOfEachColour());

        var page = await ToPage(new PageNotesInput(Colour: [NoteColour.Red, NoteColour.Blue]));

        page.Items.Select(n => n.Title).ShouldBe(["blue", "red"]);
    }

    [Fact]
    public async Task ToPage_EmptyFilter_IsNoFilter()
    {
        await Seed(OneOfEachColour());

        (await ToPage(new PageNotesInput(Colour: []))).Total.ShouldBe(3);
    }

    [Fact]
    public async Task ToPage_RepeatedFilterValue_CountsRowsOnce()
    {
        await Seed(OneOfEachColour());

        var page = await ToPage(new PageNotesInput(Colour: [NoteColour.Red, NoteColour.Red]));

        page.Items.ShouldHaveSingleItem();
        page.Total.ShouldBe(1);
    }

    [Fact]
    public async Task ToPage_RowMatchesTwoValuesOfCollection_ReturnedOnce()
    {
        await Seed(ListedNote.Create(1, "both", labels: [NoteLabel.Urgent, NoteLabel.Later]), ListedNote.Create(2, "none"));

        var page = await ToPage(new PageNotesInput(Label: [NoteLabel.Urgent, NoteLabel.Later]));

        page.Items.ShouldHaveSingleItem().Title.ShouldBe("both");
        page.Total.ShouldBe(1);
    }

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

    [Fact]
    public async Task ToPage_GroupedSource_TotalAndCountsHideOtherGroups()
    {
        await Seed(ListedNote.Create(1, "a"), ListedNote.Create(2, "b"), ListedNote.Create(3, "c", group: "team:b"));
        var access = new RecordAccess(
            new CurrentUser(UserId.From(Guid.NewGuid()), new HashSet<Role> { Role.Member }, AppScopes.All),
            new HashSet<AccessGroup> { AccessGroup.Create("team:a").AsT0 });

        var page = await ToPage(new PageNotesInput(IncludeCounts: true), source => source.VisibleTo(access));

        page.Items.Select(n => n.Title).ShouldBe(["a", "b"]);
        page.Total.ShouldBe(2);
        page.Counts.ShouldNotBeNull()["colour"]["red"].ShouldBe(2);
    }

    [Fact]
    public void Build_SortMemberWithoutKey_Throws()
        => Should.Throw<InvalidOperationException>(() => NewList().Sort(NoteSort.Title, n => n.Title).Build()).Message.ShouldContain("Size");

    [Fact]
    public void Build_SortDeclaredTwice_Throws()
        => Should.Throw<InvalidOperationException>(() => NewList()
            .Sort(NoteSort.Title, n => n.Title).Sort(NoteSort.Size, n => n.Size).Sort(NoteSort.Title, n => n.Body).Build())
            .Message.ShouldContain("Title");

    [Fact]
    public void Build_FilterDeclaredTwice_Throws()
        => Should.Throw<InvalidOperationException>(() => NewList()
            .Sort(NoteSort.Title, n => n.Title).Sort(NoteSort.Size, n => n.Size)
            .Filter(i => i.Colour, n => n.Colour).Filter(i => i.Colour, n => n.Colour).Build())
            .Message.ShouldContain("colour");

    [Fact]
    public void FilterAny_OptionsMissAValue_Throws()
        => Should.Throw<InvalidOperationException>(() => ListDefinition.For<ListedNote, PartialLabelInput, NoteSort>(n => n.Id)
            .FilterAny(i => i.Label, n => n.Labels.Select(l => l.Label), none: PartialLabel.None))
            .Message.ShouldContain("Later");

    private enum PartialLabel
    {
        Urgent,
        None,
    }

    private sealed record PartialLabelInput(
        IReadOnlyList<PartialLabel>? Label = null,
        int? Page = null,
        int? PageSize = null,
        string? Search = null,
        NoteSort? Sort = null,
        bool? Descending = null,
        bool? IncludeCounts = null) : IListInput<NoteSort>;

    private static ListDefinitionBuilder<ListedNote, PageNotesInput, NoteSort> NewList()
        => ListDefinition.For<ListedNote, PageNotesInput, NoteSort>(n => n.Id);

    private static ListedNote[] Thirty() => [.. Enumerable.Range(1, 30).Reverse().Select(i => ListedNote.Create(i, $"n{i:00}"))];

    private static IEnumerable<string> Titles(int start, int count) => Enumerable.Range(start, count).Select(i => $"n{i:00}");

    private static ListedNote[] OneOfEachColour() =>
    [
        ListedNote.Create(1, "red", colour: NoteColour.Red),
        ListedNote.Create(2, "green", colour: NoteColour.DarkGreen),
        ListedNote.Create(3, "blue", colour: NoteColour.Blue),
    ];

    private async Task Seed(params ListedNote[] notes)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(notes);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<Page<PagedNoteDto>> ToPage(
        PageNotesInput input,
        Func<IQueryable<ListedNote>, IQueryable<ListedNote>>? narrow = null,
        ListDefinition<ListedNote, PageNotesInput, NoteSort>? definition = null)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var source = scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<ListedNote>().AsNoTracking();
        return await (definition ?? NoteList.Definition).ToPage(narrow is null ? source : narrow(source), input, NoteList.Row, Ct);
    }
}
