using AppTemplate.Api.Actions.LiveUpdates;
using AppTemplate.Api.Auth.Agents;
using AppTemplate.Api.Auth.Dev;
using AppTemplate.Api.Features.Homes; // example:line
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Auth;

/// <summary>
/// How a request is signed in. A web browser has the session cookie; other callers bring a scheme that announces itself
/// through <see cref="RequestSchemeOptions"/>. All of them produce an <see cref="AppPrincipal"/>.
/// </summary>
public static class AuthSetup
{
    /// <summary>The default scheme. It only forwards to the scheme that fits the request.</summary>
    public const string PolicyScheme = "App";

    /// <summary>The web session. Holds the user id and nothing else.</summary>
    public const string CookieScheme = "AppSession";

    public const string CookieName = "app.session";

    /// <summary>A page sends this header with the value <c>1</c> on requests its user did not ask for. They do not renew the session.</summary>
    public const string BackgroundHeader = "X-Background";

    /// <summary>The configuration key that selects the <see cref="IAuthProvider"/>.</summary>
    public const string ProviderSetting = "Auth:Provider";

    public static WebApplicationBuilder AddAppAuth(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<RequestSchemeOptions>();
        builder.Services.AddAuthentication(PolicyScheme)
            .AddPolicyScheme(PolicyScheme, null, o => o.ForwardDefaultSelector = SelectScheme)
            .AddCookie(CookieScheme, o =>
            {
                o.Cookie.Name = CookieName;
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                o.ExpireTimeSpan = TimeSpan.FromHours(8);
                o.SlidingExpiration = true;

                // An open page keeps itself up to date without anyone at the screen; that must not keep the session alive.
                o.Events.OnCheckSlidingExpiration = static c =>
                {
                    if (IsBackground(c.Request))
                    {
                        c.ShouldRenew = false;
                    }

                    return Task.CompletedTask;
                };

                // An API caller cannot use a login page, so answer with the status; status-code pages add the problem body.
                o.Events.OnRedirectToLogin = static c => Answer(c, StatusCodes.Status401Unauthorized);
                o.Events.OnRedirectToAccessDenied = static c => Answer(c, StatusCodes.Status403Forbidden);
            });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<UserProvisioning>();
        builder.Services.AddScoped<RecordAccessLoader>();
        builder.Services.TryAddSingleton<IAccessGroups, HousingAccessGroups>(); // example:line
        builder.Services.TryAddSingleton<IAccessGroups, NoAccessGroups>(); // unless something else was registered
        builder.Services.AddOptions<ClientCacheOptions>().BindConfiguration(ClientCacheOptions.Section).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ClientCacheOptions>, ClientCacheOptionsValidator>();
        builder.Services.AddSingleton<ClientCacheKeys>();
        builder.Services.AddAgentConnections(); // before the provider: see there
        AddProvider(builder);
        return builder;
    }

    /// <summary>Registers the provider that <c>Auth:Provider</c> names. A wrong setting stops the app here, at startup.</summary>
    private static void AddProvider(WebApplicationBuilder builder)
    {
        var name = builder.Configuration[ProviderSetting];
        if (string.IsNullOrWhiteSpace(name))
        {
            // Without a provider nobody can sign in, so only a developer or a test can have any use for it.
            if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
            {
                return;
            }

            throw new InvalidOperationException($"{ProviderSetting} is not set. Outside Development the app needs a sign-in provider.");
        }

        if (string.Equals(name, "Dev", StringComparison.OrdinalIgnoreCase))
        {
            if (!builder.Environment.IsDevelopment())
            {
                throw new InvalidOperationException($"{ProviderSetting} is 'Dev', which is allowed only in the Development environment.");
            }

            builder.Services.AddDevAuth();
            return;
        }

        throw new InvalidOperationException($"{ProviderSetting} is '{name}', which is not a known sign-in provider.");
    }

    /// <summary>
    /// Call after <c>UseAppProblemDetails</c>: the origin check must refuse a foreign web page before anything signs it
    /// in. Without this explicit call, <c>WebApplication</c> authenticates at the very start of the pipeline.
    /// </summary>
    public static WebApplication UseAppAuth(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseAuthentication();
        app.UseAuthorization();
        return app;
    }

    /// <summary><c>EventSource</c> cannot send headers, so the change stream is known by its path.</summary>
    private static bool IsBackground(HttpRequest request)
        => request.Headers[BackgroundHeader] == "1"
            || request.Path.StartsWithSegments(ChangeStreamEndpoint.Path, StringComparison.OrdinalIgnoreCase);

    private static string SelectScheme(HttpContext http)
        => http.RequestServices.GetRequiredService<IOptions<RequestSchemeOptions>>().Value.Selectors
            .Select(select => select(http))
            .FirstOrDefault(scheme => scheme is not null) ?? CookieScheme;

    private static Task Answer(Microsoft.AspNetCore.Authentication.RedirectContext<CookieAuthenticationOptions> context, int status)
    {
        context.Response.StatusCode = status;
        return Task.CompletedTask;
    }
}

/// <summary>Lets a scheme claim a request that carries its credentials. The first selector that names a scheme wins; none means the session cookie.</summary>
public sealed class RequestSchemeOptions
{
    public List<Func<HttpContext, string?>> Selectors { get; } = [];
}
