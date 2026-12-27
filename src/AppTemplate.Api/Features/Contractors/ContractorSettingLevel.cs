using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Contractors;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Contractors;

/// <summary>The <see cref="ContractorSettings.Level"/> level: a contractor's own setting values. Found by <c>AddSettings</c> by itself.</summary>
public sealed class ContractorSettingLevel : ISettingLevelScope
{
    public SettingLevel Level => ContractorSettings.Level;

    /// <summary>True when the contractor exists: all staff see all contractors, and so their values.</summary>
    public Task<bool> IsVisible(Guid scopeId, ActionContext ctx)
    {
        var id = ContractorId.From(scopeId);
        return ctx.Db.Contractors.AsNoTracking().AnyAsync(c => c.Id == id, ctx.CancellationToken);
    }

    /// <summary>Always: the setting's permission is enough, as nobody is responsible for only some contractors.</summary>
    public Task<bool> MayChange(Guid scopeId, ActionContext ctx) => Task.FromResult(true);
}
