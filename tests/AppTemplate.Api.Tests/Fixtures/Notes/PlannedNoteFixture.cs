using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Scheduling;
using AppTemplate.Domain.Common.Settings;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Tests.Fixtures.Notes;

/// <summary>
/// Notes that plan an action for later. Not part of <see cref="NoteFixture.Register"/>: tests that need it call
/// <see cref="Register"/> from <c>ConfigureServices</c>.
/// </summary>
public static class PlannedNoteFixture
{
    public static void Register(IServiceCollection services)
    {
        services.Configure<ActionRegistryOptions>(o => o.Types.AddRange([typeof(PlanNote), typeof(UnplanNote), typeof(StampPlannedNote), typeof(ActOnNote), typeof(TagNote)]));
        services.Configure<SettingCatalogOptions>(o => o.Types.Add(typeof(PlannedNoteGroups)));
        services.Configure<ScheduleCatalogOptions>(o => o.Types.Add(typeof(PlannedNoteGroups)));
        services.AddScoped<IValidator<StampPlannedNoteInput>, StampPlannedNoteInputValidator>();
    }
}

public static class PlannedNoteGroups
{
    private static readonly Topic Topic = new("planned-notes", "Planned notes");

    public static readonly Setting<int> TestPerHour = Limit("planned_note.per_hour", 100);

    public static readonly Setting<int> DailyPerHour = Limit("planned_note.daily_per_hour", 100);

    public static readonly Setting<int> DailyPerDay = Limit("planned_note.daily_per_day", 5);

    public static readonly ScheduleGroup Test = new("test", "Test", TestPerHour);

    public static readonly ScheduleGroup Daily = new("daily", "Daily", DailyPerHour, DailyPerDay);

    private static Setting<int> Limit(string name, int value) => new()
    {
        Name = name,
        Label = name,
        Description = "For tests.",
        Unit = "runs",
        Owner = "Test team",
        Topic = Topic,
        Default = value,
        Min = SettingBound.Of(1, "A group is stopped by an action, not by a limit."),
    };

    /// <summary>Not a <c>static readonly</c> field, so the catalogue does not know it.</summary>
    public static ScheduleGroup Undeclared => new("undeclared", "Undeclared", TestPerHour);
}

/// <param name="Due"><c>at</c>, <c>after</c>, <c>when_saved</c> or <c>local</c>.</param>
/// <param name="At">For <c>at</c>; for <c>local</c>, the day and time as written, in <paramref name="Zone"/>.</param>
/// <param name="Plan"><c>stamp</c>, or a wrong plan: <c>invalid</c>, <c>not_schedulable</c>, <c>undeclared_group</c> or <c>bad_purpose</c>.</param>
public sealed record PlanNoteInput(
    string SubjectId, string SubjectType = "Note", string Due = "after", DateTimeOffset? At = null, int AfterHours = 24, string? Zone = null,
    string Purpose = "stamp", string Text = "stamped", Guid? NoteId = null, string Plan = "stamp", OnPause OnPause = OnPause.KeepDate,
    string Group = "test");

[Action("fixture_plan_note", "Test fixture: plan a stamp on a note, for a record of any type.", Permission = "history.read")]
public sealed class PlanNote : IMutation<PlanNoteInput, IAggregateRoot>
{
    public async Task<OneOf<IAggregateRoot, NoteNotFound>> Load(PlanNoteInput input, ActionContext ctx)
        => await SubjectLoader.FindAsync(ctx.Db, input.SubjectType, input.SubjectId, ctx.CancellationToken) is { } subject
            ? OneOf<IAggregateRoot, NoteNotFound>.FromT0(subject)
            : new NoteNotFound(NoteId.From(Guid.Empty));

    public async Task<OneOf<Success>> Apply(IAggregateRoot target, PlanNoteInput input, ActionContext ctx)
    {
        var due = input.Due switch
        {
            "at" => Due.At(input.At!.Value, "a chosen moment"),
            "after" => Due.After(TimeSpan.FromHours(input.AfterHours)),
            "when_saved" => Due.WhenSaved(ctx.Time.GetUtcNow().AddDays(1), "the deadline of the note"),
            "local" => Due.Local(DateOnly.FromDateTime(input.At!.Value.DateTime), TimeOnly.FromDateTime(input.At.Value.DateTime), input.Zone),
            _ => throw new ArgumentOutOfRangeException(nameof(input), input.Due, null),
        };
        var noteId = input.NoteId ?? Guid.Parse(input.SubjectId);
        object planned = input.Plan switch
        {
            "invalid" => new StampPlannedNoteInput(noteId, " "),
            "not_schedulable" => new EditNoteInput(noteId, input.Text),
            "seal" => new SealNoteInput(noteId),
            "sign" => new SignNoteInput(noteId),
            ['a', 'c', 't', '_', .. var mode] => new ActOnNoteInput(noteId, mode),
            _ => new StampPlannedNoteInput(noteId, input.Text),
        };
        await ctx.Schedule(target, planned, new()
        {
            Purpose = input.Plan == "bad_purpose" ? "Bad Purpose" : input.Purpose,
            Due = due,
            Why = "Nobody stamped the note",
            Group = input.Plan == "undeclared_group" ? PlannedNoteGroups.Undeclared
                : input.Group == "daily" ? PlannedNoteGroups.Daily
                : PlannedNoteGroups.Test,
            OnPause = input.OnPause,
        });
        return new Success();
    }

    public string Summarize(IAggregateRoot target, PlanNoteInput input) => $"Plan '{input.Purpose}'";

    public object ToResult(IAggregateRoot target) => new { version = target.Version };
}

public sealed record UnplanNoteInput(string SubjectId, string SubjectType = "Note", string? Purpose = null);

[Action("fixture_unplan_note", "Test fixture: cancel the planned runs of a record.", Permission = "history.read")]
public sealed class UnplanNote : IMutation<UnplanNoteInput, IAggregateRoot>
{
    public async Task<OneOf<IAggregateRoot, NoteNotFound>> Load(UnplanNoteInput input, ActionContext ctx)
        => await SubjectLoader.FindAsync(ctx.Db, input.SubjectType, input.SubjectId, ctx.CancellationToken) is { } subject
            ? OneOf<IAggregateRoot, NoteNotFound>.FromT0(subject)
            : new NoteNotFound(NoteId.From(Guid.Empty));

    public async Task<OneOf<Success>> Apply(IAggregateRoot target, UnplanNoteInput input, ActionContext ctx)
    {
        await ctx.CancelRuns(target, input.Purpose);
        return new Success();
    }

    public string Summarize(IAggregateRoot target, UnplanNoteInput input) => "Cancel planned runs";

    public object ToResult(IAggregateRoot target) => new { version = target.Version };
}

public sealed record StampPlannedNoteInput(Guid NoteId, string Text);

public sealed class StampPlannedNoteInputValidator : AbstractValidator<StampPlannedNoteInput>
{
    public StampPlannedNoteInputValidator() => RuleFor(x => x.Text).NotEmpty();
}

[Action("fixture_stamp_planned_note", "Test fixture: replace the text of a note at the planned time.", Permission = "notes.write")]
[Schedulable(1)]
public sealed class StampPlannedNote : IMutation<StampPlannedNoteInput, Note>
{
    public async Task<OneOf<Note, NoteNotFound>> Load(StampPlannedNoteInput input, ActionContext ctx)
        => await NoteFixture.FindNote(input.NoteId, ctx) is { } note ? note : new NoteNotFound(NoteId.From(input.NoteId));

    public Task<OneOf<Success, NoteLocked>> Apply(Note target, StampPlannedNoteInput input, ActionContext ctx)
        => Task.FromResult(target.Edit(NoteText.Create(input.Text).AsT0));

    public string Summarize(Note target, StampPlannedNoteInput input) => $"Stamp note with '{input.Text}'";

    public object ToResult(Note target) => NoteDto.From(target);
}
