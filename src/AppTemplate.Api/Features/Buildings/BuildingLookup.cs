using AppTemplate.Api.Actions;
using AppTemplate.Domain.Buildings;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Buildings;

/// <summary>Database reads shared by the actions on buildings and what is in them.</summary>
internal static class BuildingLookup
{
    /// <summary>The tracked building with this id, officers included, or null.</summary>
    public static Task<Building?> Find(Guid id, ActionContext ctx) => Find(BuildingId.From(id), ctx);

    public static Task<Building?> Find(BuildingId id, ActionContext ctx)
        => ctx.Db.Buildings.Include(b => b.Officers).FirstOrDefaultAsync(b => b.Id == id, ctx.CancellationToken);

    /// <summary>The id of the active building that holds this name, or null. The column ignores case.</summary>
    public static Task<BuildingId?> FindNameHolder(BuildingName name, ActionContext ctx)
        => ctx.Db.Buildings
            .Where(b => b.Status == BuildingStatus.Active && b.Name == name)
            .Select(b => (BuildingId?)b.Id)
            .FirstOrDefaultAsync(ctx.CancellationToken);

    /// <summary>Whether the caller is an officer of this building, an administrator or the system. Seeing a building is not enough to change what is in it.</summary>
    public static bool IsOfficerOf(BuildingId id, ActionContext ctx) => ctx.Access.CanSeeGroup(id.ToAccessGroup().Value);
}
