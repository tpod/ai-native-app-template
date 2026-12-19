using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Rules;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// Checks a rule on one note and changes another: the rule subject is not written. Not part of
/// <see cref="NoteFixture.Register"/>; the test that needs it adds it to <see cref="ActionRegistryOptions.Types"/> itself.
/// </summary>
[Action("fixture_edit_note_if_other_final", "Test fixture: edit a note only while another note is not a draft.", Permission = "notes.write")]
public sealed class EditNoteIfOtherFinal : IMutation<EditTwoNotesInput, Note>, IGuardedByRules
{
    public static IReadOnlyList<BusinessRule> Rules => [NoteRules.DraftsStayOpen];

    public Task<OneOf<Note, NoteNotFound>> Load(EditTwoNotesInput input, ActionContext ctx) => MultiNoteFixtures.LoadBoth(input, ctx);

    public async Task<OneOf<Success, NoteLocked, RuleBlocked>> Apply(Note target, EditTwoNotesInput input, ActionContext ctx)
    {
        var other = (await NoteFixture.FindNote(input.OtherNoteId, ctx))!;
        if (other.EnforceNotDraft(ctx.Time.GetUtcNow()) is { } blocked)
        {
            return blocked;
        }

        return target.Edit(NoteText.Create(input.Text).AsT0).Match<OneOf<Success, NoteLocked, RuleBlocked>>(s => s, locked => locked);
    }

    public string Summarize(Note target, EditTwoNotesInput input) => $"Edit note to '{input.Text}' while the other note is final";

    public object ToResult(Note target) => NoteDto.From(target);
}
