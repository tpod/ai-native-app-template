using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Homes;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Homes;

/// <summary>Database reads shared by the actions on homes.</summary>
internal static class HomeLookup
{
    /// <summary>The tracked home with this id, tenancies included, or null.</summary>
    public static Task<Home?> Find(Guid id, ActionContext ctx)
    {
        var homeId = HomeId.From(id);
        return ctx.Db.Homes.Include(h => h.Tenancies).FirstOrDefaultAsync(h => h.Id == homeId, ctx.CancellationToken);
    }

    /// <summary>The id of the home in this building that has the label, or null. The column ignores case.</summary>
    public static Task<HomeId?> FindLabelHolder(BuildingId buildingId, HomeLabel label, ActionContext ctx)
        => ctx.Db.Homes
            .Where(h => h.BuildingId == buildingId && h.Label == label)
            .Select(h => (HomeId?)h.Id)
            .FirstOrDefaultAsync(ctx.CancellationToken);

    /// <summary>The day it is in the app's time zone.</summary>
    public static DateOnly Today(ActionContext ctx, SettingsOptions options) => CalendarDays.Today(ctx.Time.GetUtcNow(), options.Zone);
}
