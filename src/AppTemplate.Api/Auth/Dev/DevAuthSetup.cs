using AppTemplate.Api.Auth.Agents;
using Microsoft.AspNetCore.Authentication;

namespace AppTemplate.Api.Auth.Dev;

/// <summary>
/// The dev sign-in lets anyone in as anyone. This is the only place that registers any part of it, and
/// <see cref="AuthSetup"/> calls it only in Development; elsewhere none of it exists.
/// </summary>
internal static class DevAuthSetup
{
    public static void AddDevAuth(this IServiceCollection services)
    {
        services.AddSingleton<DevUsers>();
        services.AddSingleton<DevAuthProvider>();
        services.AddSingleton<IAuthProvider>(sp => sp.GetRequiredService<DevAuthProvider>());
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, DevAuthHandler>(DevAuthHandler.SchemeName, null);
        services.Configure<RequestSchemeOptions>(o => o.Selectors.Add(http => Claims(http) ? DevAuthHandler.SchemeName : null));
    }

    /// <summary>Maps what the form needs, only when the dev sign-in is registered.</summary>
    public static void MapDevAuth(this IEndpointRouteBuilder app)
    {
        if (app.ServiceProvider.GetService<DevAuthProvider>() is { } provider)
        {
            app.MapPost("/api/auth/sign-in", (Delegate)provider.SubmitAsync).AllowAnonymous().ExcludeFromDescription();
            app.MapGet(DevAuthProvider.FormPath, DevAuthProvider.FormElsewhere).AllowAnonymous().ExcludeFromDescription();
        }
    }

    public static bool IsMcp(HttpRequest request) => request.Path.StartsWithSegments("/mcp");

    /// <summary>
    /// A dev header says who calls, and wins over a cookie. An agent on <c>/mcp</c> needs no setup, unless it brings a
    /// token: a wrong one must never make it <c>dev-agent</c>. <c>/api</c> without any is left signed out, so the web app
    /// goes through its real sign-in flow.
    /// </summary>
    public static bool Claims(HttpContext http)
        => http.Request.Headers.Keys.Any(k => k.StartsWith(DevAuthHandler.HeaderPrefix, StringComparison.OrdinalIgnoreCase))
            || (IsMcp(http.Request) && !http.Request.Cookies.ContainsKey(AuthSetup.CookieName) && !AgentTokenHandler.Claims(http.Request));
}
