using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Agents;

public readonly record struct AgentConnectionId : IValueObject<AgentConnectionId, Guid>
{
    private AgentConnectionId(Guid value) => Value = value;

    public Guid Value { get; }

    public static AgentConnectionId From(Guid value) => new(value);

    public static AgentConnectionId FromTrusted(Guid value) => new(value);
}
