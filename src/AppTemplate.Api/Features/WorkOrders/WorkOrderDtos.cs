using AppTemplate.Domain.WorkOrders;

namespace AppTemplate.Api.Features.WorkOrders;

/// <summary>What every action on a work order returns.</summary>
/// <param name="DueAt">The first moment that is too late, taken over from the repair.</param>
/// <param name="DueOn">The last day that is in time, for a deadline in days; null for one in hours.</param>
public sealed record WorkOrderDto(
    Guid Id,
    Guid RepairId,
    Guid ContractorId,
    WorkOrderStatus Status,
    bool GasWork,
    decimal Estimate,
    DateTimeOffset? DueAt,
    DateOnly? DueOn,
    DateTimeOffset? VisitAt,
    int Version)
{
    public static WorkOrderDto From(WorkOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new(
            order.Id.Value, order.RepairId.Value, order.ContractorId.Value, order.Status, order.GasWork, order.Estimate.Value,
            order.DueAt, order.DueOn, order.VisitAt, order.Version);
    }
}

/// <summary>What <c>get_work_order</c> returns. It never holds the tenant's words or name: the contractor reads it.</summary>
/// <param name="CanManage">The caller is responsible for the building. Users of the contractor only plan the visit and finish the job.</param>
public sealed record WorkOrderDetailDto(
    Guid Id,
    Guid RepairId,
    Guid HomeId,
    string HomeLabel,
    Guid BuildingId,
    string BuildingName,
    string Address,
    Guid ContractorId,
    string ContractorName,
    string Instructions,
    WorkOrderStatus Status,
    bool GasWork,
    decimal Estimate,
    DateTimeOffset? DueAt,
    DateOnly? DueOn,
    DateTimeOffset? VisitAt,
    bool CanManage,
    int Version);

/// <summary>One row of <c>list_work_orders</c>.</summary>
public sealed record WorkOrderSummaryDto(
    Guid Id,
    Guid RepairId,
    string HomeLabel,
    string BuildingName,
    Guid ContractorId,
    string ContractorName,
    WorkOrderStatus Status,
    bool GasWork,
    decimal Estimate,
    DateTimeOffset? DueAt,
    DateOnly? DueOn,
    DateTimeOffset? VisitAt);
