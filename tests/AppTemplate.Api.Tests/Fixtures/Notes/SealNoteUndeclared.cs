using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Rules;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// Deliberately broken: enforces rules it does not list. Not part of <see cref="NoteFixture.Register"/>; the test that
/// needs it adds it to <see cref="ActionRegistryOptions.Types"/> itself.
/// </summary>
[Action("fixture_seal_note_undeclared", "Test fixture: lock a note, enforcing rules the action does not declare (a handler bug).", Permission = "notes.write")]
public sealed class SealNoteUndeclared : IMutation<SealNoteInput, Note>, IGuardedByRules
{
    public static IReadOnlyList<BusinessRule> Rules => [NoteRules.DraftsStayOpen];

    public async Task<OneOf<Note, NoteNotFound>> Load(SealNoteInput input, ActionContext ctx)
        => await NoteFixture.FindNote(input.NoteId, ctx) is { } note ? note : new NoteNotFound(NoteId.From(input.NoteId));

    public Task<OneOf<Success, NoteLocked, RuleBlocked>> Apply(Note target, SealNoteInput input, ActionContext ctx)
        => Task.FromResult(target.Seal(ctx.Time.GetUtcNow(), input.Label));

    public string Summarize(Note target, SealNoteInput input) => $"Seal note '{target.Text.Value}'";

    public object ToResult(Note target) => NoteDto.From(target);
}
