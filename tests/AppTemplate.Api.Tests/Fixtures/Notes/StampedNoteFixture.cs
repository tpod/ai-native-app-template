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
/// A note that records when it was committed (<see cref="ICommitStamped"/>). Not part of <see cref="NoteFixture.Register"/>:
/// tests that need it call <see cref="Register"/> from <c>ConfigureServices</c>.
/// </summary>
public static class StampedNoteFixture
{
    public static void Register(IServiceCollection services)
    {
        services.Configure<ActionRegistryOptions>(o => o.Types.Add(typeof(CreateStampedNote)));
        services.AddSingleton<IModelContributor, StampedNoteModelContributor>();
    }
}

[ReadPermission("notes.read")]
public sealed class StampedNote : AggregateRoot<NoteId>, ICommitStamped
{
    // EF only.
    private StampedNote() => Text = null!;

    private StampedNote(NoteId id, string text)
    {
        Id = id;
        Text = text;
    }

    public string Text { get; private set; }

    public DateTimeOffset? RecordedAt { get; private set; }

    public static StampedNote Create(NoteId id, string text)
    {
        var note = new StampedNote(id, text);
        note.Raise(new StampedNoteCreated(id.Value, text));
        return note;
    }

    public void StampCommit(DateTimeOffset at) => RecordedAt ??= at;
}

[Event("stamped_note.created", 1)]
public sealed record StampedNoteCreated(Guid NoteId, string Text) : IDomainEvent;

public sealed record CreateStampedNoteInput(string Text);

[Action("fixture_create_stamped_note", "Test fixture: create a note that records its commit time.", Permission = "notes.write")]
public sealed class CreateStampedNote : IMutation<CreateStampedNoteInput, StampedNote>
{
    public Task<OneOf<StampedNote>> Load(CreateStampedNoteInput input, ActionContext ctx)
    {
        var note = StampedNote.Create(NoteId.From(ctx.NewId()), input.Text);
        ctx.Db.Add(note);
        return Task.FromResult<OneOf<StampedNote>>(note);
    }

    public Task<OneOf<Success>> Apply(StampedNote target, CreateStampedNoteInput input, ActionContext ctx)
        => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(StampedNote target, CreateStampedNoteInput input) => $"Create stamped note '{target.Text}'";

    public object ToResult(StampedNote target) => new { id = target.Id.Value, recordedAt = target.RecordedAt };
}

public sealed class StampedNoteModelContributor : IModelContributor
{
    public string SchemaSql => """
        CREATE TABLE "StampedNotes" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_StampedNotes" PRIMARY KEY,
            "Text" TEXT NOT NULL,
            "RecordedAt" TEXT NULL,
            "Version" INTEGER NOT NULL
        );
        """;

    public void Configure(ModelBuilder modelBuilder)
        => modelBuilder.Entity<StampedNote>(b =>
        {
            b.ToTable("StampedNotes");
            b.HasKey(n => n.Id);
            b.Property(n => n.Id)
                .HasConversion(new ValueConverter<NoteId, Guid>(v => v.Value, v => NoteId.FromTrusted(v)))
                .ValueGeneratedNever();
            b.Property(n => n.Version).IsConcurrencyToken();
            b.Ignore(n => n.DomainEvents);
        });
}
