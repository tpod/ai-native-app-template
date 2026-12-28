namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>
/// Lets another action plan this one for a later time with <c>ctx.Schedule</c>. The input is stored until then, often
/// over many deploys, so it has a version.
/// </summary>
/// <param name="version">
/// Starts at 1. Raise it when the input changes in a way that a stored input no longer fits, and implement
/// <see cref="IUpgradesInput"/> for the runs already planned.
/// </param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class SchedulableAttribute(int version) : Attribute
{
    public int Version { get; } = version;

    /// <summary>Names the action had before, so that runs planned under them still find it.</summary>
    public string[] FormerNames { get; init; } = [];
}
