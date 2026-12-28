using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Repairs;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

public sealed record CloseRepairInput(Guid RepairId);

[Action(
    "close_repair",
    "Close a repair whose work is done. Wait for the tenant's answer first (get_repair, confirmed) unless they do not reply; without an answer it closes by itself after some days (list_scheduled_runs has the date). A closed repair cannot be opened again.",
    Permission = "repairs.manage")]
[Schedulable(1)]
public sealed class CloseRepair : IMutation<CloseRepairInput, Repair>, ICheckRulesNow<Repair>
{
    public static IReadOnlyList<BusinessRule> Rules => [RepairRules.HazardNeedsInvestigation, RepairRules.OpenWorkOrders];

    public async Task<RuleCheck?> CheckNow(Guid subjectId, ActionContext ctx) => (await RepairLookup.Find(subjectId, ctx))?.CheckClose(ctx.Time.GetUtcNow());

    public Task<OneOf<Repair, RepairNotFound, AuthRecordForbidden>> Load(CloseRepairInput input, ActionContext ctx) => RepairLookup.FindManaged(input.RepairId, ctx);

    public async Task<OneOf<Success, RepairWrongStatus, RuleBlocked>> Apply(Repair target, CloseRepairInput input, ActionContext ctx)
    {
        if (target is { Status: RepairStatus.WorkDone, Confirmed: false })
        {
            ctx.Warn("repair.not_confirmed", "The tenant has not said that the problem is solved.");
        }

        var closed = target.Close(ctx.Time.GetUtcNow());
        if (closed.IsT0)
        {
            await RepairSchedule.CancelClosing(target, ctx);
        }

        return closed;
    }

    public string Summarize(Repair target, CloseRepairInput input) => "Close the repair.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
