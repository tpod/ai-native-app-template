using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Repairs;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

public sealed record AssessRepairInput(Guid RepairId, RepairUrgency Urgency);

[Action(
    "assess_repair",
    "Decide how urgent a reported repair is: emergency (make it safe within hours), possible_hazard (investigate it first) or routine. Sets the deadline. Can be changed until the repair has been investigated.",
    Permission = "repairs.manage")]
public sealed class AssessRepair(IOptions<SettingsOptions> options) : IMutation<AssessRepairInput, Repair>, IGuardedByRules
{
    public static IReadOnlyList<BusinessRule> Rules => [RepairRules.HealthRiskLowered];

    public Task<OneOf<Repair, RepairNotFound, AuthRecordForbidden>> Load(AssessRepairInput input, ActionContext ctx) => RepairLookup.FindManaged(input.RepairId, ctx);

    public async Task<OneOf<Success, RepairWrongStatus, RepairAlreadyInvestigated>> Apply(Repair target, AssessRepairInput input, ActionContext ctx)
        => target.Assess(
            input.Urgency,
            await RepairLookup.Setting(RepairSettings.For(input.Urgency), target.BuildingId, ctx),
            RepairLookup.Clock(ctx, options.Value));

    public string Summarize(Repair target, AssessRepairInput input) => $"Assess the repair as {RepairWords.Of(input.Urgency)}.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
