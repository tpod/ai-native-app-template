using AppTemplate.Api.Actions;
using AppTemplate.Domain.Buildings;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Buildings;

public sealed record GetBuildingInput(Guid BuildingId);

[Query("get_building", "Get one building with its officers and its number of homes. The homes are in list_homes.", Permission = "buildings.read")]
public sealed class GetBuilding : IQuery<GetBuildingInput, BuildingDetailDto>
{
    public async Task<OneOf<BuildingDetailDto, BuildingNotFound>> Run(GetBuildingInput input, ActionContext ctx)
    {
        var id = BuildingId.From(input.BuildingId);
        if (await ctx.Db.Buildings.AsNoTracking().Include(b => b.Officers).FirstOrDefaultAsync(b => b.Id == id, ctx.CancellationToken) is not { } building)
        {
            return new BuildingNotFound(id);
        }

        var officerIds = building.Officers.Select(o => o.UserId).ToList();
        var officers = await ctx.Db.Users.AsNoTracking()
            .Where(u => officerIds.Contains(u.Id))
            .OrderBy(u => u.Name).ThenBy(u => u.Id)
            .Select(u => new BuildingOfficerDto(u.Id.Value, u.Name.Value))
            .ToListAsync(ctx.CancellationToken);
        var homes = await ctx.Db.Homes.CountAsync(h => h.BuildingId == id, ctx.CancellationToken);
        return new BuildingDetailDto(
            building.Id.Value, building.Name.Value, building.Address.Value, building.Status, building.Version, officers, homes);
    }
}
