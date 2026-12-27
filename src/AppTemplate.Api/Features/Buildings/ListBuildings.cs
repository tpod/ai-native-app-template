using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Domain.Buildings;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Buildings;

public enum BuildingSort
{
    Name,
    Status,
}

public sealed record ListBuildingsInput(
    IReadOnlyList<BuildingStatus>? Status = null,
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    BuildingSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<BuildingSort>;

[Query(
    "list_buildings",
    "List buildings with their number of homes, by default ordered by name. Search matches part of the name or address; status keeps buildings in any of the given statuses (active, archived).",
    Permission = "buildings.read")]
public sealed class ListBuildings : IQuery<ListBuildingsInput, Page<BuildingSummaryDto>>
{
    private static readonly ListDefinition<Building, ListBuildingsInput, BuildingSort> List =
        ListDefinition.For<Building, ListBuildingsInput, BuildingSort>(b => b.Id)
            .Search(b => b.Name, b => b.Address)
            .Filter(i => i.Status, b => b.Status)
            .Sort(BuildingSort.Name, b => b.Name)
            .Sort(BuildingSort.Status, b => b.Status)
            .Build();

    // The number of homes is no secret: only the homes themselves belong to the officers.
    public async Task<OneOf<Page<BuildingSummaryDto>>> Run(ListBuildingsInput input, ActionContext ctx)
        => await List.ToPage(
            ctx.Db.Buildings.AsNoTracking(),
            input,
            b => new BuildingSummaryDto(b.Id.Value, b.Name.Value, b.Address.Value, b.Status, ctx.Db.Homes.Count(h => h.BuildingId == b.Id)),
            ctx.CancellationToken);
}
