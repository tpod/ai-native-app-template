using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Lists;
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
