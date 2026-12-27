using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// A note with moments that the caller chooses, so with any offset. Not part of <see cref="NoteFixture.Register"/>:
/// tests that need it call <see cref="Register"/> from <c>ConfigureServices</c>.
/// </summary>
public static class ScheduledNoteFixture
{
    public static void Register(IServiceCollection services)
    {
        services.Configure<ActionRegistryOptions>(o => o.Types.Add(typeof(CreateScheduledNote)));
        services.AddSingleton<IModelContributor, ScheduledNoteModelContributor>();
    }
}

[ReadPermission("notes.read")]
public sealed class ScheduledNote : AggregateRoot<NoteId>
{
    // EF only.
    private ScheduledNote()
    {
    }

    private ScheduledNote(NoteId id, DateTimeOffset dueAt, DateTimeOffset? remindAt)
    {
        Id = id;
        DueAt = dueAt;
        RemindAt = remindAt;
    }

    public DateTimeOffset DueAt { get; private set; }

    public DateTimeOffset? RemindAt { get; private set; }

    public static ScheduledNote Create(NoteId id, DateTimeOffset dueAt, DateTimeOffset? remindAt = null)
    {
        var note = new ScheduledNote(id, dueAt, remindAt);
        note.Raise(new ScheduledNoteCreated(id.Value, dueAt, remindAt));
        return note;
    }
}

[Event("scheduled_note.created", 1)]
public sealed record ScheduledNoteCreated(Guid NoteId, DateTimeOffset DueAt, DateTimeOffset? RemindAt) : IDomainEvent;

public sealed record CreateScheduledNoteInput(DateTimeOffset DueAt, DateTimeOffset? RemindAt = null);

[Action("fixture_create_scheduled_note", "Test fixture: create a note with a due time.", Permission = "notes.write")]
public sealed class CreateScheduledNote : IMutation<CreateScheduledNoteInput, ScheduledNote>
{
    public Task<OneOf<ScheduledNote>> Load(CreateScheduledNoteInput input, ActionContext ctx)
    {
        var note = ScheduledNote.Create(NoteId.From(ctx.NewId()), input.DueAt, input.RemindAt);
        ctx.Db.Add(note);
        return Task.FromResult<OneOf<ScheduledNote>>(note);
    }

    public Task<OneOf<Success>> Apply(ScheduledNote target, CreateScheduledNoteInput input, ActionContext ctx)
        => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(ScheduledNote target, CreateScheduledNoteInput input) => "Create a scheduled note";

    public object ToResult(ScheduledNote target) => new { id = target.Id.Value };
}

public sealed class ScheduledNoteModelContributor : IModelContributor
{
    public string SchemaSql => """
        CREATE TABLE "ScheduledNotes" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ScheduledNotes" PRIMARY KEY,
            "DueAt" TEXT NOT NULL,
            "RemindAt" TEXT NULL,
            "Version" INTEGER NOT NULL
        );
        """;

    public void Configure(ModelBuilder modelBuilder)
        => modelBuilder.Entity<ScheduledNote>(b =>
        {
            b.ToTable("ScheduledNotes");
            b.HasKey(n => n.Id);
            b.Property(n => n.Id)
                .HasConversion(new ValueConverter<NoteId, Guid>(v => v.Value, v => NoteId.FromTrusted(v)))
                .ValueGeneratedNever();
            b.Property(n => n.Version).IsConcurrencyToken();
            b.Ignore(n => n.DomainEvents);
        });
}
