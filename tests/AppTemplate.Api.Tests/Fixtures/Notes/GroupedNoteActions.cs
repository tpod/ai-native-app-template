using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

public sealed record GroupedNoteDto(Guid Id, string Text, IReadOnlyList<string> Groups, int Version)
{
    public static GroupedNoteDto From(GroupedNote note)
        => new(note.Id.Value, note.Text.Value, [.. note.AccessGroups.Select(g => g.Value)], note.Version);
}

public sealed record CreateGroupedNoteInput(string Text, string Group);

[Action("fixture_create_grouped_note", "Test fixture: create a note in an access group.", Permission = "history.read")]
public sealed class CreateGroupedNote : IMutation<CreateGroupedNoteInput, GroupedNote>
{
    public Task<OneOf<GroupedNote>> Load(CreateGroupedNoteInput input, ActionContext ctx)
    {
        var note = GroupedNote.Create(NoteId.From(ctx.NewId()), NoteText.Create(input.Text).AsT0, AccessGroup.Create(input.Group).AsT0);
        ctx.Db.Add(note);
        return Task.FromResult<OneOf<GroupedNote>>(note);
    }

    public Task<OneOf<Success>> Apply(GroupedNote target, CreateGroupedNoteInput input, ActionContext ctx)
        => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(GroupedNote target, CreateGroupedNoteInput input) => $"Create note in {input.Group}";

    public object ToResult(GroupedNote target) => GroupedNoteDto.From(target);
}

public sealed record EditGroupedNoteInput(Guid NoteId, string Text);

[Action("fixture_edit_grouped_note", "Test fixture: edit a grouped note.", Permission = "history.read")]
public sealed class EditGroupedNote : IMutation<EditGroupedNoteInput, GroupedNote>
{
    public Task<OneOf<GroupedNote, NoteNotFound>> Load(EditGroupedNoteInput input, ActionContext ctx) => GroupedNoteFixture.Find(input.NoteId, ctx);

    public Task<OneOf<Success>> Apply(GroupedNote target, EditGroupedNoteInput input, ActionContext ctx)
    {
        target.Edit(NoteText.Create(input.Text).AsT0);
        return Task.FromResult<OneOf<Success>>(new Success());
    }

    public string Summarize(GroupedNote target, EditGroupedNoteInput input) => "Edit grouped note";

    public object ToResult(GroupedNote target) => GroupedNoteDto.From(target);
}

public sealed record EditGroupedNoteReadingOtherInput(Guid NoteId, Guid OtherNoteId, string Text);

/// <summary>Loads a second note in <c>Apply</c> and only reads it. It then fails when that note says so, which tells the caller its text.</summary>
[Action("fixture_edit_grouped_note_reading_other", "Test fixture: edit a grouped note unless another one is locked.", Permission = "history.read")]
public sealed class EditGroupedNoteReadingOther : IMutation<EditGroupedNoteReadingOtherInput, GroupedNote>
{
    public Task<OneOf<GroupedNote, NoteNotFound>> Load(EditGroupedNoteReadingOtherInput input, ActionContext ctx)
        => GroupedNoteFixture.Find(input.NoteId, ctx);

    public async Task<OneOf<Success, NoteNotFound, NoteLocked>> Apply(GroupedNote target, EditGroupedNoteReadingOtherInput input, ActionContext ctx)
    {
        if ((await GroupedNoteFixture.Find(input.OtherNoteId, ctx)).TryPickT1(out var missing, out var other))
        {
            return missing;
        }

        if (other.Text.Value == "locked")
        {
            return new NoteLocked(other.Id);
        }

        target.Edit(NoteText.Create(input.Text).AsT0);
        return new Success();
    }

    public string Summarize(GroupedNote target, EditGroupedNoteReadingOtherInput input) => "Edit grouped note";

    public object ToResult(GroupedNote target) => GroupedNoteDto.From(target);
}

public sealed record MoveGroupedNoteInput(Guid NoteId, string Group);

[Action("fixture_move_grouped_note", "Test fixture: move a note to another access group.", Permission = "history.read")]
public sealed class MoveGroupedNote : IMutation<MoveGroupedNoteInput, GroupedNote>
{
    public Task<OneOf<GroupedNote, NoteNotFound>> Load(MoveGroupedNoteInput input, ActionContext ctx) => GroupedNoteFixture.Find(input.NoteId, ctx);

    public Task<OneOf<Success>> Apply(GroupedNote target, MoveGroupedNoteInput input, ActionContext ctx)
    {
        target.MoveTo(AccessGroup.Create(input.Group).AsT0);
        return Task.FromResult<OneOf<Success>>(new Success());
    }

    public string Summarize(GroupedNote target, MoveGroupedNoteInput input) => $"Move note to {input.Group}";

    public object ToResult(GroupedNote target) => GroupedNoteDto.From(target);
}

public sealed record ShareGroupedNoteInput(Guid NoteId, string Group);

[Action("fixture_share_grouped_note", "Test fixture: let one more access group see a note.", Permission = "history.read")]
public sealed class ShareGroupedNote : IMutation<ShareGroupedNoteInput, GroupedNote>
{
    public Task<OneOf<GroupedNote, NoteNotFound>> Load(ShareGroupedNoteInput input, ActionContext ctx) => GroupedNoteFixture.Find(input.NoteId, ctx);

    public Task<OneOf<Success>> Apply(GroupedNote target, ShareGroupedNoteInput input, ActionContext ctx)
    {
        target.Share(AccessGroup.Create(input.Group).AsT0);
        return Task.FromResult<OneOf<Success>>(new Success());
    }

    public string Summarize(GroupedNote target, ShareGroupedNoteInput input) => $"Share note with {input.Group}";

    public object ToResult(GroupedNote target) => GroupedNoteDto.From(target);
}

public sealed record UnshareGroupedNoteInput(Guid NoteId, string Group);

[Action("fixture_unshare_grouped_note", "Test fixture: take one access group off a note.", Permission = "history.read")]
public sealed class UnshareGroupedNote : IMutation<UnshareGroupedNoteInput, GroupedNote>
{
    public Task<OneOf<GroupedNote, NoteNotFound>> Load(UnshareGroupedNoteInput input, ActionContext ctx) => GroupedNoteFixture.Find(input.NoteId, ctx);

    public Task<OneOf<Success>> Apply(GroupedNote target, UnshareGroupedNoteInput input, ActionContext ctx)
    {
        target.Unshare(AccessGroup.Create(input.Group).AsT0);
        return Task.FromResult<OneOf<Success>>(new Success());
    }

    public string Summarize(GroupedNote target, UnshareGroupedNoteInput input) => $"Unshare note from {input.Group}";

    public object ToResult(GroupedNote target) => GroupedNoteDto.From(target);
}

public sealed record DeleteGroupedNoteInput(Guid NoteId);

[Action("fixture_delete_grouped_note", "Test fixture: delete a grouped note.", Destructive = true, Permission = "history.read")]
public sealed class DeleteGroupedNote : IMutation<DeleteGroupedNoteInput, GroupedNote>
{
    public Task<OneOf<GroupedNote, NoteNotFound>> Load(DeleteGroupedNoteInput input, ActionContext ctx) => GroupedNoteFixture.Find(input.NoteId, ctx);

    public Task<OneOf<Success>> Apply(GroupedNote target, DeleteGroupedNoteInput input, ActionContext ctx)
    {
        target.Remove();
        ctx.Db.Remove(target);
        return Task.FromResult<OneOf<Success>>(new Success());
    }

    public string Summarize(GroupedNote target, DeleteGroupedNoteInput input) => "Delete grouped note";

    public object ToResult(GroupedNote target) => GroupedNoteDto.From(target);
}

public sealed record ListGroupedNotesInput;

[Query("fixture_list_grouped_notes", "Test fixture: list the grouped notes the caller may see.", Permission = "history.read")]
public sealed class ListGroupedNotes : IQuery<ListGroupedNotesInput, IReadOnlyList<GroupedNoteDto>>
{
    public async Task<OneOf<IReadOnlyList<GroupedNoteDto>>> Run(ListGroupedNotesInput input, ActionContext ctx)
        => (await ctx.Db.Set<GroupedNote>().AsNoTracking().VisibleTo(ctx).ToListAsync(ctx.CancellationToken))
            .OrderBy(n => n.Text.Value, StringComparer.Ordinal)
            .Select(GroupedNoteDto.From)
            .ToList();
}
