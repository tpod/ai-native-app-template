using AppTemplate.Api.Actions;
using AppTemplate.Domain.Repairs;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

public sealed record ConfirmRepairInput(Guid RepairId);

[Action(
    "confirm_repair",
    "Record that the tenant says the problem is solved. An officer then closes the repair. When it is not solved, use reopen_repair.",
    Permission = "repairs.report")]
public sealed class ConfirmRepair : IMutation<ConfirmRepairInput, Repair>
{
    // Everyone who may see the repair may answer: the tenant, or an officer who heard it from them.
    public async Task<OneOf<Repair, RepairNotFound>> Load(ConfirmRepairInput input, ActionContext ctx)
        => await RepairLookup.Find(input.RepairId, ctx) is { } repair ? repair : new RepairNotFound(RepairId.From(input.RepairId));

    public Task<OneOf<Success, RepairWrongStatus>> Apply(Repair target, ConfirmRepairInput input, ActionContext ctx) => Task.FromResult(target.Confirm());

    public string Summarize(Repair target, ConfirmRepairInput input) => "Confirm that the problem is solved.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
