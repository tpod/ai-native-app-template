using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Actions.Validation;
using AppTemplate.Domain.Repairs;
using FluentValidation;

namespace AppTemplate.Api.Features.Repairs;

public sealed class ReportRepairInputValidator : AbstractValidator<ReportRepairInput>
{
    public ReportRepairInputValidator()
    {
        RuleFor(x => x.HomeId).NotEmpty().WithSuggestion("Use an id returned by list_my_homes or list_homes.");
        RuleFor(x => x.Category).IsInEnum().WithSuggestion("Use one of: \"gas\", \"damp_and_mould\", \"heating\", \"electrical\", \"plumbing\", \"other\".");
        RuleFor(x => x.Description).MustBeValid(RepairDescription.Create);
        RuleFor(x => x.TenantId).NotEqual(Guid.Empty).WithErrorCode("tenant_id.empty").WithSuggestion("Use the tenantId of a tenancy returned by get_home, or leave it out.");
    }
}

public sealed class AssessRepairInputValidator : AbstractValidator<AssessRepairInput>
{
    public AssessRepairInputValidator()
    {
        RuleFor(x => x.RepairId).NotEmpty().WithSuggestion(RepairIdSuggestion.Text);
        RuleFor(x => x.Urgency).IsInEnum().WithSuggestion("Use one of: \"emergency\", \"possible_hazard\", \"routine\".");
    }
}

public sealed class RecordInvestigationInputValidator : AbstractValidator<RecordInvestigationInput>
{
    public RecordInvestigationInputValidator()
    {
        RuleFor(x => x.RepairId).NotEmpty().WithSuggestion(RepairIdSuggestion.Text);
        RuleFor(x => x.Outcome).IsInEnum().WithSuggestion("Use one of: \"no_hazard\", \"significant_hazard\", \"emergency_hazard\".");
        RuleFor(x => x.Findings).MustBeValid(InvestigationFindings.Create);
    }
}

public sealed class SendFindingsInputValidator : AbstractValidator<SendFindingsInput>
{
    public SendFindingsInputValidator() => RuleFor(x => x.RepairId).NotEmpty().WithSuggestion(RepairIdSuggestion.Text);
}

public sealed class RecordWorkDoneInputValidator : AbstractValidator<RecordWorkDoneInput>
{
    public RecordWorkDoneInputValidator()
    {
        RuleFor(x => x.RepairId).NotEmpty().WithSuggestion(RepairIdSuggestion.Text);
        RuleFor(x => x.WorkOrderId).NotEqual(Guid.Empty).WithErrorCode("work_order_id.empty").WithSuggestion("Use an id returned by list_work_orders, or leave it out.");
    }
}

public sealed class RecordVisitInputValidator : AbstractValidator<RecordVisitInput>
{
    public RecordVisitInputValidator()
    {
        RuleFor(x => x.RepairId).NotEmpty().WithSuggestion(RepairIdSuggestion.Text);
        RuleFor(x => x.WorkOrderId).NotEmpty().WithSuggestion("Use an id returned by list_work_orders.");
    }
}

public sealed class ConfirmRepairInputValidator : AbstractValidator<ConfirmRepairInput>
{
    public ConfirmRepairInputValidator() => RuleFor(x => x.RepairId).NotEmpty().WithSuggestion(RepairIdSuggestion.Text);
}

public sealed class ReopenRepairInputValidator : AbstractValidator<ReopenRepairInput>
{
    public ReopenRepairInputValidator() => RuleFor(x => x.RepairId).NotEmpty().WithSuggestion(RepairIdSuggestion.Text);
}

public sealed class CloseRepairInputValidator : AbstractValidator<CloseRepairInput>
{
    public CloseRepairInputValidator() => RuleFor(x => x.RepairId).NotEmpty().WithSuggestion(RepairIdSuggestion.Text);
}

public sealed class CancelRepairInputValidator : AbstractValidator<CancelRepairInput>
{
    public CancelRepairInputValidator() => RuleFor(x => x.RepairId).NotEmpty().WithSuggestion(RepairIdSuggestion.Text);
}

public sealed class ListRepairsInputValidator : ListInputValidator<ListRepairsInput, RepairSort>
{
    public ListRepairsInputValidator()
    {
        Filter(x => x.Status);
        Filter(x => x.Urgency);
        Filter(x => x.Deadline);
    }
}

public sealed class GetRepairInputValidator : AbstractValidator<GetRepairInput>
{
    public GetRepairInputValidator() => RuleFor(x => x.RepairId).NotEmpty().WithSuggestion(RepairIdSuggestion.Text);
}

internal static class RepairIdSuggestion
{
    public const string Text = "Use an id returned by list_repairs.";
}
