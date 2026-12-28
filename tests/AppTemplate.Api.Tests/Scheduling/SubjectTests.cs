using System.Net;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

/// <summary>A framework entity that belongs to a record of any type: the record gets the event, the version and the access check.</summary>
public sealed class SubjectTests : ApiTestBase
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        GroupedNoteFixture.Register(services);
        SubjectNoteFixture.Register(services);
    }

    [Fact]
    public async Task Execute_NoteSubject_StoresHistoryOnTheNote()
    {
        var id = await CreateNote();

        var (_, e) = await PreviewAndExecute("fixture_tag_any", new { subjectType = "Note", subjectId = id, tag = "x" });

        e.ShouldSucceed();
        e.Body.GetProperty("result").GetProperty("version").GetInt32().ShouldBe(2);
        var row = await NewestHistory("note_tag.added");
        row.AggregateType.ShouldBe("Note");
        row.AggregateId.ShouldBe(id);
        row.AggregateVersion.ShouldBe(2);
    }

    [Fact]
    public async Task Execute_GroupedSubject_StoresItsAccessGroups()
    {
        var id = await CreateGroupedNote("team:a");

        var (_, e) = await PreviewAndExecute("fixture_tag_any", new { subjectType = "GroupedNote", subjectId = id, tag = "x" });

        e.ShouldSucceed();
        (await NewestHistory("note_tag.added")).AccessGroups.ShouldBe("team:a");
    }

    [Fact]
    public async Task Execute_GroupedSubjectOutsideTheCallersGroups_IsForbidden()
    {
        var id = await CreateGroupedNote("team:a");
        var outsider = Factory.CreateUser("vera", Role.Viewer);
        Factory.Services.GetRequiredService<TestAccessGroups>().Set(outsider, "team:b");
        SignInAs(outsider);

        var p = await Preview("fixture_tag_any", new { subjectType = "GroupedNote", subjectId = id, tag = "x" });

        p.ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Execute_SubjectChangedSincePreview_IsStale()
    {
        var id = await CreateNote();
        var input = new { subjectType = "Note", subjectId = id, tag = "x" };
        var p = await Preview("fixture_tag_any", input);
        (await PreviewAndExecute("fixture_edit_note", new { noteId = id, text = "changed" })).execute.ShouldSucceed();

        var e = await Execute("fixture_tag_any", input, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        e.Body.GetProperty("details").GetProperty("reason").GetString().ShouldBe("version_changed");
    }

    [Theory]
    [InlineData("Nothing", "5d3f1a52-0000-0000-0000-000000000000")]
    [InlineData("NoteTag", "5d3f1a52-0000-0000-0000-000000000000")]
    [InlineData("Note", "5d3f1a52-0000-0000-0000-000000000000")]
    [InlineData("Note", "not-an-id")]
    public async Task Preview_SubjectThatDoesNotExist_IsNotFound(string type, string id)
        => (await Preview("fixture_tag_any", new { subjectType = type, subjectId = id, tag = "x" }))
            .ShouldFailWith("note_tag.subject_missing", HttpStatusCode.NotFound);

    [Fact]
    public async Task Tools_ActionOverAnyRoot_IsListedWithItsSchema()
    {
        await using var mcp = await ConnectMcpAsync();
        var tools = await mcp.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var openApi = await Client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        tools.Select(t => t.Name).ShouldContain("preview_fixture_tag_any");
        openApi.ShouldContain("/api/actions/fixture_tag_any/preview");
    }

    private async Task<string> CreateNote()
    {
        var (p, e) = await PreviewAndExecute("fixture_create_note", new { text = "note" });
        e.ShouldSucceed();
        return IdFromChanges(p);
    }

    private async Task<string> CreateGroupedNote(string group)
    {
        var (p, e) = await PreviewAndExecute("fixture_create_grouped_note", new { text = "note", group });
        e.ShouldSucceed();
        return IdFromChanges(p, "GroupedNote");
    }

    private async Task<HistoryEntry> NewestHistory(string eventType)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.AsNoTracking()
            .Where(h => h.EventType == eventType).OrderByDescending(h => h.Id).FirstAsync(TestContext.Current.CancellationToken);
    }
}
