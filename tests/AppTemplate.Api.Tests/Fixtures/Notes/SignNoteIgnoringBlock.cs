using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Rules;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// Deliberately broken: its aggregate method ignores the block that <c>Enforce</c> returns. Not part of
/// <see cref="NoteFixture.Register"/>; the test that needs it adds it to <see cref="ActionRegistryOptions.Types"/> itself.
/// </summary>
[Action("fixture_sign_note_ignoring_block", "Test fixture: lock a note although a hard rule is broken (an aggregate bug).", Permission = "notes.write")]
public sealed class SignNoteIgnoringBlock : IMutation<SignNoteInput, Note>, IGuardedByRules
{
    public static IReadOnlyList<BusinessRule> Rules => [NoteRules.DraftsStayOpen, NoteRules.LongNotesWait, NoteRules.AprilPause];

    public async Task<OneOf<Note, NoteNotFound>> Load(SignNoteInput input, ActionContext ctx)
        => await NoteFixture.FindNote(input.NoteId, ctx) is { } note ? note : new NoteNotFound(NoteId.From(input.NoteId));

    public Task<OneOf<Success, NoteLocked, RuleBlocked>> Apply(Note target, SignNoteInput input, ActionContext ctx)
        => Task.FromResult(target.SignIgnoringBlock(ctx.Time.GetUtcNow()));

    public string Summarize(Note target, SignNoteInput input) => $"Sign note '{target.Text.Value}'";

    public object ToResult(Note target) => NoteDto.From(target);
}
