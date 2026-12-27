using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>Not part of <see cref="NoteFixture.Register"/>: the test that needs it calls <see cref="Register"/> from <c>ConfigureServices</c>.</summary>
public static class WithheldNoteFixture
{
    public static void Register(IServiceCollection services) => services.Configure<ActionRegistryOptions>(o => o.Types.Add(typeof(EditNoteBlind)));
}

public sealed record EditNoteBlindInput(Guid NoteId, string Text);

[Action("fixture_edit_note_blind", "Test fixture: replace the text of a note whose text the caller may not see.", Permission = "notes.write")]
public sealed class EditNoteBlind : IMutation<EditNoteBlindInput, Note>
{
    public async Task<OneOf<Note, NoteNotFound>> Load(EditNoteBlindInput input, ActionContext ctx)
        => await NoteFixture.FindNote(input.NoteId, ctx) is { } note ? note : new NoteNotFound(NoteId.From(input.NoteId));

    public Task<OneOf<Success, NoteLocked>> Apply(Note target, EditNoteBlindInput input, ActionContext ctx)
    {
        ctx.Withhold(target, nameof(Note.Text));
        return Task.FromResult(target.Edit(NoteText.Create(input.Text).AsT0));
    }

    public string Summarize(Note target, EditNoteBlindInput input) => "Edit a note";

    public object ToResult(Note target) => new { id = target.Id.Value };
}
