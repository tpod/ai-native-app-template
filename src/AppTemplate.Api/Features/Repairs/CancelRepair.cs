using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Repairs;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

public sealed record CancelRepairInput(Guid RepairId);

[Action(
    "cancel_repair",
    "Cancel a repair that was reported twice or by mistake, before any work is done. It cannot be undone; the tenant can report the problem again.",
    Destructive = true,
    Permission = "repairs.manage")]
public sealed class CancelRepair : IMutation<CancelRepairInput, Repair>
{
    public Task<OneOf<Repair, RepairNotFound, AuthRecordForbidden>> Load(CancelRepairInput input, ActionContext ctx) => RepairLookup.FindManaged(input.RepairId, ctx);

    public Task<OneOf<Success, RepairWrongStatus, RepairHasOpenWorkOrders>> Apply(Repair target, CancelRepairInput input, ActionContext ctx) => Task.FromResult(target.Cancel());

    public string Summarize(Repair target, CancelRepairInput input) => "Cancel the repair.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
