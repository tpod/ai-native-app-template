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

internal static class SchedulingSuggestions
{
    public const string RunId = "Give the id of a run, as list_scheduled_runs shows it.";
}
