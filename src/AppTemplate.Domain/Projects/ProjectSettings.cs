using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Domain.Projects;

/// <summary>The runtime settings of the example. Changed with change_setting; listed by list_settings.</summary>
/// <remarks>
/// A hard rule that sets an end of a setting's range is declared here, before the setting, and not in
/// <see cref="ProjectRules"/>: <see cref="ProjectRules"/> reads this class, so this class must not read that one, or
/// one of the two would see the other's fields still null while they start.
/// </remarks>
public static class ProjectSettings
{
    /// <summary>A value for one project, which wins over the standard value.</summary>
    public static readonly SettingLevel Level = new("project");

    /// <summary>The upper end of <see cref="OpenTaskLimit"/>: no setting can allow more.</summary>
    public static readonly HardRule OpenTasksCap = new()
    {
        Id = "project.open_tasks_cap",
        Statement = "A project never has more than 50 open tasks.",
        Owner = "Project office",
        Topic = ProjectTopics.Projects,
        ValidFrom = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        Sources =
        [
            new(SourceType.IndustryCode, "Example project standard, clause 4", new Uri("https://example.com/project-standard"), SourceWeight.Binding, "The cap of 50 open tasks"),
        ],
    };

    public static readonly Setting<int> OpenTaskLimit = new()
    {
        Name = "project.open_task_limit",
        Label = "Open tasks per project",
        Description = "Above this many open tasks, adding a task warns.",
        Unit = "tasks",
        Owner = "Project office",
        Topic = ProjectTopics.Projects,
        Default = 10,
        Min = SettingBound.Of(1, "A project needs room for one task."),
        Max = SettingBound.Of(50, OpenTasksCap),
        Levels = [Level],
        ScopeChangePermission = "projects.write",
    };
}
