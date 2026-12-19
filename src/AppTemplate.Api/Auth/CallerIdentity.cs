using System.Security.Claims;
using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Auth;

/// <summary>Who is calling, as far as sign-in knows. What they may do comes from the database, on every call.</summary>
/// <param name="UserId">The app's own user id.</param>
/// <param name="Scopes">The <see cref="AppScopes"/> the call was given.</param>
public sealed record CallerIdentity(UserId UserId, IReadOnlySet<string> Scopes)
{
    /// <summary>Null when the principal is not signed in or has no valid user id. A missing scope claim means no scopes, except for a web session.</summary>
    public static CallerIdentity? From(ClaimsPrincipal? principal)
    {
        if (principal?.Identity is not { IsAuthenticated: true } identity
            || !Guid.TryParse(principal.FindFirst(AppPrincipal.UserIdClaim)?.Value, out var userId))
        {
            return null;
        }

        var scopes = identity.AuthenticationType == AuthSetup.CookieScheme
            ? AppScopes.All
            : principal.FindAll(AppPrincipal.ScopeClaim)
                .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Where(AppScopes.All.Contains)
                .ToHashSet(StringComparer.Ordinal);
        return new CallerIdentity(UserId.From(userId), scopes);
    }
}
