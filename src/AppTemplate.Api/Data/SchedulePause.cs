using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Data;

/// <summary>
/// Says that a record is paused: nothing planned for it starts, also what is planned during the pause. It exists as long
/// as the pause does, and belongs to the record like a <see cref="ScheduledRun"/>.
/// </summary>
public sealed class SchedulePause(string subjectType, string subjectId, DateTimeOffset pausedAt) : IOwnedBySubject
{
    public string SubjectType { get; private set; } = subjectType;

    public string SubjectId { get; private set; } = subjectId;

    [WhenSaved]
    public DateTimeOffset PausedAt { get; private set; } = pausedAt;
}
