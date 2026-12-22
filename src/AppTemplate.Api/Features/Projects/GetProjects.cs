using AppTemplate.Api.Actions;
using AppTemplate.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Projects;

public sealed record GetProjectsInput(IReadOnlyList<Guid> ProjectIds);

[Query(
    "get_projects",
    "Get up to 100 projects with their tasks by id, in the order asked. Ids that do not exist are left out of the result.",
    Permission = "projects.read")]
public sealed class GetProjects : IQuery<GetProjectsInput, IReadOnlyList<ProjectDto>>
{
    public async Task<OneOf<IReadOnlyList<ProjectDto>>> Run(GetProjectsInput input, ActionContext ctx)
    {
        var ids = input.ProjectIds.Distinct().Select(ProjectId.From).ToList();
        var found = await ctx.Db.Projects.AsNoTracking().Include(p => p.Tasks)
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ctx.CancellationToken);
        return ids.Where(found.ContainsKey).Select(id => ProjectDto.From(found[id])).ToList();
    }
}
