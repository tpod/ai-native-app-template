using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Projects;

public enum ProjectSort
{
    Name,
    Status,
    TaskCount,
    OpenTaskCount,
}

public sealed record ListProjectsInput(
    IReadOnlyList<ProjectStatus>? Status = null,
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    ProjectSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<ProjectSort>;

[Query(
    "list_projects",
    "List projects, by default ordered by name. Search matches part of the name; status keeps projects in any of the given statuses (active, archived).",
    Permission = "projects.read")]
public sealed class ListProjects : IQuery<ListProjectsInput, Page<ProjectSummaryDto>>
{
    private static readonly ListDefinition<Project, ListProjectsInput, ProjectSort> List =
        ListDefinition.For<Project, ListProjectsInput, ProjectSort>(p => p.Id)
            .Search(p => p.Name)
            .Filter(i => i.Status, p => p.Status)
            .Sort(ProjectSort.Name, p => p.Name)
            .Sort(ProjectSort.Status, p => p.Status)
            .Sort(ProjectSort.TaskCount, p => p.Tasks.Count)
            .Sort(ProjectSort.OpenTaskCount, p => p.Tasks.Count(t => !t.Done))
            .Build();

    public async Task<OneOf<Page<ProjectSummaryDto>>> Run(ListProjectsInput input, ActionContext ctx)
        => await List.ToPage(
            ctx.Db.Projects.AsNoTracking(),
            input,
            p => new ProjectSummaryDto(p.Id.Value, p.Name.Value, p.Status, p.Tasks.Count, p.Tasks.Count(t => !t.Done)),
            ctx.CancellationToken);
}
