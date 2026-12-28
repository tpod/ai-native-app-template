using System.Text.Json.Nodes;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

public sealed record TagNoteInput(Guid NoteId, string Tag);

/// <summary>Its input changed twice: version 1 called the id <c>note</c>, and version 2 had no tag.</summary>
[Action("fixture_tag_note", "Test fixture: replace the text of a note with a tag.", Permission = "notes.write")]
[Schedulable(3, FormerNames = ["fixture_label_note"])]
public sealed class TagNote : IMutation<TagNoteInput, Note>, IUpgradesInput
{
    public static JsonObject UpgradeInput(int fromVersion, JsonObject input) => fromVersion switch
    {
        1 => new JsonObject { ["noteId"] = input["note"]?.DeepClone() },
        2 => new JsonObject { ["noteId"] = input["noteId"]?.DeepClone(), ["tag"] = "untagged" },
        _ => throw new ArgumentOutOfRangeException(nameof(fromVersion), fromVersion, null),
    };

    public async Task<OneOf<Note, NoteNotFound>> Load(TagNoteInput input, ActionContext ctx)
        => await NoteFixture.FindNote(input.NoteId, ctx) is { } note ? note : new NoteNotFound(NoteId.From(input.NoteId));

    public Task<OneOf<Success, NoteLocked>> Apply(Note target, TagNoteInput input, ActionContext ctx)
        => Task.FromResult(target.Edit(NoteText.Create(input.Tag).AsT0));

    public string Summarize(Note target, TagNoteInput input) => $"Tag note with '{input.Tag}'";

    public object ToResult(Note target) => NoteDto.From(target);
}
