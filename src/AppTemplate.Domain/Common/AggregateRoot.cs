using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Domain.Common;

public abstract class AggregateRoot<TId> : Entity<TId>, IAggregateRoot where TId : struct
{
    private readonly List<IDomainEvent> _events = [];
    private readonly List<RuleFinding> _ruleFindings = [];

    public int Version { get; private set; }

    public IReadOnlyList<IDomainEvent> DomainEvents => _events;

    public void ClearDomainEvents() => _events.Clear();

    protected void Raise(IDomainEvent e) => _events.Add(e);

    /// <summary>
    /// Applies a check's outcome. Call it before changing state, and return the result when it is not null: a broken
    /// hard rule blocks the operation. The findings are kept for the action pipeline, which turns each broken soft rule
    /// into a warning the caller must acknowledge. A check with only soft rules always returns null.
    /// </summary>
    protected RuleBlocked? Enforce(RuleCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        _ruleFindings.AddRange(check.Findings);
        return check.Blocked;
    }

    void IAggregateRoot.IncrementVersion() => Version++;

    void IAggregateRoot.RaiseFrameworkEvent(IDomainEvent e) => Raise(e);

    IReadOnlyList<RuleFinding> IAggregateRoot.RuleFindings => _ruleFindings;
}
