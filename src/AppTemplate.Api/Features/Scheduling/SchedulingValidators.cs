using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Actions.Validation;
using AppTemplate.Api.Data;
using FluentValidation;

namespace AppTemplate.Api.Features.Scheduling;

// AddActions registers every public validator in this assembly; the pipeline runs it before Load or Run.

public sealed class FlagScheduledRunInputValidator : AbstractValidator<FlagScheduledRunInput>
{
    public FlagScheduledRunInputValidator()
    {
        RuleFor(x => x.RunId).NotEmpty().WithSuggestion(SchedulingSuggestions.RunId);
        RuleFor(x => x.ErrorCode).NotEmpty().MaximumLength(ScheduledRun.NameMaxLength).WithSuggestion("Give the code of the error, such as \"rule.blocked\".");
        RuleFor(x => x.Error).NotEmpty().WithSuggestion("Say in words what went wrong.");
    }
}

public sealed class CancelScheduledRunInputValidator : AbstractValidator<CancelScheduledRunInput>
{
    public CancelScheduledRunInputValidator() => RuleFor(x => x.RunId).NotEmpty().WithSuggestion(SchedulingSuggestions.RunId);
}

public sealed class MoveScheduledRunInputValidator : AbstractValidator<MoveScheduledRunInput>
{
    public MoveScheduledRunInputValidator() => RuleFor(x => x.RunId).NotEmpty().WithSuggestion(SchedulingSuggestions.RunId);
}

public sealed class RetryScheduledRunInputValidator : AbstractValidator<RetryScheduledRunInput>
{
    public RetryScheduledRunInputValidator() => RuleFor(x => x.RunId).NotEmpty().WithSuggestion(SchedulingSuggestions.RunId);
}

public sealed class ListScheduledRunsInputValidator : ListInputValidator<ListScheduledRunsInput, ScheduledRunSort>
{
    public ListScheduledRunsInputValidator()
    {
        Filter(x => x.State);
        Filter(x => x.Due);
        RuleFor(x => x.SubjectId).MustBeRecordId();
        RuleForEach(x => x.Group).Must(SchedulingRules.IsStorable)
            .WithMessage("'Group' is no name of a schedule group.").WithErrorCode("schedule.text_invalid").WithSuggestion("Give the group of a run, as this list shows it.");
    }
}

public sealed class PauseScheduleInputValidator : AbstractValidator<PauseScheduleInput>
{
    public PauseScheduleInputValidator()
    {
        RuleFor(x => x.SubjectType).NotEmpty().WithSuggestion(SchedulingSuggestions.SubjectType);
        RuleFor(x => x.SubjectId).NotEmpty().WithSuggestion(SchedulingSuggestions.SubjectId);
        RuleFor(x => x.SubjectId).MustBeRecordId();
    }
}

public sealed class ResumeScheduleInputValidator : AbstractValidator<ResumeScheduleInput>
{
    public ResumeScheduleInputValidator()
    {
        RuleFor(x => x.SubjectType).NotEmpty().WithSuggestion(SchedulingSuggestions.SubjectType);
        RuleFor(x => x.SubjectId).NotEmpty().WithSuggestion(SchedulingSuggestions.SubjectId);
        RuleFor(x => x.SubjectId).MustBeRecordId();
    }
}

public sealed class GetScheduleStatusInputValidator : AbstractValidator<GetScheduleStatusInput>
{
    public GetScheduleStatusInputValidator()
    {
        RuleFor(x => x.SubjectType).NotEmpty().WithSuggestion(SchedulingSuggestions.SubjectType);
        RuleFor(x => x.SubjectId).NotEmpty().WithSuggestion(SchedulingSuggestions.SubjectId);
        RuleFor(x => x.SubjectId).MustBeRecordId();
    }
}

public sealed class StopScheduleGroupInputValidator : AbstractValidator<StopScheduleGroupInput>
{
    public StopScheduleGroupInputValidator() => RuleFor(x => x.Group).NotEmpty().WithSuggestion(SchedulingSuggestions.Group);
}

public sealed class ReleaseScheduleGroupInputValidator : AbstractValidator<ReleaseScheduleGroupInput>
{
    public ReleaseScheduleGroupInputValidator() => RuleFor(x => x.Group).NotEmpty().WithSuggestion(SchedulingSuggestions.Group);
}

internal static class SchedulingRules
{
    public static void MustBeRecordId<T>(this IRuleBuilder<T, string?> rule)
        => rule.Must(IsStorable)
            .WithMessage("'Subject Id' is no id of a record.").WithErrorCode("schedule.text_invalid").WithSuggestion(SchedulingSuggestions.SubjectId);

    /// <summary>Postgres text cannot hold NUL, so the query would fail.</summary>
    public static bool IsStorable(string? text)
        => text is null || (text.Length <= ScheduledRun.NameMaxLength && !text.Contains('\0', StringComparison.Ordinal));
}

internal static class SchedulingSuggestions
{
    public const string RunId = "Give the id of a run, as list_scheduled_runs shows it.";
    public const string Group = "Give the name of a group, as list_schedule_groups shows it.";
    public const string SubjectType = "Give the type of the record, such as \"User\".";
    public const string SubjectId = "Give the id of a record as other tools show it.";
}
