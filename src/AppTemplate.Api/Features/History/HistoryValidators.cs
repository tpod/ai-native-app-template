using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Actions.Validation;
using FluentValidation;

namespace AppTemplate.Api.Features.History;

public sealed class GetHistoryInputValidator : AbstractValidator<GetHistoryInput>
{
    public GetHistoryInputValidator()
    {
        RuleFor(x => x.AggregateType).NotEmpty()
            .WithErrorCode("history.field_required")
            .WithSuggestion("Pass the aggregate's type name, e.g. \"Project\".");
        RuleFor(x => x.AggregateId).NotEmpty()
            .WithErrorCode("history.field_required")
            .WithSuggestion("Pass the aggregate's id, e.g. a project id from list_projects.");
        RuleFor(x => x.Limit).InclusiveBetween(1, GetHistory.MaxLimit)
            .When(x => x.Limit is not null)
            .WithErrorCode("history.limit_out_of_range")
            .WithSuggestion($"Use a limit from 1 to {GetHistory.MaxLimit}, or omit it for {GetHistory.DefaultLimit}.");
    }
}

public sealed class GetHistoryChainInputValidator : AbstractValidator<GetHistoryChainInput>
{
    public GetHistoryChainInputValidator()
    {
        RuleFor(x => x.CorrelationId).NotEmpty()
            .WithErrorCode("history.field_required")
            .WithSuggestion("Pass correlationId from a get_history or list_activity entry.");
        RuleFor(x => x.Limit).InclusiveBetween(1, GetHistoryChain.MaxLimit)
            .When(x => x.Limit is not null)
            .WithErrorCode("history.limit_out_of_range")
            .WithSuggestion($"Use a limit from 1 to {GetHistoryChain.MaxLimit}, or omit it for {GetHistoryChain.DefaultLimit}.");
    }
}

public sealed class ListActivityInputValidator : AbstractValidator<ListActivityInput>
{
    public ListActivityInputValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, ListActivity.MaxLimit)
            .When(x => x.Limit is not null)
            .WithErrorCode("history.limit_out_of_range")
            .WithSuggestion($"Use a limit from 1 to {ListActivity.MaxLimit}, or omit it for {ListActivity.DefaultLimit}.");
        RuleFor(x => x.UserName).Must(name => name is null || name.Trim().Length <= ListLimits.MaxSearchLength)
            .WithMessage($"'User Name' must be at most {ListLimits.MaxSearchLength} characters.")
            .WithErrorCode("history.user_name_too_long")
            .WithSuggestion($"Use a part of the user's name, at most {ListLimits.MaxSearchLength} characters.");
        RuleForEach(x => x.MadeBy).IsInEnum()
            .WithErrorCode("history.unknown_made_by")
            .WithSuggestion("Use person, agent or system.");
    }
}
