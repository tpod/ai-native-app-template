using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Repairs;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

public sealed record SendFindingsInput(Guid RepairId);

/// <remarks>The app sends no email or letter itself. This records that the tenant got the summary, and shows it to them here.</remarks>
[Action(
    "send_findings",
    "Record that the tenant has been given the written findings of the investigation. They can then read them in the app; no email or letter is sent.",
    Permission = "repairs.manage")]
public sealed class SendFindings : IMutation<SendFindingsInput, Repair>
{
    public Task<OneOf<Repair, RepairNotFound, AuthRecordForbidden>> Load(SendFindingsInput input, ActionContext ctx) => RepairLookup.FindManaged(input.RepairId, ctx);

    public Task<OneOf<Success, RepairNotInvestigated, RepairFindingsAlreadySent>> Apply(Repair target, SendFindingsInput input, ActionContext ctx)
        => Task.FromResult(target.SendFindings(ctx.Time.GetUtcNow()));

    public string Summarize(Repair target, SendFindingsInput input) => "Give the findings to the tenant.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
