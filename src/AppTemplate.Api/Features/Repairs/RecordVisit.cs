using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

public sealed record RecordVisitInput(Guid RepairId, Guid WorkOrderId);

[Action(
    "record_visit",
    "Copy the time of the visit from a work order to its repair, where the tenant sees it. The app does this by itself after plan_visit; call it only when that failed (list_outbox_deliveries). Changes nothing when the repair knows it already.",
    Permission = "repairs.manage")]
public sealed class RecordVisit : IMutation<RecordVisitInput, Repair>
{
    private DateTimeOffset? _visitAt;

    public async Task<OneOf<Repair, RepairNotFound, AuthRecordForbidden, WorkOrderNotFound>> Load(RecordVisitInput input, ActionContext ctx)
    {
        var found = await RepairLookup.FindManaged(input.RepairId, ctx);
        if (!found.TryPickT0(out var repair, out var problem))
        {
            return problem.Match<OneOf<Repair, RepairNotFound, AuthRecordForbidden, WorkOrderNotFound>>(notFound => notFound, forbidden => forbidden);
        }

        var orderId = WorkOrderId.From(input.WorkOrderId);
        var order = await ctx.Db.WorkOrders.AsNoTracking()
            .Where(w => w.Id == orderId && w.RepairId == repair.Id)
            .Select(w => new { w.VisitAt })
            .FirstOrDefaultAsync(ctx.CancellationToken);
        if (order is null)
        {
            return new WorkOrderNotFound(orderId);
        }

        _visitAt = order.VisitAt;
        return repair;
    }

    public Task<OneOf<Success>> Apply(Repair target, RecordVisitInput input, ActionContext ctx)
        => Task.FromResult(_visitAt is { } visitAt ? target.RecordVisit(WorkOrderId.From(input.WorkOrderId), visitAt) : new Success());

    public string Summarize(Repair target, RecordVisitInput input) => "Record when the contractor comes.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
