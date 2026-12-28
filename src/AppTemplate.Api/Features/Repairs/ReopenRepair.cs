using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Repairs;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

public sealed record ReopenRepairInput(Guid RepairId);

[Action(
    "reopen_repair",
    "Open a repair again whose work is done but whose problem is still there. Its deadline starts again as if it were reported now, and an earlier investigation no longer counts.",
    Permission = "repairs.report")]
public sealed class ReopenRepair(IOptions<SettingsOptions> options) : IMutation<ReopenRepairInput, Repair>
{
    public async Task<OneOf<Repair, RepairNotFound>> Load(ReopenRepairInput input, ActionContext ctx)
        => await RepairLookup.Find(input.RepairId, ctx) is { } repair ? repair : new RepairNotFound(RepairId.From(input.RepairId));

    public async Task<OneOf<Success, RepairWrongStatus>> Apply(Repair target, ReopenRepairInput input, ActionContext ctx)
    {
        // Reopening clears the investigation, and a tenant sees that only once its findings were sent, as in get_repair.
        if (target.FindingsSentAt is null && !BuildingLookup.IsOfficerOf(target.BuildingId, ctx))
        {
            ctx.Withhold(
                target,
                nameof(Repair.Outcome),
                nameof(Repair.PhysicalInspection),
                nameof(Repair.Findings),
                nameof(Repair.InvestigatedOn),
                nameof(Repair.FindingsDueAt));
        }

        var reopened = target.Reopen(
            await RepairLookup.Setting(RepairSettings.ForReport(target.ImmediateDanger), target.BuildingId, ctx),
            RepairLookup.Clock(ctx, options.Value));
        if (reopened.IsT0)
        {
            await RepairSchedule.CancelClosing(target, ctx);
        }

        return reopened;
    }

    public string Summarize(Repair target, ReopenRepairInput input) => "Open the repair again.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
