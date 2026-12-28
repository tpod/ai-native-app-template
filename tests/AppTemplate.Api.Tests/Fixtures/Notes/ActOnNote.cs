using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Domain.Common.Scheduling;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <param name="Mode"><c>nothing</c>, <c>cancel_siblings</c>, <c>plan_again</c> or <c>throw</c>.</param>
public sealed record ActOnNoteInput(Guid NoteId, string Mode);

/// <summary>The things a planned action can do to the plan it runs under. Registered by <see cref="PlannedNoteFixture"/>.</summary>
[Action("fixture_act_on_note", "Test fixture: a planned action that changes or breaks its own plan.", Permission = "notes.write")]
[Schedulable(1)]
public sealed class ActOnNote : IMutation<ActOnNoteInput, Note>
{
    public const string ExceptionText = "boom-secret";

    public async Task<OneOf<Note, NoteNotFound>> Load(ActOnNoteInput input, ActionContext ctx)
        => await NoteFixture.FindNote(input.NoteId, ctx) is { } note ? note : new NoteNotFound(NoteId.From(input.NoteId));

    public async Task<OneOf<Success, NoteLocked>> Apply(Note target, ActOnNoteInput input, ActionContext ctx)
    {
        switch (input.Mode)
        {
            case "cancel_siblings":
                await ctx.CancelRuns(target);
                return target.Edit(NoteText.Create("acted").AsT0);
            case "plan_again":
                await ctx.Schedule(target, new ActOnNoteInput(input.NoteId, "nothing"), new()
                {
                    Purpose = "stamp",
                    Due = Due.After(TimeSpan.FromHours(24)),
                    Why = "Once more",
                    Group = PlannedNoteGroups.Test,
                    OnPause = OnPause.KeepDate,
                });
                return new Success();
            case "throw":
                throw new InvalidOperationException(ExceptionText);
            default:
                return new Success();
        }
    }

    public string Summarize(Note target, ActOnNoteInput input) => "Act on a note";

    public object ToResult(Note target) => NoteDto.From(target);
}
