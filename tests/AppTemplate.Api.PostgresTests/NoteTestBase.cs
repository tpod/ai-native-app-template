using AppTemplate.Api.Tests.Fixtures.Notes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AppTemplate.Api.PostgresTests;

/// <summary>
/// Tests that need an aggregate to change, on the Notes fixture of the fast suite: <c>fixture_create_note</c>,
/// <c>fixture_edit_note</c> and the <see cref="RecordingEventHandler"/>. They stay when the example is removed.
/// </summary>
public abstract class NoteTestBase(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    /// <summary>The outbox key of <see cref="RecordingEventHandler"/>.</summary>
    protected const string RecorderKey = "handler:note-recorder";

    protected RecordingEventHandler Recorder => Services.GetRequiredService<RecordingEventHandler>();

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // The same columns as NoteModelContributor.SchemaSql, with the types Npgsql expects.
        await using var db = NewContext();
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE "Notes" (
                "Id" uuid PRIMARY KEY,
                "Text" text NOT NULL,
                "Locked" boolean NOT NULL,
                "Version" integer NOT NULL
            );
            """,
            Ct);
    }

    protected override void ConfigureServices(IServiceCollection services) => NoteFixture.Register(services);

    protected async Task<Guid> CreateNote(string text)
        => (await PreviewAndExecute("fixture_create_note", new { text })).GetProperty("result").GetProperty("id").GetGuid();

    protected Task EditNote(Guid noteId, string text) => PreviewAndExecute("fixture_edit_note", new { noteId, text });
}
