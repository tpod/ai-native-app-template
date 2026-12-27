using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Http;
using AppTemplate.Api.Auth.Dev;
using AppTemplate.Api.Data;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Auth;

/// <param name="Provider">The active sign-in provider, e.g. <c>dev</c>, or null when none is configured.</param>
/// <param name="User">Null when nobody is signed in.</param>
/// <param name="CacheKey">Encrypts what the web app stores in the browser (<see cref="ClientCacheKeys"/>), or null when that is off.</param>
/// <param name="TimeZone">The IANA time zone the app shows and enters moments in (<see cref="SettingsOptions.TimeZone"/>).</param>
public sealed record SessionResponse(string? Provider, SessionUser? User, string? CacheKey, string TimeZone);

/// <param name="Permissions">What the roles allow, so the web app can hide what the Api would refuse.</param>
public sealed record SessionUser(Guid Id, string Name, IReadOnlyList<Role> Roles, IReadOnlyList<string> Permissions);

/// <summary>Framework endpoints, like <c>/health</c>, and not actions: they change no aggregate.</summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAppAuth(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/api/auth/session", GetSession)
            .AllowAnonymous()
            .WithName("get_session")
            .WithDescription("Who is signed in, with their roles and permissions, and which sign-in provider is active. user is null when nobody is. "
                + "cacheKey encrypts what the web app stores in the browser; null when that is off.");

        app.MapGet("/api/auth/sign-in", SignIn)
            .AllowAnonymous()
            .ExcludeFromDescription();

        // The cast keeps this a route handler; as a RequestDelegate its result would be thrown away.
        app.MapPost("/api/auth/sign-out", (Delegate)SignOut)
            .AllowAnonymous()
            .WithName("sign_out")
            .WithDescription("End the web session.");

        app.MapDevAuth();
        return app;
    }

    private static async Task<Ok<SessionResponse>> GetSession(
        HttpContext http, AppDbContext db, ActionRegistry registry, SettingCatalog settings, RecordAccessLoader access, ClientCacheKeys cacheKeys,
        IOptions<SettingsOptions> options, IServiceProvider services, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        var provider = services.GetService<IAuthProvider>()?.Name;
        var timeZone = options.Value.TimeZone;

        // A session whose user no longer exists counts as signed out.
        if (CallerIdentity.From(http.User) is not { } identity || await CallerAuthorization.LoadAsync(db, identity, ct) is not { } caller)
        {
            return TypedResults.Ok(new SessionResponse(provider, null, null, timeZone));
        }

        var user = await Describe(db, registry, settings, caller, ct);
        var cacheKey = cacheKeys.IsEnabled
            ? cacheKeys.For(caller.Id, user.Permissions, (await access.ForAsync(caller, ct)).Groups)
            : null;
        return TypedResults.Ok(new SessionResponse(provider, user, cacheKey, timeZone));
    }

    private static async Task<SessionUser> Describe(
        AppDbContext db, ActionRegistry registry, SettingCatalog settings, CurrentUser user, CancellationToken ct)
    {
        var name = await db.Users.Where(u => u.Id == user.Id).Select(u => u.Name).FirstAsync(ct);
        var roots = db.Model.GetEntityTypes().Select(t => t.ClrType).Where(t => typeof(IAggregateRoot).IsAssignableFrom(t));
        return new SessionUser(
            user.Id.Value, name.Value, [.. user.Roles.Order()], [.. KnownPermissions.From(registry, roots, settings.All).Where(user.Can)]);
    }

    private static Task<IResult> SignIn(HttpContext http, IServiceProvider services, string? returnUrl = null)
        => services.GetService<IAuthProvider>() is { } provider
            ? provider.SignInAsync(http, LocalPath.OrRoot(returnUrl))
            : Task.FromResult(AppErrorProblemDetails.ToResult(new RequestNotFound(http.Request.Path.Value ?? "/"), http));

    private static async Task<NoContent> SignOut(HttpContext http)
    {
        await http.SignOutAsync(AuthSetup.CookieScheme);
        return TypedResults.NoContent();
    }
}
