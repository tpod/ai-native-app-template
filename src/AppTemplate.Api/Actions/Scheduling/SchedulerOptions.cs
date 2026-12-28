namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>Technical settings of the scheduler, bound to the <c>Scheduler</c> configuration section. The limits of a group are runtime settings instead.</summary>
public sealed class SchedulerOptions
{
    public const string Section = "Scheduler";

    /// <summary>False keeps the background worker idle; tests run due actions themselves.</summary>
    public bool WorkerEnabled { get; set; } = true;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>The most runs of one group that a worker claims at once. They run one after the other.</summary>
    public int BatchSize { get; set; } = 10;

    /// <summary>How long a claimed run stays reserved; an expired lease is taken over. Keep it above <see cref="RunTimeout"/>.</summary>
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromSeconds(60);

    public TimeSpan RunTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>After this many failures a run needs attention.</summary>
    public int MaxFailures { get; set; } = 10;

    public TimeSpan BackoffBase { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan BackoffCap { get; set; } = TimeSpan.FromHours(1);

    /// <summary>How long after its date a run may wait for a business rule to stop applying.</summary>
    public TimeSpan RuleWaitLimit { get; set; } = TimeSpan.FromDays(30);

    /// <summary>How long done and cancelled runs are kept.</summary>
    public int RetentionDays { get; set; } = 90;
}
