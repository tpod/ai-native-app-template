using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Repairs;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Repairs;

public enum RepairSort
{
    /// <summary>The nearest one first, for the repair or its findings. Repairs that wait for nothing come last.</summary>
    Deadline,
    Reported,
}

public enum RepairUrgencyFilter
{
    Emergency,
    PossibleHazard,
    Routine,
    NotAssessed,
}

public enum RepairDeadlineFilter
{
    Overdue,
    Upcoming,
    None,
}

/// <param name="Mine">Only what the caller reported, or an officer for them.</param>
public sealed record ListRepairsInput(
    Guid? HomeId = null,
    bool? Mine = null,
    IReadOnlyList<RepairStatus>? Status = null,
    IReadOnlyList<RepairUrgencyFilter>? Urgency = null,
    IReadOnlyList<RepairDeadlineFilter>? Deadline = null,
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    RepairSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<RepairSort>;

[Query(
    "list_repairs",
    "List the repairs the caller may see: those in an officer's own buildings, or a tenant's own. The nearest deadline comes first. Search matches part of the description; deadline [\"overdue\"] shows what is late, for the repair itself (dueAt) or for sending the findings (findingsDueAt).",
    Permission = "repairs.read")]
public sealed class ListRepairs : IQuery<ListRepairsInput, Page<RepairSummaryDto>>
{
    public async Task<OneOf<Page<RepairSummaryDto>>> Run(ListRepairsInput input, ActionContext ctx)
    {
        var repairs = ctx.Db.Repairs.AsNoTracking().VisibleTo(ctx);
        if (input.HomeId is { } home)
        {
            var homeId = HomeId.From(home);
            repairs = repairs.Where(r => r.HomeId == homeId);
        }

        if (input.Mine == true)
        {
            var userId = ctx.User?.Id;
            repairs = repairs.Where(r => r.TenantId == userId);
        }

        var homes = ctx.Db.Homes;
        var buildings = ctx.Db.Buildings;
        return await ListAt(ctx.Time.GetUtcNow()).ToPage(
            repairs,
            input,
            r => new RepairSummaryDto(
                r.Id.Value,
                r.Category,
                homes.First(h => h.Id == r.HomeId).Label.Value,
                buildings.First(b => b.Id == r.BuildingId).Name.Value,
                r.Status,
                r.Urgency,
                r.ReportedAt,
                r.DueFor,
                r.DueAt,
                r.DueOn,
                r.FindingsDueAt),
            ctx.CancellationToken);
    }

    /// <summary>Not a static field, as in other lists: what is overdue depends on the moment.</summary>
    private static ListDefinition<Repair, ListRepairsInput, RepairSort> ListAt(DateTimeOffset now)
        => ListDefinition.For<Repair, ListRepairsInput, RepairSort>(r => r.Id)
            .Search(r => r.Description)
            .Filter(i => i.Status, r => r.Status)
            .Filter(
                i => i.Urgency,
                r => r.Urgency == RepairUrgency.Emergency ? RepairUrgencyFilter.Emergency
                    : r.Urgency == RepairUrgency.PossibleHazard ? RepairUrgencyFilter.PossibleHazard
                    : r.Urgency == RepairUrgency.Routine ? RepairUrgencyFilter.Routine
                    : RepairUrgencyFilter.NotAssessed)
            .Filter(
                i => i.Deadline,
                r => r.DueAt <= now || r.FindingsDueAt <= now ? RepairDeadlineFilter.Overdue
                    : r.DueAt != null || r.FindingsDueAt != null ? RepairDeadlineFilter.Upcoming
                    : RepairDeadlineFilter.None)
            .SortNullsLast(RepairSort.Deadline, r => r.FindingsDueAt == null || r.DueAt < r.FindingsDueAt ? r.DueAt : r.FindingsDueAt)
            .Sort(RepairSort.Reported, r => r.ReportedAt)
            .Build();
}
