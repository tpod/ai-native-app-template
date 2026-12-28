using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Domain.Agents;

/// <summary>
/// An AI agent that works for a user. It may do what the user may do <b>and</b> <see cref="Permissions"/> allows, until
/// the end of <see cref="LastDay"/>. Never deleted, because history names it. Has no created time: one taken again at
/// execute would make every create differ from its preview, and history holds it.
/// </summary>
[ReadPermission("users.read")]
public sealed class AgentConnection : AggregateRoot<AgentConnectionId>
{
    /// <summary>The last day is at most this many days ahead.</summary>
    public const int MaxDays = 365;

    // EF only.
    private AgentConnection()
    {
        Name = null!;
        Permissions = null!;
    }

    private AgentConnection(AgentConnectionId id, UserId userId, AgentName name, AgentPermissions permissions, DateOnly lastDay)
    {
        Id = id;
        UserId = userId;
        Name = name;
        Permissions = permissions;
        LastDay = lastDay;
    }

    /// <summary>The user the agent works for.</summary>
    public UserId UserId { get; private set; }

    public AgentName Name { get; private set; }

    public AgentPermissions Permissions { get; private set; }

    /// <summary>The last day it works, in the app's time zone. It cannot be moved: the user connects the agent again.</summary>
    public DateOnly LastDay { get; private set; }

    public bool IsDisconnected { get; private set; }

    /// <param name="grantable">The permissions the user may give an agent now.</param>
    public static OneOf<AgentConnection, AgentPermissionNotHeld, AgentEndOutOfRange> Create(
        AgentConnectionId id, UserId userId, AgentName name, AgentPermissions permissions,
        DateOnly lastDay, DateOnly today, IReadOnlySet<string> grantable)
    {
        if (NotGrantable(permissions, grantable) is { } notHeld)
        {
            return notHeld;
        }

        var latest = today.AddDays(MaxDays);
        if (lastDay < today || lastDay > latest)
        {
            return new AgentEndOutOfRange(today, latest);
        }

        var connection = new AgentConnection(id, userId, name, permissions, lastDay);
        connection.Raise(new AgentConnectionCreated(id.Value, userId.Value, name.Value, permissions.Names, lastDay));
        return connection;
    }

    public OneOf<Success, AgentPermissionNotHeld, AgentConnectionEnded> Update(
        AgentName name, AgentPermissions permissions, DateOnly today, IReadOnlySet<string> grantable)
    {
        if (HasEnded(today))
        {
            return new AgentConnectionEnded(LastDay);
        }

        if (NotGrantable(permissions, grantable) is { } notHeld)
        {
            return notHeld;
        }

        if (Name != name || Permissions != permissions)
        {
            Name = name;
            Permissions = permissions;
            Raise(new AgentConnectionUpdated(Id.Value, name.Value, permissions.Names));
        }

        return new Success();
    }

    /// <summary>For good, also when it has ended.</summary>
    public OneOf<Success> Disconnect()
    {
        if (!IsDisconnected)
        {
            IsDisconnected = true;
            Raise(new AgentConnectionDisconnected(Id.Value));
        }

        return new Success();
    }

    public bool HasEnded(DateOnly today) => today > LastDay;

    private static AgentPermissionNotHeld? NotGrantable(AgentPermissions permissions, IReadOnlySet<string> grantable)
        => permissions.Names.Where(p => !grantable.Contains(p)).ToList() is { Count: > 0 } missing ? new AgentPermissionNotHeld(missing) : null;
}
