namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>
/// Limits who may cancel, move or retry the planned runs of one record type, for a type where not everyone who may see a
/// record may also change it. A class in the Api project is found by itself. Without one, everybody with
/// <c>schedule.manage</c> who may see a record may change its runs.
/// </summary>
public interface IManagesSchedule
{
    /// <summary>The type of the records: <c>nameof(User)</c>.</summary>
    string SubjectType { get; }

    /// <summary>
    /// The ids among <paramref name="subjectIds"/>, all of records the caller may see, whose runs the caller may change.
    /// Never asked for the system, which may change all of them.
    /// </summary>
    Task<IReadOnlySet<string>> Manageable(IReadOnlyCollection<string> subjectIds, ActionContext ctx);
}
