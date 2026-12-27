using AppTemplate.Domain.WorkOrders;

namespace AppTemplate.Domain.Repairs;

/// <summary>A job that is not finished, as the repair knows it. It holds what the tenant may know: that there is a visit, and when.</summary>
public sealed class OpenWorkOrder
{
    // EF only.
    private OpenWorkOrder()
    {
    }

    internal OpenWorkOrder(WorkOrderId workOrderId) => WorkOrderId = workOrderId;

    public WorkOrderId WorkOrderId { get; private set; }

    public DateTimeOffset? VisitAt { get; internal set; }
}
