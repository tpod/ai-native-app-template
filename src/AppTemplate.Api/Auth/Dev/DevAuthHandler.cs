using System.Text.Encodings.Web;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Http;
using AppTemplate.Api.Auth.Agents;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace AppTemplate.Api.Auth.Dev;

/// <summary>
/// Signs in a call that says who it is in headers, and a call to <c>/mcp</c> that says nothing. A wrong header refuses
/// the call rather than falling back to a user with other rights than the developer asked for.
/// </summary>
internal sealed class DevAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, DevUsers users)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder), IAuthenticationRequestHandler
{
    public const string SchemeName = "Dev";
    public const string HeaderPrefix = "X-Dev-";
    public const string UserHeader = "X-Dev-User";
    public const string RolesHeader = "X-Dev-Roles";
    public const string ScopeHeader = "X-Dev-Scope";

    private static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase) { UserHeader, RolesHeader, ScopeHeader };

    /// <summary>Why the call was refused, for <see cref="HandleRequestAsync"/> to answer with.</summary>
    private AppError? _refusal;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (AgentTokenHandler.Claims(Request))
        {
            return Refuse(new RequestMalformed($"Send either an Authorization header or {HeaderPrefix}* headers, not both.", HeaderNames.Authorization));
        }

        if (Request.Headers.Keys.FirstOrDefault(k => k.StartsWith(HeaderPrefix, StringComparison.OrdinalIgnoreCase) && !Known.Contains(k)) is { } unknown)
        {
            return Refuse(new RequestMalformed($"The header {unknown} is unknown. Use {string.Join(", ", Known)}.", unknown));
        }

        IReadOnlySet<string> scopes = AppScopes.All;
        if (Request.Headers.TryGetValue(ScopeHeader, out var scopeValues))
        {
            if (DevInput.Scopes(scopeValues).TryPickT1(out var badScope, out var given))
            {
                return Refuse(ScopeHeader, badScope);
            }

            scopes = given;
        }

        HashSet<Role>? roles = null;
        if (Request.Headers.TryGetValue(RolesHeader, out var roleValues) && DevInput.Roles(roleValues).TryPickT1(out var badRole, out roles))
        {
            return Refuse(RolesHeader, badRole);
        }

        OneOf.OneOf<UserId, AppError> signedIn;
        if (Request.Headers.TryGetValue(UserHeader, out var names))
        {
            if (names.Count != 1)
            {
                return Refuse(new RequestMalformed($"Send the header {UserHeader} once.", UserHeader));
            }

            if (DevInput.Username(names[0]).TryPickT1(out var badName, out var username))
            {
                return Refuse(UserHeader, badName);
            }

            signedIn = await users.SignInAsync(username, roles, Context.RequestAborted);
        }
        else if (roles is not null)
        {
            return Refuse(new RequestMalformed($"The header {RolesHeader} needs {UserHeader}.", RolesHeader));
        }
        else if (DevAuthSetup.IsMcp(Request))
        {
            signedIn = await users.EnsureAgentAsync(Context.RequestAborted);
        }
        else
        {
            return Refuse(new RequestMalformed($"The header {ScopeHeader} needs {UserHeader}.", ScopeHeader));
        }

        return signedIn.Match(
            id => AuthenticateResult.Success(new AuthenticationTicket(AppPrincipal.Create(id, scopes, SchemeName), SchemeName)),
            Refuse);
    }

    /// <summary>
    /// Answers a refused call before any endpoint runs. A challenge would come too late: endpoints that anyone may call,
    /// such as the session, never send one, and would treat the caller as signed out.
    /// </summary>
    public async Task<bool> HandleRequestAsync()
    {
        if (!DevAuthSetup.Claims(Context))
        {
            return false;
        }

        await AuthenticateAsync();
        if (_refusal is null)
        {
            return false;
        }

        await AppErrorProblemDetails.ToResult(_refusal, Context).ExecuteAsync(Context);
        return true;
    }

    private AuthenticateResult Refuse(string header, ValidationError error)
        => Refuse(new RequestMalformed($"The header {header} is not valid. {error.Message} {error.Suggestion}", header));

    private AuthenticateResult Refuse(AppError error)
    {
        _refusal = error;

        // The framework logs this text, so it names no user.
        return AuthenticateResult.Fail($"The {HeaderPrefix}* headers were refused: {error.Code}.");
    }
}
