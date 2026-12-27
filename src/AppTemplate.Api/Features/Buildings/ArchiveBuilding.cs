using AppTemplate.Api.Actions;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Repairs;
using Microsoft.EntityFrameworkCore;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Buildings;

public sealed record ArchiveBuildingInput(Guid BuildingId);

[Action("archive_building", "Archive a building that nobody lives in any more and that has no open repair. It can no longer be renamed or get homes, tenants or officers, and its name becomes free.", Destructive = true, Permission = "buildings.manage")]
public sealed class ArchiveBuilding : IMutation<ArchiveBuildingInput, Building>
{
    public async Task<OneOf<Building, BuildingNotFound>> Load(ArchiveBuildingInput input, ActionContext ctx)
        => await BuildingLookup.Find(input.BuildingId, ctx) is { } building ? building : new BuildingNotFound(BuildingId.From(input.BuildingId));

    // A move-in or a report that commits at the same moment is not seen. Both can still be finished, so nothing is stuck.
    public async Task<OneOf<Success, BuildingIsArchived, BuildingInUse>> Apply(Building target, ArchiveBuildingInput input, ActionContext ctx)
        => target.Archive(
            await ctx.Db.Homes.CountAsync(h => h.BuildingId == target.Id && h.Tenancies.Any(t => t.To == null), ctx.CancellationToken),
            await ctx.Db.Repairs.CountAsync(
                r => r.BuildingId == target.Id && r.Status != RepairStatus.Closed && r.Status != RepairStatus.Cancelled, ctx.CancellationToken));

    public string Summarize(Building target, ArchiveBuildingInput input) => $"Archive building '{target.Name.Value}'.";

    public object ToResult(Building target) => BuildingDto.From(target);
}
