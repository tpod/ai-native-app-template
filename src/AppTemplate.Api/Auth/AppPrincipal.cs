using System.Security.Claims;
using AppTemplate.Api.Auth.Agents;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Auth;

/// <summary>
/// Builds the principal every authentication scheme hands to the app: the app's user id and, for agents, scopes and the
/// connection. Never roles, limits or names: the database is the only source of those.
/// </summary>
public static class AppPrincipal
{
    internal const string UserIdClaim = "app_user_id";

    internal const string AgentConnectionIdClaim = "app_agent_connection_id";

    /// <summary>Space-separated, as in an OAuth access token.</summary>
    internal const string ScopeClaim = "scope";

    /// <summary>The principal stored in the session cookie. It holds the user id only.</summary>
    public static ClaimsPrincipal ForSession(UserId userId) => Build(userId, AuthSetup.CookieScheme);

    /// <param name="authenticationType">The scheme that signed the caller in. The session scheme implies every scope, so use <see cref="ForSession"/> for it.</param>
    public static ClaimsPrincipal Create(UserId userId, IEnumerable<string> scopes, string authenticationType)
        => Build(userId, authenticationType, new Claim(ScopeClaim, string.Join(' ', scopes)));

    /// <summary>An agent that a user connected. It has every scope, because the connection's own permissions limit it.</summary>
    public static ClaimsPrincipal ForAgent(UserId userId, AgentConnectionId connectionId)
        => Build(
            userId,
            AgentTokenHandler.SchemeName,
            new Claim(ScopeClaim, string.Join(' ', AppScopes.All)),
            new Claim(AgentConnectionIdClaim, connectionId.Value.ToString()));

    private static ClaimsPrincipal Build(UserId userId, string authenticationType, params Claim[] claims)
        => new(new ClaimsIdentity([new Claim(UserIdClaim, userId.Value.ToString()), .. claims], authenticationType));
}
