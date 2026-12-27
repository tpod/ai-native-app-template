using AppTemplate.Api.Actions;
using AppTemplate.Domain.WorkOrders;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.WorkOrders;

public sealed record CompleteWorkOrderInput(Guid WorkOrderId);

[Action(
    "complete_work_order",
    "Say that the job of a work order is done. The repair follows by itself: with its last open work order, its work is done. It cannot be undone.",
    Permission = "work_orders.work")]
public sealed class CompleteWorkOrder : IMutation<CompleteWorkOrderInput, WorkOrder>
{
    public async Task<OneOf<WorkOrder, WorkOrderNotFound>> Load(CompleteWorkOrderInput input, ActionContext ctx)
        => await WorkOrderLookup.Find(input.WorkOrderId, ctx) is { } order ? order : new WorkOrderNotFound(WorkOrderId.From(input.WorkOrderId));

    public Task<OneOf<Success, WorkOrderFinished>> Apply(WorkOrder target, CompleteWorkOrderInput input, ActionContext ctx) => Task.FromResult(target.Complete());

    public string Summarize(WorkOrder target, CompleteWorkOrderInput input) => "Mark the job as done.";

    public object ToResult(WorkOrder target) => WorkOrderDto.From(target);
}
