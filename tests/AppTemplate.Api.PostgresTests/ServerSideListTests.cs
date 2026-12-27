using System.Net;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Lists;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>Search, sorting, filters and counts of a server-side list, whose SQL differs per provider.</summary>
public sealed class ServerSideListTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    protected override void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IModelContributor, PostgresListedNoteContributor>();

    [Theory]
    [InlineData("PORTAL", new[] { "Portal" })]
    [InlineData("INVOICE", new[] { "Billing" })]
    [InlineData("100%", new[] { "100% done" })]
    [InlineData("a_b", new[] { "a_b" })]
    [InlineData(@"c:\temp", new[] { @"C:\Temp" })]
    [InlineData("nothing", new string[0])]
    public async Task WhereContains_Text_MatchesLiterallyIgnoringCase(string text, string[] titles)
        => (await Search(text,
            ListedNote.Create(1, "Portal"), ListedNote.Create(2, "100% done"), ListedNote.Create(3, "1000 done"), ListedNote.Create(4, "a_b"),
            ListedNote.Create(5, "axb"), ListedNote.Create(6, @"C:\Temp"), ListedNote.Create(7, "Billing", "Customer invoice")))
            .ShouldBe(titles, ignoreOrder: true);

    [Theory]
    [InlineData("ÅNG")]
    [InlineData("ång")]
    public async Task WhereContains_LetterOutsideAscii_IgnoresCase(string text)
        => (await Search(text, ListedNote.Create(1, "Ångström"), ListedNote.Create(2, "Angle"))).ShouldBe(["Ångström"]);

    // .NET and Postgres lower this letter differently, so only one of them may do it.
    [Fact]
    public async Task WhereContains_ExactTextOutsideAscii_FindsIt()
        => (await Search("İbrahim", ListedNote.Create(1, "İbrahim"), ListedNote.Create(2, "Other"))).ShouldBe(["İbrahim"]);

    [Fact]
    public async Task ToPage_NoInput_ReturnsFirst25AndTotal()
    {
        var page = await ToPage(new PageNotesInput(), [.. Enumerable.Range(1, 30).Reverse().Select(i => ListedNote.Create(i, $"n{i:00}"))]);

        page.Items.Select(n => n.Title).ShouldBe(Enumerable.Range(1, 25).Select(i => $"n{i:00}"));
        page.Total.ShouldBe(30);
    }

    [Theory]
    [InlineData(NoteSort.Title, false, new[] { "alpha", "Beta", "charlie" })]
    [InlineData(NoteSort.Title, true, new[] { "charlie", "Beta", "alpha" })]
    [InlineData(NoteSort.Size, false, new[] { "Beta", "charlie", "alpha" })]
    [InlineData(NoteSort.Size, true, new[] { "alpha", "charlie", "Beta" })]
    public async Task ToPage_Sort_OrdersRows(NoteSort sort, bool descending, string[] titles)
    {
        var page = await ToPage(
            new PageNotesInput(Sort: sort, Descending: descending),
            ListedNote.Create(1, "charlie", size: 2), ListedNote.Create(2, "Beta", size: 1), ListedNote.Create(3, "alpha", size: 3));

        page.Items.Select(n => n.Title).ShouldBe(titles);
    }

    [Theory]
    [InlineData(false, new[] { "one", "two", "without" })]
    [InlineData(true, new[] { "two", "one", "without" })]
    public async Task ToPage_SortNullsLast_PutsRowsWithoutTheValueLast(bool descending, string[] titles)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = await Seed(scope, ListedNote.Create(1, "without", size: 0), ListedNote.Create(2, "two", size: 2), ListedNote.Create(3, "one", size: 1));

        var page = await NoteList.SizeCanBeMissing.ToPage(
            db.Set<ListedNote>().AsNoTracking(), new PageNotesInput(Sort: NoteSort.Size, Descending: descending), NoteList.Row, Ct);

        page.Items.Select(n => n.Title).ShouldBe(titles);
    }

    [Fact]
    public async Task ToPage_EqualSortValues_ReturnsEachRowOnce()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = await Seed(scope, [.. Enumerable.Range(1, 30).Reverse().Select(i => ListedNote.Create(i, $"n{i:00}", size: 1))]);

        List<string> titles = [];
        for (var number = 1; number <= 5; number++)
        {
            var page = await NoteList.Definition.ToPage(
                db.Set<ListedNote>().AsNoTracking(), new PageNotesInput(Page: number, PageSize: 7, Sort: NoteSort.Size), NoteList.Row, Ct);
            titles.AddRange(page.Items.Select(n => n.Title));
        }

        titles.ShouldBe(Enumerable.Range(1, 30).Select(i => $"n{i:00}"));
    }

    [Fact]
    public async Task ToPage_FiltersAndCounts_IgnoreOnlyTheOptionsOwnFilter()
    {
        var page = await ToPage(
            new PageNotesInput(Colour: [NoteColour.Red], Label: [NoteLabel.Urgent], Search: "a", IncludeCounts: true),
            ListedNote.Create(1, "a", colour: NoteColour.Red, labels: [NoteLabel.Urgent, NoteLabel.Later]),
            ListedNote.Create(2, "a", colour: NoteColour.DarkGreen, labels: [NoteLabel.Urgent]),
            ListedNote.Create(3, "a", colour: NoteColour.Red),
            ListedNote.Create(4, "z", colour: NoteColour.Red, labels: [NoteLabel.Urgent]));

        page.Total.ShouldBe(1);
        var counts = page.Counts.ShouldNotBeNull();
        counts["colour"].ShouldBe(new Dictionary<string, int> { ["red"] = 1, ["dark_green"] = 1, ["blue"] = 0 }, ignoreOrder: true);
        counts["label"].ShouldBe(new Dictionary<string, int> { ["urgent"] = 1, ["later"] = 1 }, ignoreOrder: true);
    }

    [Fact]
    public async Task ListUsers_NamesDifferOnlyByCase_KeepsBothAndSortsIgnoringCase()
    {
        await using (var db = NewContext())
        {
            foreach (var name in new[] { "Zoe", "sam", "bob", "Sam", "Anna" })
            {
                TestUsers.Insert(db, name);
            }
        }

        var (status, body) = await Query("list_users", new { });

        status.ShouldBe(HttpStatusCode.OK);
        var names = body.GetProperty("items").EnumerateArray().Select(u => u.GetProperty("name").GetString()!).ToList();
        names.ShouldBe(["Anna", "bob", "Sam", "sam", TestUsers.AdminName, "Zoe"], StringComparer.OrdinalIgnoreCase);
        names.ShouldContain("Sam");
        names.ShouldContain("sam");
    }

    [Fact]
    public async Task ListUsers_NoneRole_FiltersAndCountsUsersWithoutARole()
    {
        await using (var db = NewContext())
        {
            TestUsers.Insert(db, "bob");
        }

        var (status, body) = await Query("list_users", new { role = new[] { "none" }, includeCounts = true });

        status.ShouldBe(HttpStatusCode.OK);
        body.GetProperty("items").EnumerateArray().Select(u => u.GetProperty("name").GetString()).ShouldBe(["bob"]);
        body.GetProperty("total").GetInt32().ShouldBe(1);
        var counts = body.GetProperty("counts").GetProperty("role");
        counts.GetProperty("none").GetInt32().ShouldBe(1);
        counts.GetProperty("admin").GetInt32().ShouldBe(1);
    }

    private async Task<Page<PagedNoteDto>> ToPage(PageNotesInput input, params ListedNote[] notes)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = await Seed(scope, notes);
        return await NoteList.Definition.ToPage(db.Set<ListedNote>().AsNoTracking(), input, NoteList.Row, Ct);
    }

    private async Task<List<string>> Search(string text, params ListedNote[] notes)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = await Seed(scope, notes);
        var found = await db.Set<ListedNote>().AsNoTracking().WhereContains(text, [n => n.Title, n => n.Body]).ToListAsync(Ct);
        return found.ConvertAll(n => n.Title.Value);
    }

    private static async Task<AppDbContext> Seed(AsyncServiceScope scope, params ListedNote[] notes)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync(new PostgresListedNoteContributor().SchemaSql, Ct);
        db.AddRange(notes);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        return db;
    }
}
