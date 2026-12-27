using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Projects;

/// <summary>
/// The <see cref="ProjectSettings.Level"/> level: a project's own setting values. Found by <c>AddSettings</c> by itself.
/// </summary>
public sealed class ProjectSettingLevel : ISettingLevelScope
{
    public SettingLevel Level => ProjectSettings.Level;

    /// <summary>
    /// True when the project exists. <see cref="Project"/> is not access-grouped; an app that groups it filters here with
    /// <c>.VisibleTo(ctx)</c>, so nobody reads or sets the values of a project they cannot see.
    /// </summary>
    public Task<bool> IsVisible(Guid scopeId, ActionContext ctx)
    {
        var id = ProjectId.From(scopeId);
        return ctx.Db.Projects.AsNoTracking().AnyAsync(p => p.Id == id, ctx.CancellationToken);
    }

    /// <summary>Always: whoever may change projects may change every project.</summary>
    public Task<bool> MayChange(Guid scopeId, ActionContext ctx) => Task.FromResult(true);
}
