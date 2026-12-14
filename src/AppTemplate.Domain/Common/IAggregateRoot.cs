using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Domain.Common;

public interface IAggregateRoot
{
    int Version { get; }
    IReadOnlyList<IDomainEvent> DomainEvents { get; }
    void ClearDomainEvents();
    void IncrementVersion();

    /// <summary>
    /// Every rule the aggregate enforced since it was loaded, broken or not. Implemented explicitly by
    /// <see cref="AggregateRoot{TId}"/>, so EF does not try to map it.
    /// </summary>
    IReadOnlyList<RuleFinding> RuleFindings { get; }
}
