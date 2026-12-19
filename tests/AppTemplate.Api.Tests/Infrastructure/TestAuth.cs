using System.Text.Encodings.Web;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Tests.Infrastructure;

/// <summary>
/// Sign-in for tests: a request names its user and scopes in two headers. It lives in the test projects, so the app
/// itself has no such way in.
/// </summary>
/// <remarks>Also linked into AppTemplate.Api.PostgresTests, so it uses only public types.</remarks>
public static class TestAuth
{
    public const string Scheme = "Test";
    public const string UserHeader = "X-Test-User";
    public const string ScopesHeader = "X-Test-Scopes";

    public static void Register(IServiceCollection services)
    {
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, Handler>(Scheme, null);
        services.Configure<RequestSchemeOptions>(o => o.Selectors.Add(
            static http => http.Request.Headers.ContainsKey(UserHeader) ? Scheme : null));
    }

    /// <summary>Makes every later request of <paramref name="client"/> come from this user. No scopes given means both.</summary>
    public static void SignIn(HttpClient client, Guid userId, params string[] scopes)
    {
        ArgumentNullException.ThrowIfNull(client);
        SignOut(client);
        client.DefaultRequestHeaders.Add(UserHeader, userId.ToString());
        IEnumerable<string> granted = scopes.Length == 0 ? AppScopes.All : scopes;
        client.DefaultRequestHeaders.Add(ScopesHeader, string.Join(' ', granted));
    }

    public static void SignOut(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        client.DefaultRequestHeaders.Remove(UserHeader);
        client.DefaultRequestHeaders.Remove(ScopesHeader);
    }

    private sealed class Handler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var userId = UserId.From(Guid.Parse(Request.Headers[UserHeader].ToString()));
            var scopes = Request.Headers[ScopesHeader].ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var principal = AppPrincipal.Create(userId, scopes, TestAuth.Scheme);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, TestAuth.Scheme)));
        }
    }
}
