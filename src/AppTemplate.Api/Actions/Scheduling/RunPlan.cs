using AppTemplate.Domain.Common.Scheduling;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>When and why an action is planned, for <see cref="ActionContext.Schedule"/>.</summary>
public sealed record RunPlan
{
    /// <summary>
    /// What the run is for, matching <c>^[a-z0-9-]+$</c>. A record has at most one open run per purpose: planning the
    /// same purpose again moves that run. Never rename one while runs are open.
    /// </summary>
    public required string Purpose { get; init; }

    public required Due Due { get; init; }

    /// <summary>Shown to everyone who may call the planning action or see the run, and stored as the reason of the change it makes.</summary>
    public required string Why { get; init; }

    public required ScheduleGroup Group { get; init; }

    public required OnPause OnPause { get; init; }
}
