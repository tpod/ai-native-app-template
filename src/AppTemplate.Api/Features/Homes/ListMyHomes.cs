using AppTemplate.Api.Actions;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Homes;

public sealed record ListMyHomesInput;

/// <summary>Not paged: a person lives in one home, or a few.</summary>
[Query("list_my_homes", "List the homes the caller lives in now, to choose the one a repair is for.", Permission = "repairs.report")]
public sealed class ListMyHomes : IQuery<ListMyHomesInput, IReadOnlyList<MyHomeDto>>
{
    public async Task<OneOf<IReadOnlyList<MyHomeDto>>> Run(ListMyHomesInput input, ActionContext ctx)
    {
        if (ctx.User is not { } user)
        {
            return Array.Empty<MyHomeDto>();
        }

        var userId = user.Id;
        return await ctx.Db.Homes.AsNoTracking()
            .Where(h => h.Tenancies.Any(t => t.To == null && t.TenantId == userId))
            .Join(ctx.Db.Buildings, h => h.BuildingId, b => b.Id, (h, b) => new { Home = h, Building = b })
            .OrderBy(x => x.Building.Name).ThenBy(x => x.Home.Label).ThenBy(x => x.Home.Id)
            .Select(x => new MyHomeDto(x.Home.Id.Value, x.Home.Label.Value, x.Building.Name.Value, x.Building.Address.Value))
            .ToListAsync(ctx.CancellationToken);
    }
}
