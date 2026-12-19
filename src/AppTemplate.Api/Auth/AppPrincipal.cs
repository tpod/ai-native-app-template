using System.Security.Claims;
using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Auth;

/// <summary>
/// Builds the principal every authentication scheme hands to the app: the app's user id and, for agents, scopes.
/// Never roles or names: the database is the only source of those.
/// </summary>
public static class AppPrincipal
{
    internal const string UserIdClaim = "app_user_id";

    /// <summary>Space-separated, as in an OAuth access token.</summary>
    internal const string ScopeClaim = "scope";

    /// <summary>The principal stored in the session cookie. It holds the user id only.</summary>
    public static ClaimsPrincipal ForSession(UserId userId) => Build(userId, AuthSetup.CookieScheme);

    /// <param name="authenticationType">The scheme that signed the caller in. The session scheme implies every scope, so use <see cref="ForSession"/> for it.</param>
    public static ClaimsPrincipal Create(UserId userId, IEnumerable<string> scopes, string authenticationType)
        => Build(userId, authenticationType, new Claim(ScopeClaim, string.Join(' ', scopes)));

    private static ClaimsPrincipal Build(UserId userId, string authenticationType, params Claim[] claims)
        => new(new ClaimsIdentity([new Claim(UserIdClaim, userId.Value.ToString()), .. claims], authenticationType));
}
