using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Events;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.Repairs;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.WorkOrders;

/// <summary>
/// Tells the repair what happened to its jobs. A contractor cannot see the repair, so cannot change it, and the tenant
/// cannot see the work order but needs the time of the visit.
/// </summary>
/// <remarks>
/// Both actions read the work order as it is now and change nothing when the repair knows it already, so a repeated
/// delivery does no harm. An error throws, and the outbox tries again.
/// </remarks>
[Subscriber("repair-follows-work-order")]
public sealed class RepairFollowsWorkOrder(ActionRunner runner) : IDomainEventHandler<WorkOrderCompleted>, IDomainEventHandler<WorkOrderVisitPlanned>
{
    public Task Handle(WorkOrderCompleted domainEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return runner.RunOrThrowAsync("record_work_done", new RecordWorkDoneInput(domainEvent.RepairId, domainEvent.WorkOrderId), ct);
    }

    public Task Handle(WorkOrderVisitPlanned domainEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return runner.RunOrThrowAsync("record_visit", new RecordVisitInput(domainEvent.RepairId, domainEvent.WorkOrderId), ct);
    }
}

/// <summary>Gives the open jobs of a repair its new deadline. The contractor cannot see the repair.</summary>
[Subscriber("work-orders-follow-repair")]
public sealed class WorkOrdersFollowRepair(ActionRunner runner, AppDbContext db) : IDomainEventHandler<RepairDeadlineChanged>
{
    public async Task Handle(RepairDeadlineChanged domainEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var repairId = RepairId.From(domainEvent.RepairId);
        var open = await db.WorkOrders.AsNoTracking()
            .Where(w => w.RepairId == repairId && (w.Status == WorkOrderStatus.Assigned || w.Status == WorkOrderStatus.Planned))
            .Select(w => w.Id)
            .ToListAsync(ct);
        foreach (var id in open)
        {
            await runner.RunOrThrowAsync("set_work_order_deadline", new SetWorkOrderDeadlineInput(id.Value), ct);
        }
    }
}

internal static class ActionRunnerExtensions
{
    public static async Task RunOrThrowAsync(this ActionRunner runner, string action, object input, CancellationToken ct)
    {
        if ((await runner.RunAsync(action, input, null, ct)).TryPickT1(out var error, out _))
        {
            throw new InvalidOperationException($"{action} failed: {error.Code} {error.Message}");
        }
    }
}
