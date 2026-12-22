using System.Net;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Actions;

/// <summary>An execute that changes several aggregates treats each one as it treats a single target.</summary>
public sealed class MultiAggregateTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
        => services.Configure<ActionRegistryOptions>(o => o.Types.AddRange(MultiNoteFixtures.Types));

    [Fact]
    public async Task Execute_EditTwoNotes_BumpsBothVersions()
    {
        var first = await CreateNote("one");
        var second = await CreateNote("two");

        (await PreviewAndExecute("fixture_edit_two_notes", new { noteId = first, otherNoteId = second, text = "both" }))
            .execute.ShouldSucceed();

        (await NoteVersion(first)).ShouldBe(2);
        (await NoteVersion(second)).ShouldBe(2);
    }

    [Fact]
    public async Task Execute_EditTwoNotes_RecordsEachNotesNewVersionInHistory()
    {
        var first = await CreateNote("one");
        var second = await CreateNote("two");

        (await PreviewAndExecute("fixture_edit_two_notes", new { noteId = first, otherNoteId = second, text = "both" }))
            .execute.ShouldSucceed();

        var edits = (await Rows()).Where(r => r.EventType == "note.edited").ToList();
        edits.Count.ShouldBe(2);
        edits.Select(r => r.AggregateId).ShouldBe([first, second], ignoreOrder: true);
        edits.ShouldAllBe(r => r.AggregateVersion == 2);
        edits.Select(r => r.ExecutionId).Distinct().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Execute_EditTwoNotes_ReturnsBothAggregatesAsInHistory()
    {
        var first = await CreateNote("one");
        var second = await CreateNote("two");

        var (_, e) = await PreviewAndExecute("fixture_edit_two_notes", new { noteId = first, otherNoteId = second, text = "both" });

        e.ShouldSucceed();
        var aggregates = Aggregates(e);
        aggregates.Count.ShouldBe(2);
        aggregates.Select(a => a.Id).ShouldBe([first, second], ignoreOrder: true);
        aggregates.ShouldAllBe(a => a.Version == 2);
        aggregates.ShouldBe(
            (await Rows()).Where(r => r.EventType == "note.edited").Select(r => (r.AggregateType, r.AggregateId, r.AggregateVersion)));
    }

    [Fact]
    public async Task Execute_CreateNote_ReturnsTheNewAggregate()
    {
        var (p, e) = await PreviewAndExecute("fixture_create_note", new { text = "one" });

        e.ShouldSucceed();
        var aggregate = Aggregates(e).ShouldHaveSingleItem();
        aggregate.Id.ShouldBe(IdFromChanges(p));
        aggregate.Version.ShouldBe((await Rows()).ShouldHaveSingleItem().AggregateVersion);
    }

    [Fact]
    public async Task Execute_NothingChanged_ReturnsNoAggregates()
    {
        var note = await CreateNote("same");

        var (_, e) = await PreviewAndExecute("fixture_edit_note", new { noteId = note, text = "same" });

        e.ShouldSucceed();
        Aggregates(e).ShouldBeEmpty();
    }

    [Fact]
    public async Task Execute_SeveralEventsOnOneNote_ReturnsItOnce()
    {
        var note = await CreateNote("one");

        var (_, e) = await PreviewAndExecute("fixture_edit_note_twice", new { noteId = note, text = "two" });

        e.ShouldSucceed();
        (await Rows()).Count(r => r.EventType == "note.edited").ShouldBe(2);
        Aggregates(e).ShouldHaveSingleItem().Id.ShouldBe(note);
    }

    [Fact]
    public async Task Execute_SecondNoteEditedSincePreview_ReturnsStaleVersionChanged()
    {
        var first = await CreateNote("one");
        var second = await CreateNote("two");
        var p = await Preview("fixture_edit_two_notes", new { noteId = first, otherNoteId = second, text = "both" });
        p.ShouldSucceed();
        (await PreviewAndExecute("fixture_edit_note", new { noteId = second, text = "meanwhile" })).execute.ShouldSucceed();

        var e = await Execute("fixture_edit_two_notes", new { noteId = first, otherNoteId = second, text = "both" }, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        e.Body.GetProperty("details").GetProperty("reason").GetString().ShouldBe("version_changed");
    }

    [Fact]
    public async Task Preview_SecondNoteChangedWithoutEvent_FailsUnexpected()
    {
        var first = await CreateNote("one");
        var second = await CreateNote("two");

        (await Preview("fixture_edit_note_touch_other", new { noteId = first, otherNoteId = second, text = "both" }))
            .ShouldFailWith("internal.unexpected", HttpStatusCode.InternalServerError);
    }

    private async Task<string> CreateNote(string text)
    {
        var (p, e) = await PreviewAndExecute("fixture_create_note", new { text });
        e.ShouldSucceed();
        return IdFromChanges(p);
    }

    private static List<(string Type, string Id, int Version)> Aggregates(ApiResponse execute)
        => execute.Body.GetProperty("aggregates").EnumerateArray()
            .Select(a => (a.GetProperty("type").GetString()!, a.GetProperty("id").GetString()!, a.GetProperty("version").GetInt32()))
            .ToList();

    private async Task<int> NoteVersion(string id)
    {
        var q = await Query("fixture_get_note", new { noteId = id });
        q.ShouldSucceed();
        return q.Body.GetProperty("version").GetInt32();
    }

    private async Task<List<HistoryEntry>> Rows()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.OrderBy(h => h.Id).ToListAsync(Ct);
    }
}
