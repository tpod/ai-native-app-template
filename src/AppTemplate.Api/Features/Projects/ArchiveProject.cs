using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Projects;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Projects;

public sealed record ArchiveProjectInput(Guid ProjectId);

[Action("archive_project", "Archive a project. An archived project is read-only, and its name becomes free for a new project.", Destructive = true, Permission = "projects.write")]
public sealed class ArchiveProject : IMutation<ArchiveProjectInput, Project>, ICheckRulesNow<Project>
{
    public static IReadOnlyList<BusinessRule> Rules => [ProjectRules.ArchiveNeedsTasksDone];

    public async Task<RuleCheck?> CheckNow(Guid subjectId, ActionContext ctx)
        => (await ProjectLookup.Find(subjectId, ctx))?.CheckArchive(ctx.Time.GetUtcNow());

    public async Task<OneOf<Project, ProjectNotFound>> Load(ArchiveProjectInput input, ActionContext ctx)
        => await ProjectLookup.Find(input.ProjectId, ctx) is { } project ? project : new ProjectNotFound(ProjectId.From(input.ProjectId));

    public Task<OneOf<Success, ProjectIsArchived, RuleBlocked>> Apply(Project target, ArchiveProjectInput input, ActionContext ctx)
        => Task.FromResult(target.Archive(ctx.Time.GetUtcNow()));

    public string Summarize(Project target, ArchiveProjectInput input) => $"Archive project '{target.Name.Value}'.";

    public object ToResult(Project target) => ProjectDto.From(target);
}
