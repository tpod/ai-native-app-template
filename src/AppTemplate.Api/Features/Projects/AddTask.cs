using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Projects;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Projects;

public sealed record AddTaskInput(Guid ProjectId, string Title);

[Action("add_task", "Add an open task to an active project.", Permission = "projects.write")]
public sealed class AddTask : IMutation<AddTaskInput, Project>, ICheckRulesNow<Project>
{
    public static IReadOnlyList<BusinessRule> Rules => [ProjectSettings.OpenTasksCap, ProjectRules.OpenTasksLimit];

    public async Task<RuleCheck?> CheckNow(Guid subjectId, ActionContext ctx)
        => await ProjectLookup.Find(subjectId, ctx) is { } project
            ? project.CheckAddTask(ctx.Time.GetUtcNow(), await OpenTaskLimit(project, ctx))
            : null;

    public async Task<OneOf<Project, ProjectNotFound>> Load(AddTaskInput input, ActionContext ctx)
        => await ProjectLookup.Find(input.ProjectId, ctx) is { } project ? project : new ProjectNotFound(ProjectId.From(input.ProjectId));

    public async Task<OneOf<Success, ValidationFailed, ProjectIsArchived, RuleBlocked>> Apply(Project target, AddTaskInput input, ActionContext ctx)
    {
        if (TaskTitle.Create(input.Title).TryPickT1(out var error, out var title))
        {
            return ValidationFailed.For("title", error);
        }

        return target.AddTask(TaskItemId.From(ctx.NewId()), title, await OpenTaskLimit(target, ctx), ctx.Time.GetUtcNow())
            .Match<OneOf<Success, ValidationFailed, ProjectIsArchived, RuleBlocked>>(success => success, archived => archived, blocked => blocked);
    }

    public string Summarize(Project target, AddTaskInput input)
        => $"Add task '{input.Title.Trim()}' to project '{target.Name.Value}'.";

    public object ToResult(Project target) => ProjectDto.From(target);

    /// <summary>The project's own limit when it has one, else the standard limit.</summary>
    private static Task<SettingValue<int>> OpenTaskLimit(Project project, ActionContext ctx)
        => ctx.Settings.Get(ProjectSettings.OpenTaskLimit, new SettingScope(ProjectSettings.Level, project.Id.Value));
}
