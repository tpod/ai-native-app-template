using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.WorkOrders;

/// <summary>Reads shared by the actions on work orders.</summary>
internal static class WorkOrderLookup
{
    /// <summary>The tracked work order with this id, or null.</summary>
    public static Task<WorkOrder?> Find(Guid id, ActionContext ctx)
    {
        var orderId = WorkOrderId.From(id);
        return ctx.Db.WorkOrders.FirstOrDefaultAsync(w => w.Id == orderId, ctx.CancellationToken);
    }

    /// <summary>Those of every building, also ones the caller does not see: the limit is about all the work of the firm.</summary>
    public static Task<int> CountOpenJobs(ContractorId contractorId, ActionContext ctx)
        => ctx.Db.WorkOrders.CountAsync(
            w => w.ContractorId == contractorId && (w.Status == WorkOrderStatus.Assigned || w.Status == WorkOrderStatus.Planned), ctx.CancellationToken);

    /// <summary>Other repairs of the same kind in the same home that were closed in the last so many days.</summary>
    public static Task<int> CountFixedLately(Repair repair, int days, ActionContext ctx)
    {
        var since = ctx.Time.GetUtcNow().AddDays(-days);
        return ctx.Db.Repairs.CountAsync(
            r => r.HomeId == repair.HomeId && r.Category == repair.Category && r.Id != repair.Id && r.ClosedAt > since, ctx.CancellationToken);
    }

    /// <summary>Whether the caller is an officer of the building. A user of the contractor sees the job as well, and does not manage it.</summary>
    public static bool IsManaged(WorkOrder order, ActionContext ctx) => BuildingLookup.IsOfficerOf(order.BuildingId, ctx);
}
