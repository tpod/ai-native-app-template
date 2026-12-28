using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Domain.Common.Rules;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

public sealed record SealNoteInput(Guid NoteId, string? Label = null);

[Action("fixture_seal_note", "Test fixture: lock a note, guarded by business rules.", Permission = "notes.write")]
[Schedulable(1)]
public sealed class SealNote : IMutation<SealNoteInput, Note>, ICheckRulesNow<Note>
{
    public static IReadOnlyList<BusinessRule> Rules =>
        [NoteRules.DraftsStayOpen, NoteRules.FebruaryFreeze, NoteRules.ReservedLabelIsNotUsed];

    /// <summary>Leaves out the rule about the label, which only the input holds.</summary>
    public async Task<RuleCheck?> CheckNow(Guid subjectId, ActionContext ctx)
        => await NoteFixture.FindNote(subjectId, ctx) is { } note ? RuleCheck.Of(note.CheckSeal(ctx.Time.GetUtcNow())) : null;

    public async Task<OneOf<Note, NoteNotFound>> Load(SealNoteInput input, ActionContext ctx)
        => await NoteFixture.FindNote(input.NoteId, ctx) is { } note ? note : new NoteNotFound(NoteId.From(input.NoteId));

    public Task<OneOf<Success, NoteLocked, RuleBlocked>> Apply(Note target, SealNoteInput input, ActionContext ctx)
        => Task.FromResult(target.Seal(ctx.Time.GetUtcNow(), input.Label));

    public string Summarize(Note target, SealNoteInput input) => $"Seal note '{target.Text.Value}'";

    public object ToResult(Note target) => NoteDto.From(target);
}
