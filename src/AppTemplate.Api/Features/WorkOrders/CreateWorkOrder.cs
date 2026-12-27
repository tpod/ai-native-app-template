using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.Contractors;
using AppTemplate.Api.Features.Repairs;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.WorkOrders;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.WorkOrders;

/// <param name="Instructions">What to do, for the contractor. Leave out the tenant's name and words.</param>
/// <param name="Estimate">The expected cost in pounds.</param>
/// <param name="GasWork">The job touches gas. Always true for a repair in the category gas.</param>
public sealed record CreateWorkOrderInput(Guid RepairId, Guid ContractorId, string Instructions, decimal Estimate, bool GasWork = false);

[Action(
    "create_work_order",
    "Give a contractor a job for an assessed repair. Find the contractor with list_contractors, which shows how long its gas registration and insurance last and how many jobs it has. The contractor sees the instructions and the address, not what the tenant wrote.",
    Permission = "work_orders.manage")]
public sealed class CreateWorkOrder(IOptions<SettingsOptions> options) : IMutation<CreateWorkOrderInput, WorkOrder>, ICheckRulesNow<Contractor>
{
    private Contractor? _contractor;

    public static IReadOnlyList<BusinessRule> Rules =>
    [
        ContractorRules.GasRegistration, ContractorRules.LiabilityInsurance, ContractorRules.Suspended, ContractorRules.OpenJobs,
        RepairRules.RecentlyFixed, WorkOrderSettings.CostCap, WorkOrderRules.CostLimit,
    ];

    /// <summary>What applies to the contractor, whatever the job is.</summary>
    public async Task<RuleCheck?> CheckNow(Guid subjectId, ActionContext ctx)
        => await ContractorLookup.Find(subjectId, ctx) is not { } contractor
            ? null
            : contractor.CheckNewJob(
                await WorkOrderLookup.CountOpenJobs(contractor.Id, ctx), await JobLimit(contractor, ctx), RepairLookup.Clock(ctx, options.Value).Today, ctx.Time.GetUtcNow());

    public async Task<OneOf<WorkOrder, RepairNotFound, AuthRecordForbidden, ContractorNotFound, ValidationFailed, RepairWrongStatus, RuleBlocked>> Load(
        CreateWorkOrderInput input, ActionContext ctx)
    {
        if (WorkInstructions.Create(input.Instructions).TryPickT1(out var badInstructions, out var instructions))
        {
            return ValidationFailed.For("instructions", badInstructions);
        }

        if (Estimate.Create(input.Estimate).TryPickT1(out var badEstimate, out var estimate))
        {
            return ValidationFailed.For("estimate", badEstimate);
        }

        var found = await RepairLookup.FindManaged(input.RepairId, ctx);
        if (!found.TryPickT0(out var repair, out var problem))
        {
            return problem.Match<OneOf<WorkOrder, RepairNotFound, AuthRecordForbidden, ContractorNotFound, ValidationFailed, RepairWrongStatus, RuleBlocked>>(
                notFound => notFound, forbidden => forbidden);
        }

        if (await ContractorLookup.Find(input.ContractorId, ctx) is not { } contractor)
        {
            return new ContractorNotFound(ContractorId.From(input.ContractorId));
        }

        _contractor = contractor;
        var clock = RepairLookup.Clock(ctx, options.Value);
        var id = WorkOrderId.From(ctx.NewId());
        var repeat = await ctx.Settings.Get(RepairSettings.RepeatDays);
        if (repair.AddWorkOrder(id, await WorkOrderLookup.CountFixedLately(repair, repeat.Value, ctx), repeat, clock.Now).TryPickT1(out var wrongStatus, out _))
        {
            return wrongStatus;
        }

        var accepted = contractor.AcceptJob(
            WorkOrder.IsGasWork(repair, input.GasWork),
            await WorkOrderLookup.CountOpenJobs(contractor.Id, ctx),
            await JobLimit(contractor, ctx),
            clock.Today,
            clock.Now);
        if (accepted.TryPickT1(out var notAccepted, out _))
        {
            return notAccepted;
        }

        var job = new Job(instructions, input.GasWork, estimate);
        var limit = await RepairLookup.Setting(WorkOrderSettings.CostLimit, repair.BuildingId, ctx);
        if (WorkOrder.Create(id, repair, contractor.Id, job, limit, clock.Now).TryPickT1(out var blocked, out var order))
        {
            return blocked;
        }

        ctx.Db.WorkOrders.Add(order);
        return order;
    }

    public Task<OneOf<Success>> Apply(WorkOrder target, CreateWorkOrderInput input, ActionContext ctx) => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(WorkOrder target, CreateWorkOrderInput input) => $"Give '{_contractor!.Name.Value}' a new job.";

    public object ToResult(WorkOrder target) => WorkOrderDto.From(target);

    private static Task<SettingValue<int>> JobLimit(Contractor contractor, ActionContext ctx)
        => ctx.Settings.Get(ContractorSettings.OpenJobLimit, new SettingScope(ContractorSettings.Level, contractor.Id.Value));
}
