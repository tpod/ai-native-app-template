using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Repairs;

/// <summary>Holds no tenant and none of their words, so webhooks may get it.</summary>
/// <param name="Category">In snake case, e.g. <c>damp_and_mould</c>, as every value of an enum in these events.</param>
[Event("repair.reported", 1)]
public sealed record RepairReported(
    Guid RepairId, Guid HomeId, Guid BuildingId, string Category, bool HealthRisk, bool ImmediateDanger, bool InspectionRequested) : IWebhookEvent;

[Event("repair.assessed", 1)]
public sealed record RepairAssessed(Guid RepairId, string Urgency) : IDomainEvent;

/// <summary>Holds what was written: a later investigation and a reopening replace it on the repair, and only history keeps it.</summary>
[Event("repair.investigated", 1)]
public sealed record RepairInvestigated(Guid RepairId, string Outcome, bool PhysicalInspection, string Findings, DateOnly InvestigatedOn) : IDomainEvent;

[Event("repair.findings_sent", 1)]
public sealed record RepairFindingsSent(Guid RepairId) : IDomainEvent;

/// <remarks>
/// An emergency's deadline is a moment counted from now. It would differ between a preview and its execute, so the event
/// leaves it out; whoever needs it reads the repair.
/// </remarks>
/// <param name="DueFor">What must have happened by then. Null when there is no deadline any more.</param>
/// <param name="DueOn">The last day, for a deadline in days.</param>
[Event("repair.deadline_changed", 1)]
public sealed record RepairDeadlineChanged(Guid RepairId, string? DueFor, DateOnly? DueOn) : IDomainEvent;

[Event("repair.work_done", 1)]
public sealed record RepairWorkDone(Guid RepairId) : IDomainEvent;

[Event("repair.work_order_opened", 1)]
public sealed record RepairWorkOrderOpened(Guid RepairId, Guid WorkOrderId) : IDomainEvent;

[Event("repair.work_order_ended", 1)]
public sealed record RepairWorkOrderEnded(Guid RepairId, Guid WorkOrderId) : IDomainEvent;

[Event("repair.visit_recorded", 1)]
public sealed record RepairVisitRecorded(Guid RepairId, Guid WorkOrderId, DateTimeOffset VisitAt) : IDomainEvent;

[Event("repair.confirmed", 1)]
public sealed record RepairConfirmed(Guid RepairId) : IDomainEvent;

[Event("repair.reopened", 1)]
public sealed record RepairReopened(Guid RepairId) : IDomainEvent;

[Event("repair.closed", 1)]
public sealed record RepairClosed(Guid RepairId) : IWebhookEvent;

[Event("repair.cancelled", 1)]
public sealed record RepairCancelled(Guid RepairId) : IDomainEvent;
