using System.Text.Json;
using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.WorkOrders;

[Error("work_order.not_found", ErrorKind.NotFound, "Work order not found")]
public sealed record WorkOrderNotFound(WorkOrderId WorkOrderId) : AppError
{
    public override string Message => $"Work order {WorkOrderId.Value} does not exist.";
    public override string Suggestion => "Find the work order with list_work_orders.";
    public override object? Details => new { workOrderId = WorkOrderId.Value };
}

[Error("work_order.finished", ErrorKind.Conflict, "Work order is finished")]
public sealed record WorkOrderFinished(WorkOrderId WorkOrderId, WorkOrderStatus Status) : AppError
{
    public override string Message => $"Work order {WorkOrderId.Value} is {Name(Status)}, and nothing about it changes any more.";
    public override string Suggestion => "When there is more to do, an officer creates a new one with create_work_order.";
    public override object? Details => new { workOrderId = WorkOrderId.Value, status = Name(Status) };

    private static string Name(WorkOrderStatus status) => JsonNamingPolicy.SnakeCaseLower.ConvertName(status.ToString());
}

[Error("work_order.not_done", ErrorKind.Conflict, "Work order is not done")]
public sealed record WorkOrderNotDone(WorkOrderId WorkOrderId) : AppError
{
    public override string Message => $"Work order {WorkOrderId.Value} is not done yet.";
    public override string Suggestion => "Say that the job is done with complete_work_order; the repair follows by itself.";
    public override object? Details => new { workOrderId = WorkOrderId.Value };
}

[Error("work_order.visit_in_past", ErrorKind.Conflict, "Visit is in the past")]
public sealed record WorkOrderVisitInPast(DateTimeOffset VisitAt) : AppError
{
    public override string Message => "A visit cannot be planned at a moment that has passed.";
    public override string Suggestion => "Choose a later moment. When the work is done already, use complete_work_order.";
    public override object? Details => new { visitAt = VisitAt };
}
