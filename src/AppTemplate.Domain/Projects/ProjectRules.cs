using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Domain.Projects;

/// <summary>The business rules of the example. They are made up, and so are their sources.</summary>
public static class ProjectRules
{
    private const string Owner = "Project office";

    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static readonly HardRule ArchiveNeedsTasksDone = new()
    {
        Id = "project.archive_needs_tasks_done",
        Statement = "A project with open tasks cannot be archived.",
        Owner = Owner,
        Topic = ProjectTopics.Projects,
        ValidFrom = Start,
        Sources =
        [
            new(SourceType.InternalDecision, "Example decision 1", Link: null, SourceWeight.Binding, "The whole rule"),
        ],
    };

    /// <summary>Its number is the setting <see cref="ProjectSettings.OpenTaskLimit"/>, for the project or the standard level.</summary>
    public static readonly SoftRule OpenTasksLimit = new()
    {
        Id = "project.open_tasks_limit",
        Statement = "A project has at most {project.open_task_limit} open tasks.",
        Owner = Owner,
        Topic = ProjectTopics.Projects,
        ValidFrom = Start,
        Settings = [ProjectSettings.OpenTaskLimit],
        Sources =
        [
            new(SourceType.InternalDecision, "Example decision 2", Link: null, SourceWeight.Binding, "The limit itself; the number is the setting project.open_task_limit"),
            new(SourceType.IndustryCode, "Example planning guide", new Uri("https://example.com/planning-guide"), SourceWeight.Background, "Why a project limits its open tasks"),
        ],
    };
}
