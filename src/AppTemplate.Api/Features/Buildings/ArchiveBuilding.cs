using AppTemplate.Api.Actions;
using AppTemplate.Domain.Buildings;
using Microsoft.EntityFrameworkCore;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Buildings;

public sealed record ArchiveBuildingInput(Guid BuildingId);

[Action("archive_building", "Archive a building that nobody lives in any more. It can no longer be renamed or get homes, tenants or officers, and its name becomes free.", Destructive = true, Permission = "buildings.manage")]
public sealed class ArchiveBuilding : IMutation<ArchiveBuildingInput, Building>
{
    public async Task<OneOf<Building, BuildingNotFound>> Load(ArchiveBuildingInput input, ActionContext ctx)
        => await BuildingLookup.Find(input.BuildingId, ctx) is { } building ? building : new BuildingNotFound(BuildingId.From(input.BuildingId));

    // A move-in that commits at the same moment is not seen. The tenant can still move out, so nothing is stuck.
    public async Task<OneOf<Success, BuildingIsArchived, BuildingInUse>> Apply(Building target, ArchiveBuildingInput input, ActionContext ctx)
        => target.Archive(await ctx.Db.Homes.CountAsync(h => h.BuildingId == target.Id && h.Tenancies.Any(t => t.To == null), ctx.CancellationToken));

    public string Summarize(Building target, ArchiveBuildingInput input) => $"Archive building '{target.Name.Value}'.";

    public object ToResult(Building target) => BuildingDto.From(target);
}
