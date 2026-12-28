using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Domain.Common.Rules;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

public sealed record SignNoteInput(Guid NoteId);

[Action("fixture_sign_note", "Test fixture: lock a note, guarded by two soft rules and one hard rule.", Permission = "notes.write")]
[Schedulable(1)]
public sealed class SignNote : IMutation<SignNoteInput, Note>, ICheckRulesNow<Note>
{
    public static IReadOnlyList<BusinessRule> Rules => [NoteRules.DraftsStayOpen, NoteRules.LongNotesWait, NoteRules.AprilPause];

    public async Task<RuleCheck?> CheckNow(Guid subjectId, ActionContext ctx)
        => (await NoteFixture.FindNote(subjectId, ctx))?.CheckSign(ctx.Time.GetUtcNow());

    public async Task<OneOf<Note, NoteNotFound>> Load(SignNoteInput input, ActionContext ctx)
        => await NoteFixture.FindNote(input.NoteId, ctx) is { } note ? note : new NoteNotFound(NoteId.From(input.NoteId));

    public Task<OneOf<Success, NoteLocked, RuleBlocked>> Apply(Note target, SignNoteInput input, ActionContext ctx)
        => Task.FromResult(target.Sign(ctx.Time.GetUtcNow()));

    public string Summarize(Note target, SignNoteInput input) => $"Sign note '{target.Text.Value}'";

    public object ToResult(Note target) => NoteDto.From(target);
}
