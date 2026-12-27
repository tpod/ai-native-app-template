using AppTemplate.Api.Actions;
using AppTemplate.Domain.Buildings;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Buildings;

public sealed record GetBuildingsInput(IReadOnlyList<Guid> BuildingIds);

[Query(
    "get_buildings",
    "Get up to 100 buildings by id, each as get_building returns it, in the order asked. Ids that do not exist are left out of the result.",
    Permission = "buildings.read")]
public sealed class GetBuildings : IQuery<GetBuildingsInput, IReadOnlyList<BuildingDetailDto>>
{
    public async Task<OneOf<IReadOnlyList<BuildingDetailDto>>> Run(GetBuildingsInput input, ActionContext ctx)
        => OneOf<IReadOnlyList<BuildingDetailDto>>.FromT0(await BuildingDetails.Read([.. input.BuildingIds.Distinct().Select(BuildingId.From)], ctx));
}

/// <summary>Reads what a building's page shows, for one building or a page of them.</summary>
internal static class BuildingDetails
{
    /// <returns>In the order of <paramref name="ids"/>, without those that do not exist.</returns>
    public static async Task<IReadOnlyList<BuildingDetailDto>> Read(IReadOnlyList<BuildingId> ids, ActionContext ctx)
    {
        var buildings = await ctx.Db.Buildings.AsNoTracking().Include(b => b.Officers)
            .Where(b => ids.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, ctx.CancellationToken);
        var officerIds = buildings.Values.SelectMany(b => b.Officers).Select(o => o.UserId).Distinct().ToList();
        var officers = await ctx.Db.Users.AsNoTracking()
            .Where(u => officerIds.Contains(u.Id))
            .OrderBy(u => u.Name).ThenBy(u => u.Id)
            .Select(u => new BuildingOfficerDto(u.Id.Value, u.Name.Value))
            .ToListAsync(ctx.CancellationToken);
        var homes = await ctx.Db.Homes.AsNoTracking()
            .Where(h => ids.Contains(h.BuildingId))
            .GroupBy(h => h.BuildingId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ctx.CancellationToken);
        return
        [
            .. ids.Where(buildings.ContainsKey).Select(id => buildings[id]).Select(b => new BuildingDetailDto(
                b.Id.Value,
                b.Name.Value,
                b.Address.Value,
                b.Status,
                b.Version,
                [.. officers.Where(u => b.Officers.Any(o => o.UserId.Value == u.Id))],
                homes.GetValueOrDefault(b.Id))),
        ];
    }
}
