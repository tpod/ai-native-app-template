using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Auth;

/// <summary>No user, or a session whose user no longer exists.</summary>
[Error("auth.required", ErrorKind.Unauthenticated, "Sign-in required")]
public sealed record AuthRequired : AppError
{
    public override string Message => "This call needs a signed-in user.";
    public override string Suggestion => "Sign in and send the call again.";
}

/// <summary>The user's roles do not grant the permission.</summary>
/// <param name="Permission">The missing permission, or null when nothing declared one and only an administrator may.</param>
/// <param name="CanListUsers">Whether to point the caller at <c>list_users</c>.</param>
[Error("auth.forbidden", ErrorKind.Forbidden, "Not allowed")]
public sealed record AuthForbidden(string? Permission, IReadOnlyList<string> Roles, bool CanListUsers) : AppError
{
    public static AuthForbidden For(string? permission, CurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new AuthForbidden(
            permission,
            [.. user.Roles.Select(r => r.ToString().ToLowerInvariant()).Order(StringComparer.Ordinal)],
            user.Can("users.read"));
    }

    public override string Message => Permission is null
        ? "Only an administrator may do this."
        : $"This call needs the permission '{Permission}', which none of your roles grants.";

    public override string Suggestion => Permission is null
        ? "Ask an administrator; only the admin role may do this."
        : $"Ask an administrator to grant a role with '{Permission}'." + (CanListUsers ? " list_users with role [\"admin\"] shows who they are." : "");

    public override object? Details => new { permission = Permission, roles = Roles };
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
