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
        services.Configure<RequestSchemeOptions>(o => o.Selectors.Add(Select));
    }

    /// <summary>Maps the form's POST, only when the dev sign-in is registered.</summary>
    public static void MapDevAuth(this IEndpointRouteBuilder app)
    {
        if (app.ServiceProvider.GetService<DevAuthProvider>() is { } provider)
        {
            app.MapPost("/api/auth/sign-in", (Delegate)provider.SubmitAsync).AllowAnonymous().ExcludeFromDescription();
        }
    }

    public static bool IsMcp(HttpRequest request) => request.Path.StartsWithSegments("/mcp");

    /// <summary>
    /// A dev header says who calls, and wins over a cookie. An agent on <c>/mcp</c> needs no setup. <c>/api</c> without
    /// either is left signed out, so the web app goes through its real sign-in flow.
    /// </summary>
    private static string? Select(HttpContext http)
        => http.Request.Headers.Keys.Any(k => k.StartsWith(DevAuthHandler.HeaderPrefix, StringComparison.OrdinalIgnoreCase))
            || (IsMcp(http.Request) && !http.Request.Cookies.ContainsKey(AuthSetup.CookieName))
                ? DevAuthHandler.SchemeName
                : null;
}
