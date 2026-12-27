using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Contractors;
using AppTemplate.Api.Features.Repairs;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.WorkOrders;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.WorkOrders;

/// <param name="VisitAt">With an offset, such as 2026-07-09T10:00:00+01:00 for ten in the morning in London in summer.</param>
/// <param name="TenantAgreed">The tenant agreed to this moment, which makes short notice and an early hour fine.</param>
public sealed record PlanVisitInput(Guid WorkOrderId, DateTimeOffset VisitAt, bool TenantAgreed = false);

[Action(
    "plan_visit",
    "Plan when the contractor visits the home, or move the visit. The tenant sees the time with their repair. Say tenantAgreed only when the tenant did agree to it.",
    Permission = "work_orders.work")]
public sealed class PlanVisit(IOptions<SettingsOptions> options) : IMutation<PlanVisitInput, WorkOrder>, IGuardedByRules
{
    public static IReadOnlyList<BusinessRule> Rules =>
    [
        ContractorRules.GasRegistration, ContractorRules.LiabilityInsurance,
        WorkOrderRules.VisitAfterDeadline, WorkOrderRules.VisitNotice, WorkOrderRules.VisitHours,
    ];

    public async Task<OneOf<WorkOrder, WorkOrderNotFound>> Load(PlanVisitInput input, ActionContext ctx)
        => await WorkOrderLookup.Find(input.WorkOrderId, ctx) is { } order ? order : new WorkOrderNotFound(WorkOrderId.From(input.WorkOrderId));

    public async Task<OneOf<Success, WorkOrderFinished, WorkOrderVisitInPast, RuleBlocked>> Apply(WorkOrder target, PlanVisitInput input, ActionContext ctx)
    {
        var clock = RepairLookup.Clock(ctx, options.Value);
        var visitAt = input.VisitAt.ToUniversalTime();
        var planned = target.Plan(
            visitAt,
            input.TenantAgreed,
            await RepairLookup.Setting(WorkOrderSettings.NoticeHours, target.BuildingId, ctx),
            await RepairLookup.Setting(WorkOrderSettings.EarliestVisit, target.BuildingId, ctx),
            clock);
        if (!planned.TryPickT0(out _, out var problem))
        {
            return problem.Match<OneOf<Success, WorkOrderFinished, WorkOrderVisitInPast, RuleBlocked>>(finished => finished, inPast => inPast);
        }

        // There is always one: a contractor with jobs cannot be removed.
        var contractor = (await ContractorLookup.Find(target.ContractorId.Value, ctx))!;
        return contractor.AcceptVisit(clock.DayOf(visitAt), target.GasWork, clock.Now)
            .Match<OneOf<Success, WorkOrderFinished, WorkOrderVisitInPast, RuleBlocked>>(success => success, blocked => blocked);
    }

    public string Summarize(WorkOrder target, PlanVisitInput input)
        => string.Create(CultureInfo.InvariantCulture, $"Plan the visit for {TimeZoneInfo.ConvertTime(input.VisitAt, options.Value.Zone):dddd d MMMM yyyy, HH:mm}.");

    public object ToResult(WorkOrder target) => WorkOrderDto.From(target);
}
