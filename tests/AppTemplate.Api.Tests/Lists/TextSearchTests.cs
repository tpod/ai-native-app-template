using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Lists;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Lists;

/// <summary>The same cases run on Postgres in <c>ServerSideListTests</c>: each provider translates the search differently.</summary>
public sealed class TextSearchTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IModelContributor, SqliteListedNoteContributor>();

    [Theory]
    [InlineData("PORTAL", new[] { "Portal" })]
    [InlineData("INVOICE", new[] { "Billing" })]
    [InlineData("100%", new[] { "100% done" })]
    [InlineData("a_b", new[] { "a_b" })]
    [InlineData(@"c:\temp", new[] { @"C:\Temp" })]
    [InlineData("nothing", new string[0])]
    public async Task WhereContains_Text_MatchesLiterallyIgnoringCase(string text, string[] titles)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(
            ListedNote.Create(1, "Portal"), ListedNote.Create(2, "100% done"), ListedNote.Create(3, "1000 done"), ListedNote.Create(4, "a_b"),
            ListedNote.Create(5, "axb"), ListedNote.Create(6, @"C:\Temp"), ListedNote.Create(7, "Billing", "Customer invoice"));
        await db.SaveChangesAsync(Ct);

        var found = await db.Set<ListedNote>().AsNoTracking().WhereContains(text, [n => n.Title, n => n.Body]).ToListAsync(Ct);

        found.Select(n => n.Title.Value).ShouldBe(titles, ignoreOrder: true);
    }

    // SQLite does not ignore the case of these letters, but it must find the text as it is stored.
    [Theory]
    [InlineData("Ångström")]
    [InlineData("İbrahim")]
    public async Task WhereContains_ExactTextOutsideAscii_FindsIt(string title)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(ListedNote.Create(1, title), ListedNote.Create(2, "Other"));
        await db.SaveChangesAsync(Ct);

        var found = await db.Set<ListedNote>().AsNoTracking().WhereContains(title, [n => n.Title]).ToListAsync(Ct);

        found.Select(n => n.Title.Value).ShouldBe([title]);
    }

    [Fact]
    public void WhereContains_NoFields_Throws()
        => Should.Throw<ArgumentException>(() => Array.Empty<ListedNote>().AsQueryable().WhereContains("a", []));
}
