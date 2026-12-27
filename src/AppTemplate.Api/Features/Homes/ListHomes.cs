using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Homes;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Homes;

public enum HomeSort
{
    Label,
}

public sealed record ListHomesInput(
    Guid? BuildingId = null,
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    HomeSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<HomeSort>;

[Query(
    "list_homes",
    "List the homes in the caller's own buildings with who lives there now, ordered by label. Search matches part of the label; buildingId keeps the homes of one building.",
    Permission = "homes.read")]
public sealed class ListHomes : IQuery<ListHomesInput, Page<HomeSummaryDto>>
{
    private static readonly ListDefinition<Home, ListHomesInput, HomeSort> List =
        ListDefinition.For<Home, ListHomesInput, HomeSort>(h => h.Id)
            .Search(h => h.Label)
            .Sort(HomeSort.Label, h => h.Label)
            .Build();

    public async Task<OneOf<Page<HomeSummaryDto>>> Run(ListHomesInput input, ActionContext ctx)
    {
        var homes = ctx.Db.Homes.AsNoTracking().VisibleTo(ctx);
        if (input.BuildingId is { } id)
        {
            var buildingId = BuildingId.From(id);
            homes = homes.Where(h => h.BuildingId == buildingId);
        }

        var users = ctx.Db.Users;
        var buildings = ctx.Db.Buildings;
        return await List.ToPage(
            homes,
            input,
            h => new HomeSummaryDto(
                h.Id.Value,
                h.Label.Value,
                h.BuildingId.Value,
                buildings.First(b => b.Id == h.BuildingId).Name.Value,
                h.Tenancies.Where(t => t.To == null)
                    .Join(users, t => t.TenantId, u => u.Id, (t, u) => u)
                    .OrderBy(u => u.Name).Select(u => u.Name.Value).ToList()),
            ctx.CancellationToken);
    }
}
