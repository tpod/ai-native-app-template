using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Auth;

/// <summary>No user, or a session whose user no longer exists.</summary>
[Error("auth.required", ErrorKind.Unauthenticated, "Sign-in required")]
public sealed record AuthRequired : AppError
{
    public override string Message => "This call needs a signed-in user.";
    public override string Suggestion => "Sign in and send the call again.";
}

/// <summary>The call brought an agent's token that does not work. Never the token itself: errors are logged and shown.</summary>
/// <param name="Reason">One of the constants. Everything but <see cref="Unknown"/> is said only about a correctly signed token.</param>
[Error("auth.token_invalid", ErrorKind.Unauthenticated, "Agent token refused")]
public sealed record AuthTokenInvalid(string Reason) : AppError
{
    public const string Unknown = "unknown";
    public const string Ended = "ended";
    public const string Disconnected = "disconnected";
    public const string NotAllowed = "not_allowed";

    public override string Message => Reason switch
    {
        Ended => "This agent's connection has ended.",
        Disconnected => "This agent has been disconnected.",
        NotAllowed => "This agent's user may not use agents any more.",
        _ => "The Authorization header holds no valid agent token.",
    };

    public override string Suggestion => Reason == NotAllowed
        ? "Ask an administrator to grant the user a role with 'agents.connect'."
        : "Ask the user to connect this agent again on the My agents page.";

    public override object? Details => new { reason = Reason };
}

/// <summary>The user's roles do not grant the permission, or the calling agent may not use it for them.</summary>
/// <param name="Permission">The missing permission, or null when nothing declared one and only an administrator may.</param>
/// <param name="CanListUsers">Whether to point the caller at <c>list_users</c>.</param>
[Error("auth.forbidden", ErrorKind.Forbidden, "Not allowed")]
public sealed record AuthForbidden(string? Permission, IReadOnlyList<string> Roles, bool CanListUsers) : AppError
{
    /// <summary>The user may, but not the agent that calls for them.</summary>
    public bool IsAgentLimit { get; init; }

    public static AuthForbidden For(string? permission, CurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new AuthForbidden(
            permission,
            [.. user.Roles.Select(r => r.ToString().ToLowerInvariant()).Order(StringComparer.Ordinal)],
            user.Can("users.read"))
        {
            IsAgentLimit = user.RolesGrant(permission) && !user.Can(permission),
        };
    }

    public override string Message => (IsAgentLimit, Permission) switch
    {
        (true, null) => "Only an administrator may do this, and not through an agent.",
        (true, _) => AuthAgentLimited.MessageFor(Permission),
        (_, null) => "Only an administrator may do this.",
        _ => $"This call needs the permission '{Permission}', which none of your roles grants.",
    };

    public override string Suggestion => (IsAgentLimit, Permission) switch
    {
        (true, null) => "Ask the user to do this in the web app.",
        (true, _) => AuthAgentLimited.SuggestionFor(Permission),
        (_, null) => "Ask an administrator; only the admin role may do this.",
        _ => $"Ask an administrator to grant a role with '{Permission}'." + (CanListUsers ? " list_users with role [\"admin\"] shows who they are." : ""),
    };

    public override object? Details => new { permission = Permission, roles = Roles };
}

/// <summary>The user may do this, but did not allow it for the agent that calls.</summary>
[Error("auth.agent_limited", ErrorKind.Forbidden, "Not allowed for this agent")]
public sealed record AuthAgentLimited(string Permission) : AppError
{
    public override string Message => MessageFor(Permission);
    public override string Suggestion => SuggestionFor(Permission);
    public override object? Details => new { permission = Permission };

    internal static string MessageFor(string permission) => $"Your user may do this, but this agent does not have the permission '{permission}'.";

    internal static string SuggestionFor(string permission) => $"Ask the user to allow '{permission}' for this agent on the My agents page.";
}

/// <summary>
/// The user may do this to other records of the type, but not to this one: it is in an access group they are not in, or
/// it is a scope whose settings they may not change.
/// </summary>
[Error("auth.record_forbidden", ErrorKind.Forbidden, "Record not accessible")]
public sealed record AuthRecordForbidden(string AggregateType, string AggregateId) : AppError
{
    /// <summary>The caller may see the record. Only the change is refused.</summary>
    public bool SettingsOnly { get; init; }

    public override string Message => SettingsOnly
        ? $"You may see this {AggregateType}, but not change its settings."
        : $"You do not have access to this {AggregateType}.";
    public override string Suggestion => "Ask an administrator for access to this record, or choose another one.";
    public override object? Details => new { aggregateType = AggregateType, aggregateId = AggregateId };
}

/// <summary>The user may do this, but the agent was not given the scope for it.</summary>
[Error("auth.insufficient_scope", ErrorKind.Forbidden, "Scope not granted")]
public sealed record AuthInsufficientScope(string RequiredScope, IReadOnlyList<string> Scopes) : AppError
{
    public override string Message => $"This call needs the scope '{RequiredScope}', which this connection does not have.";
    public override string Suggestion => $"Reconnect with the scope '{RequiredScope}'.";
    public override object? Details => new { requiredScope = RequiredScope, scopes = Scopes };
}

/// <summary>The operation is for people, because it decides what agents may do.</summary>
[Error("auth.people_only", ErrorKind.Forbidden, "For people only")]
public sealed record AuthPeopleOnly(string Action) : AppError
{
    public override string Message => $"An agent may not use '{Action}'.";
    public override string Suggestion => "Ask the user to do this in the web app.";
    public override object? Details => new { action = Action };
}
