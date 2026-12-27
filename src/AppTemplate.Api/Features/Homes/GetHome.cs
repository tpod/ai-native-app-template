using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Homes;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Homes;

public sealed record GetHomeInput(Guid HomeId);

[Query("get_home", "Get one home in the caller's own buildings, with everyone who lives or lived there, the newest first.", Permission = "homes.read")]
public sealed class GetHome : IQuery<GetHomeInput, HomeDetailDto>
{
    public async Task<OneOf<HomeDetailDto, HomeNotFound, AuthRecordForbidden>> Run(GetHomeInput input, ActionContext ctx)
    {
        var id = HomeId.From(input.HomeId);
        if (await ctx.Db.Homes.AsNoTracking().Include(h => h.Tenancies).FirstOrDefaultAsync(h => h.Id == id, ctx.CancellationToken) is not { } home)
        {
            return new HomeNotFound(id);
        }

        if (!ctx.Access.CanSeeAny(home.AccessGroups))
        {
            return new AuthRecordForbidden(nameof(Home), input.HomeId.ToString());
        }

        var building = await ctx.Db.Buildings.AsNoTracking().FirstAsync(b => b.Id == home.BuildingId, ctx.CancellationToken);
        var tenantIds = home.Tenancies.Select(t => t.TenantId).Distinct().ToList();
        var names = await ctx.Db.Users.AsNoTracking().Where(u => tenantIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name.Value, ctx.CancellationToken);
        return new HomeDetailDto(
            home.Id.Value,
            home.Label.Value,
            building.Id.Value,
            building.Name.Value,
            building.Status == BuildingStatus.Archived,
            BuildingLookup.IsOfficerOf(building.Id, ctx),
            home.Version,
            [.. home.Tenancies
                .OrderBy(t => t.To is not null).ThenByDescending(t => t.From).ThenBy(t => t.Id.Value)
                .Select(t => new TenancyDto(t.Id.Value, t.TenantId.Value, names[t.TenantId], t.From, t.To))]);
    }
}
