using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.Repairs;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.WorkOrders;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.WorkOrders;

public sealed record CancelWorkOrderInput(Guid WorkOrderId);

[Action(
    "cancel_work_order",
    "Cancel a job that is not done, for example to give it to another contractor. The repair stays open. It cannot be undone.",
    Destructive = true,
    Permission = "work_orders.manage")]
public sealed class CancelWorkOrder : IMutation<CancelWorkOrderInput, WorkOrder>
{
    private Repair? _repair;

    public async Task<OneOf<WorkOrder, WorkOrderNotFound, AuthRecordForbidden>> Load(CancelWorkOrderInput input, ActionContext ctx)
    {
        if (await WorkOrderLookup.Find(input.WorkOrderId, ctx) is not { } order)
        {
            return new WorkOrderNotFound(WorkOrderId.From(input.WorkOrderId));
        }

        if (!WorkOrderLookup.IsManaged(order, ctx))
        {
            return new AuthRecordForbidden(nameof(WorkOrder), input.WorkOrderId.ToString());
        }

        _repair = await RepairLookup.Find(order.RepairId.Value, ctx);
        return order;
    }

    /// <summary>Changes the repair too: a repair with an open work order cannot be closed.</summary>
    public Task<OneOf<Success, WorkOrderFinished>> Apply(WorkOrder target, CancelWorkOrderInput input, ActionContext ctx)
    {
        var result = target.Cancel();
        if (result.IsT0)
        {
            _repair!.DropWorkOrder(target.Id);
        }

        return Task.FromResult(result);
    }

    public string Summarize(WorkOrder target, CancelWorkOrderInput input) => "Cancel the job.";

    public object ToResult(WorkOrder target) => WorkOrderDto.From(target);
}
