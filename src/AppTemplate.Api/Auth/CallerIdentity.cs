using System.Security.Claims;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Auth;

/// <summary>Who is calling, as far as sign-in knows. What they may do comes from the database, on every call.</summary>
/// <param name="UserId">The app's own user id.</param>
/// <param name="Scopes">The <see cref="AppScopes"/> the call was given.</param>
/// <param name="AgentConnectionId">The connection of the agent that calls for the user, or null when no connected agent does.</param>
public sealed record CallerIdentity(UserId UserId, IReadOnlySet<string> Scopes, AgentConnectionId? AgentConnectionId = null)
{
    /// <summary>
    /// Null when the principal is not signed in or has no valid user id. A missing scope claim means no scopes, except for a
    /// web session. Null too when the connection is unreadable: without it the agent would have all the user's rights.
    /// </summary>
    public static CallerIdentity? From(ClaimsPrincipal? principal)
    {
        if (principal?.Identity is not { IsAuthenticated: true } identity
            || !Guid.TryParse(principal.FindFirst(AppPrincipal.UserIdClaim)?.Value, out var userId))
        {
            return null;
        }

        AgentConnectionId? connection = null;
        if (principal.FindFirst(AppPrincipal.AgentConnectionIdClaim) is { } claim)
        {
            if (!Guid.TryParse(claim.Value, out var connectionId))
            {
                return null;
            }

            connection = Domain.Agents.AgentConnectionId.From(connectionId);
        }

        var scopes = identity.AuthenticationType == AuthSetup.CookieScheme
            ? AppScopes.All
            : principal.FindAll(AppPrincipal.ScopeClaim)
                .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Where(AppScopes.All.Contains)
                .ToHashSet(StringComparer.Ordinal);
        return new CallerIdentity(UserId.From(userId), scopes, connection);
    }
}
