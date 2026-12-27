using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.WorkOrders;

/// <summary>Holds no cost and no instructions, so webhooks may get it.</summary>
[Event("work_order.created", 1)]
public sealed record WorkOrderCreated(Guid WorkOrderId, Guid RepairId, Guid HomeId, Guid BuildingId, Guid ContractorId, bool GasWork) : IWebhookEvent;

[Event("work_order.visit_planned", 1)]
public sealed record WorkOrderVisitPlanned(Guid WorkOrderId, Guid RepairId, DateTimeOffset VisitAt, bool TenantAgreed) : IDomainEvent;

[Event("work_order.completed", 1)]
public sealed record WorkOrderCompleted(Guid WorkOrderId, Guid RepairId) : IWebhookEvent;

[Event("work_order.cancelled", 1)]
public sealed record WorkOrderCancelled(Guid WorkOrderId, Guid RepairId) : IDomainEvent;

/// <param name="DueOn">The last day, for a deadline in days. A deadline in hours is on the work order only.</param>
[Event("work_order.deadline_changed", 1)]
public sealed record WorkOrderDeadlineChanged(Guid WorkOrderId, DateOnly? DueOn) : IDomainEvent;
