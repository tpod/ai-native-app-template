using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.WorkOrders;

public enum WorkOrderSort
{
    /// <summary>The nearest one first. Finished jobs and those without a deadline come last.</summary>
    Deadline,

    /// <summary>The next visit first. Jobs without one come last.</summary>
    Visit,
}

public enum WorkOrderDeadlineFilter
{
    Overdue,
    Upcoming,
    None,
}

public sealed record ListWorkOrdersInput(
    Guid? RepairId = null,
    Guid? ContractorId = null,
    IReadOnlyList<WorkOrderStatus>? Status = null,
    IReadOnlyList<WorkOrderDeadlineFilter>? Deadline = null,
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    WorkOrderSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<WorkOrderSort>;

[Query(
    "list_work_orders",
    "List the jobs the caller may see: those in an officer's own buildings, or those of a contractor's own firm. The nearest deadline comes first. Search matches part of the instructions; status [\"assigned\", \"planned\"] keeps the open ones, and deadline [\"overdue\"] those that are late.",
    Permission = "work_orders.read")]
public sealed class ListWorkOrders : IQuery<ListWorkOrdersInput, Page<WorkOrderSummaryDto>>
{
    public async Task<OneOf<Page<WorkOrderSummaryDto>>> Run(ListWorkOrdersInput input, ActionContext ctx)
    {
        var orders = ctx.Db.WorkOrders.AsNoTracking().VisibleTo(ctx);
        if (input.RepairId is { } repair)
        {
            var repairId = RepairId.From(repair);
            orders = orders.Where(w => w.RepairId == repairId);
        }

        if (input.ContractorId is { } contractor)
        {
            var contractorId = ContractorId.From(contractor);
            orders = orders.Where(w => w.ContractorId == contractorId);
        }

        var homes = ctx.Db.Homes;
        var buildings = ctx.Db.Buildings;
        var contractors = ctx.Db.Contractors;
        return await ListAt(ctx.Time.GetUtcNow()).ToPage(
            orders,
            input,
            w => new WorkOrderSummaryDto(
                w.Id.Value,
                w.RepairId.Value,
                homes.First(h => h.Id == w.HomeId).Label.Value,
                buildings.First(b => b.Id == w.BuildingId).Name.Value,
                w.ContractorId.Value,
                contractors.First(c => c.Id == w.ContractorId).Name.Value,
                w.Status,
                w.GasWork,
                w.Estimate.Value,
                w.DueAt,
                w.DueOn,
                w.VisitAt),
            ctx.CancellationToken);
    }

    /// <summary>Not a static field, as in other lists: what is overdue depends on the moment.</summary>
    private static ListDefinition<WorkOrder, ListWorkOrdersInput, WorkOrderSort> ListAt(DateTimeOffset now)
        => ListDefinition.For<WorkOrder, ListWorkOrdersInput, WorkOrderSort>(w => w.Id)
            .Search(w => w.Instructions)
            .Filter(i => i.Status, w => w.Status)
            .Filter(
                i => i.Deadline,
                w => w.DueAt == null || w.Status == WorkOrderStatus.Done || w.Status == WorkOrderStatus.Cancelled ? WorkOrderDeadlineFilter.None
                    : w.DueAt <= now ? WorkOrderDeadlineFilter.Overdue
                    : WorkOrderDeadlineFilter.Upcoming)
            .SortNullsLast(WorkOrderSort.Deadline, w => w.Status == WorkOrderStatus.Done || w.Status == WorkOrderStatus.Cancelled ? null : w.DueAt)
            .SortNullsLast(WorkOrderSort.Visit, w => w.Status == WorkOrderStatus.Done || w.Status == WorkOrderStatus.Cancelled ? null : w.VisitAt)
            .Build();
}
