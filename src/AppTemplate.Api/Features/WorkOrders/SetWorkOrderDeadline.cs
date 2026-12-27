using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.WorkOrders;

public sealed record SetWorkOrderDeadlineInput(Guid WorkOrderId);

[Action(
    "set_work_order_deadline",
    "Copy the deadline of the repair to one of its work orders. The app does this by itself after each change; call it only when that failed (list_outbox_deliveries). Changes nothing when they are equal.",
    Permission = "work_orders.manage")]
public sealed class SetWorkOrderDeadline : IMutation<SetWorkOrderDeadlineInput, WorkOrder>
{
    private Repair? _repair;

    public async Task<OneOf<WorkOrder, WorkOrderNotFound, AuthRecordForbidden>> Load(SetWorkOrderDeadlineInput input, ActionContext ctx)
    {
        if (await WorkOrderLookup.Find(input.WorkOrderId, ctx) is not { } order)
        {
            return new WorkOrderNotFound(WorkOrderId.From(input.WorkOrderId));
        }

        if (!WorkOrderLookup.IsManaged(order, ctx))
        {
            return new AuthRecordForbidden(nameof(WorkOrder), input.WorkOrderId.ToString());
        }

        _repair = await ctx.Db.Repairs.AsNoTracking().FirstAsync(r => r.Id == order.RepairId, ctx.CancellationToken);
        return order;
    }

    public Task<OneOf<Success>> Apply(WorkOrder target, SetWorkOrderDeadlineInput input, ActionContext ctx) => Task.FromResult(target.FollowDeadline(_repair!));

    public string Summarize(WorkOrder target, SetWorkOrderDeadlineInput input) => "Copy the deadline of the repair.";

    public object ToResult(WorkOrder target) => WorkOrderDto.From(target);
}
