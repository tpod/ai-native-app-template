using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common.Settings;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Buildings;

/// <summary>The <see cref="BuildingSettings.Level"/> level: a building's own setting values. Found by <c>AddSettings</c> by itself.</summary>
public sealed class BuildingSettingLevel : ISettingLevelScope
{
    public SettingLevel Level => BuildingSettings.Level;

    /// <summary>True when the building exists: all staff see all buildings, and so their values.</summary>
    public Task<bool> IsVisible(Guid scopeId, ActionContext ctx)
    {
        var id = BuildingId.From(scopeId);
        return ctx.Db.Buildings.AsNoTracking().AnyAsync(b => b.Id == id, ctx.CancellationToken);
    }

    /// <summary>Only the building's own officers, and administrators.</summary>
    public Task<bool> MayChange(Guid scopeId, ActionContext ctx) => Task.FromResult(BuildingLookup.IsOfficerOf(BuildingId.From(scopeId), ctx));
}
