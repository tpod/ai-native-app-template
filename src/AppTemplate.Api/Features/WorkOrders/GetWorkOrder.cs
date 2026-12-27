using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.WorkOrders;

public sealed record GetWorkOrderInput(Guid WorkOrderId);

[Query(
    "get_work_order",
    "Get one job: where it is, what to do, its deadline and its visit. dueAt is the first moment that is too late, in UTC; dueOn is the last day in time, for a deadline in days.",
    Permission = "work_orders.read")]
public sealed class GetWorkOrder : IQuery<GetWorkOrderInput, WorkOrderDetailDto>
{
    public async Task<OneOf<WorkOrderDetailDto, WorkOrderNotFound, AuthRecordForbidden>> Run(GetWorkOrderInput input, ActionContext ctx)
    {
        var id = WorkOrderId.From(input.WorkOrderId);
        if (await ctx.Db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ctx.CancellationToken) is not { } order)
        {
            return new WorkOrderNotFound(id);
        }

        if (!ctx.Access.CanSeeAny(order.AccessGroups))
        {
            return new AuthRecordForbidden(nameof(WorkOrder), input.WorkOrderId.ToString());
        }

        var home = await ctx.Db.Homes.AsNoTracking().FirstAsync(h => h.Id == order.HomeId, ctx.CancellationToken);
        var building = await ctx.Db.Buildings.AsNoTracking().FirstAsync(b => b.Id == order.BuildingId, ctx.CancellationToken);
        var contractor = await ctx.Db.Contractors.AsNoTracking().FirstAsync(c => c.Id == order.ContractorId, ctx.CancellationToken);
        return new WorkOrderDetailDto(
            order.Id.Value,
            order.RepairId.Value,
            home.Id.Value,
            home.Label.Value,
            building.Id.Value,
            building.Name.Value,
            building.Address.Value,
            contractor.Id.Value,
            contractor.Name.Value,
            order.Instructions.Value,
            order.Status,
            order.GasWork,
            order.Estimate.Value,
            order.DueAt,
            order.DueOn,
            order.VisitAt,
            WorkOrderLookup.IsManaged(order, ctx),
            order.Version);
    }
}
