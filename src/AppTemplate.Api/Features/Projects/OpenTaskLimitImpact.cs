using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Settings;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Projects;

/// <summary>
/// Says in a change_setting preview how many active projects already have more open tasks than the proposed limit.
/// Found by <c>AddSettings</c> by itself.
/// </summary>
public sealed class OpenTaskLimitImpact : ISettingImpact
{
    public string SettingName => ProjectSettings.OpenTaskLimit.Name;

    public async Task<string?> Describe(string currentText, string proposedText, SettingScope? scope, ActionContext ctx)
    {
        var limit = int.Parse(proposedText, System.Globalization.CultureInfo.InvariantCulture);
        var projects = ctx.Db.Projects.AsNoTracking().Where(p => p.Status == ProjectStatus.Active);
        if (scope is not null)
        {
            var id = ProjectId.From(scope.Id);
            projects = projects.Where(p => p.Id == id);
        }

        var over = await projects.CountAsync(p => p.Tasks.Count(t => !t.Done) > limit, ctx.CancellationToken);
        return over switch
        {
            0 => null,
            1 => $"1 active project already has more than {proposedText} open tasks.",
            _ => $"{over} active projects already have more than {proposedText} open tasks.",
        };
    }
}
