using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// An entity that belongs to any record by type name and id (<see cref="IOwnedBySubject"/>), and the action that adds one.
/// Not part of <see cref="NoteFixture.Register"/>: tests that need it call <see cref="Register"/> from <c>ConfigureServices</c>.
/// </summary>
public static class SubjectNoteFixture
{
    public static void Register(IServiceCollection services)
    {
        services.Configure<ActionRegistryOptions>(o => o.Types.Add(typeof(TagAny)));
        services.AddSingleton<IModelContributor, NoteTagModelContributor>();
    }
}

public sealed class NoteTag(Guid id, string subjectType, string subjectId, string tag) : IOwnedBySubject
{
    public Guid Id { get; private set; } = id;

    public string SubjectType { get; private set; } = subjectType;

    public string SubjectId { get; private set; } = subjectId;

    public string Tag { get; private set; } = tag;
}

[Event("note_tag.added", 1)]
public sealed record NoteTagged(string Tag) : IDomainEvent;

public sealed record TagAnyInput(string SubjectType, string SubjectId, string Tag);

[Error("note_tag.subject_missing", ErrorKind.NotFound, "Subject not found")]
public sealed record TagSubjectMissing(string SubjectType, string SubjectId) : AppError
{
    public override string Message => $"{SubjectType} {SubjectId} does not exist.";
    public override string Suggestion => "Check the type and the id.";
    public override object? Details => new { SubjectType, SubjectId };
}

[Action("fixture_tag_any", "Test fixture: tag a record of any type.", Permission = "history.read")]
public sealed class TagAny : IMutation<TagAnyInput, IAggregateRoot>
{
    public async Task<OneOf<IAggregateRoot, TagSubjectMissing>> Load(TagAnyInput input, ActionContext ctx)
        => await SubjectLoader.FindAsync(ctx.Db, input.SubjectType, input.SubjectId, ctx.CancellationToken) is { } subject
            ? OneOf<IAggregateRoot, TagSubjectMissing>.FromT0(subject)
            : new TagSubjectMissing(input.SubjectType, input.SubjectId);

    public Task<OneOf<Success>> Apply(IAggregateRoot target, TagAnyInput input, ActionContext ctx)
    {
        ctx.Db.Add(new NoteTag(ctx.NewId(), input.SubjectType, input.SubjectId, input.Tag));
        target.RaiseFrameworkEvent(new NoteTagged(input.Tag));
        return Task.FromResult<OneOf<Success>>(new Success());
    }

    public string Summarize(IAggregateRoot target, TagAnyInput input) => $"Tag {input.SubjectType} with '{input.Tag}'";

    public object ToResult(IAggregateRoot target) => new { version = target.Version };
}

public sealed class NoteTagModelContributor : IModelContributor
{
    public string SchemaSql => """
        CREATE TABLE "NoteTags" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_NoteTags" PRIMARY KEY,
            "SubjectType" TEXT NOT NULL,
            "SubjectId" TEXT NOT NULL,
            "Tag" TEXT NOT NULL
        );
        """;

    public void Configure(ModelBuilder modelBuilder)
        => modelBuilder.Entity<NoteTag>(b =>
        {
            b.ToTable("NoteTags");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id).ValueGeneratedNever();
        });
}
