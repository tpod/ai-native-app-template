using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// Operations that agents may not use. Not part of <see cref="NoteFixture.Register"/>: tests that need them call
/// <see cref="Register"/> from <c>ConfigureServices</c>.
/// </summary>
public static class PeopleOnlyNoteFixture
{
    public static void Register(IServiceCollection services)
        => services.Configure<ActionRegistryOptions>(o =>
        {
            o.Types.Add(typeof(CreatePeopleOnlyNote));
            o.Types.Add(typeof(ListPeopleOnlyNotes));
        });
}

public sealed record CreatePeopleOnlyNoteInput(string Text);

[Action("fixture_people_only_note", "Test fixture: create a note, for people only.", Permission = "notes.write", PeopleOnly = true)]
public sealed class CreatePeopleOnlyNote : IMutation<CreatePeopleOnlyNoteInput, Note>
{
    public Task<OneOf<Note, ValidationFailed>> Load(CreatePeopleOnlyNoteInput input, ActionContext ctx)
        => new CreateNote().Load(new CreateNoteInput(input.Text), ctx);

    public Task<OneOf<Success>> Apply(Note target, CreatePeopleOnlyNoteInput input, ActionContext ctx)
        => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(Note target, CreatePeopleOnlyNoteInput input) => $"Create note '{target.Text.Value}'";

    public object ToResult(Note target) => NoteDto.From(target);
}

public sealed record ListPeopleOnlyNotesInput;

[Query("fixture_people_only_notes", "Test fixture: list nothing, for people only.", Permission = "notes.read", PeopleOnly = true)]
public sealed class ListPeopleOnlyNotes : IQuery<ListPeopleOnlyNotesInput, IReadOnlyList<NoteDto>>
{
    public Task<OneOf<IReadOnlyList<NoteDto>>> Run(ListPeopleOnlyNotesInput input, ActionContext ctx)
        => Task.FromResult(OneOf<IReadOnlyList<NoteDto>>.FromT0([]));
}
