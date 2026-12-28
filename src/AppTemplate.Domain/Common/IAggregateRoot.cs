using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Domain.Common;

public interface IAggregateRoot
{
    int Version { get; }
    IReadOnlyList<IDomainEvent> DomainEvents { get; }
    void ClearDomainEvents();
    void IncrementVersion();

    /// <summary>
    /// Raises an event about something the framework keeps for this record, such as a planned run. Only the framework
    /// calls it: a change of the record's own state raises its event inside the method that makes it.
    /// </summary>
    void RaiseFrameworkEvent(IDomainEvent e);

    /// <summary>
    /// Every rule the aggregate enforced since it was loaded, broken or not. Implemented explicitly by
    /// <see cref="AggregateRoot{TId}"/>, so EF does not try to map it.
    /// </summary>
    IReadOnlyList<RuleFinding> RuleFindings { get; }
}
