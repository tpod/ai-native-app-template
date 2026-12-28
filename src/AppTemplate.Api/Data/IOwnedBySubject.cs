using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Data;

/// <summary>
/// A framework entity that belongs to a record of any type, so no foreign key can name its owner. A change to it counts
/// as a change of that record, its subject, which must be tracked: the subject raises the event
/// (<see cref="IAggregateRoot.RaiseFrameworkEvent"/>) and gets the new <c>Version</c>.
/// </summary>
public interface IOwnedBySubject
{
    /// <summary>CLR name of the subject's aggregate root, as history stores it.</summary>
    string SubjectType { get; }

    /// <summary>The subject's key, as history stores it.</summary>
    string SubjectId { get; }
}
