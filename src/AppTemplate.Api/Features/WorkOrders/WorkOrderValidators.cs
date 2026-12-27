using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Actions.Validation;
using AppTemplate.Domain.WorkOrders;
using FluentValidation;

namespace AppTemplate.Api.Features.WorkOrders;

public sealed class CreateWorkOrderInputValidator : AbstractValidator<CreateWorkOrderInput>
{
    public CreateWorkOrderInputValidator()
    {
        RuleFor(x => x.RepairId).NotEmpty().WithSuggestion("Use an id returned by list_repairs.");
        RuleFor(x => x.ContractorId).NotEmpty().WithSuggestion("Use an id returned by list_contractors.");
        RuleFor(x => x.Instructions).MustBeValid(WorkInstructions.Create);
        RuleFor(x => x.Estimate).MustBeValid(Estimate.Create);
    }
}

public sealed class PlanVisitInputValidator : AbstractValidator<PlanVisitInput>
{
    public PlanVisitInputValidator()
    {
        RuleFor(x => x.WorkOrderId).NotEmpty().WithSuggestion(WorkOrderIdSuggestion.Text);
        RuleFor(x => x.VisitAt).NotEmpty().WithSuggestion("Give the moment of the visit with its offset, such as 2026-07-09T10:00:00+01:00.");
    }
}

public sealed class CompleteWorkOrderInputValidator : AbstractValidator<CompleteWorkOrderInput>
{
    public CompleteWorkOrderInputValidator() => RuleFor(x => x.WorkOrderId).NotEmpty().WithSuggestion(WorkOrderIdSuggestion.Text);
}

public sealed class CancelWorkOrderInputValidator : AbstractValidator<CancelWorkOrderInput>
{
    public CancelWorkOrderInputValidator() => RuleFor(x => x.WorkOrderId).NotEmpty().WithSuggestion(WorkOrderIdSuggestion.Text);
}

public sealed class SetWorkOrderDeadlineInputValidator : AbstractValidator<SetWorkOrderDeadlineInput>
{
    public SetWorkOrderDeadlineInputValidator() => RuleFor(x => x.WorkOrderId).NotEmpty().WithSuggestion(WorkOrderIdSuggestion.Text);
}

public sealed class ListWorkOrdersInputValidator : ListInputValidator<ListWorkOrdersInput, WorkOrderSort>
{
    public ListWorkOrdersInputValidator()
    {
        Filter(x => x.Status);
        Filter(x => x.Deadline);
    }
}

public sealed class GetWorkOrderInputValidator : AbstractValidator<GetWorkOrderInput>
{
    public GetWorkOrderInputValidator() => RuleFor(x => x.WorkOrderId).NotEmpty().WithSuggestion(WorkOrderIdSuggestion.Text);
}

internal static class WorkOrderIdSuggestion
{
    public const string Text = "Use an id returned by list_work_orders.";
}
