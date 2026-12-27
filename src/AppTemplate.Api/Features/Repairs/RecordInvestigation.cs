using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Repairs;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

/// <param name="PhysicalInspection">Someone looked at it in the home, not only at photos or over the phone.</param>
/// <param name="Findings">The written summary for the tenant.</param>
/// <param name="ConcludedOn">The day the investigation was concluded.</param>
public sealed record RecordInvestigationInput(Guid RepairId, InvestigationOutcome Outcome, bool PhysicalInspection, string Findings, DateOnly ConcludedOn);

[Action(
    "record_investigation",
    "Record what an investigation found: no_hazard, significant_hazard or emergency_hazard, with a written summary for the tenant. Sets the deadline for the work and the one for sending the findings; the tenant sees them after send_findings. A later investigation replaces it.",
    Permission = "repairs.manage")]
public sealed class RecordInvestigation(IOptions<SettingsOptions> options) : IMutation<RecordInvestigationInput, Repair>, IGuardedByRules
{
    public static IReadOnlyList<BusinessRule> Rules => [RepairRules.RequestedInspection];

    public Task<OneOf<Repair, RepairNotFound, AuthRecordForbidden>> Load(RecordInvestigationInput input, ActionContext ctx)
        => RepairLookup.FindManaged(input.RepairId, ctx);

    public async Task<OneOf<Success, ValidationFailed, RepairWrongStatus, RepairInvestigationDate, RuleBlocked>> Apply(
        Repair target, RecordInvestigationInput input, ActionContext ctx)
    {
        if (InvestigationFindings.Create(input.Findings).TryPickT1(out var badFindings, out var findings))
        {
            return ValidationFailed.For("findings", badFindings);
        }

        return target.Investigate(
                new Investigation(input.Outcome, input.PhysicalInspection, findings, input.ConcludedOn),
                await RepairLookup.Setting(RepairSettings.For(input.Outcome), target.BuildingId, ctx),
                await RepairLookup.Setting(RepairSettings.FindingsDays, target.BuildingId, ctx),
                RepairLookup.Clock(ctx, options.Value))
            .Match<OneOf<Success, ValidationFailed, RepairWrongStatus, RepairInvestigationDate, RuleBlocked>>(
                success => success, status => status, date => date, blocked => blocked);
    }

    public string Summarize(Repair target, RecordInvestigationInput input) => $"Record an investigation that found {RepairWords.Of(input.Outcome)}.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
