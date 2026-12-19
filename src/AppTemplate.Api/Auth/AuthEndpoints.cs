using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Http;
using AppTemplate.Api.Auth.Dev;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Auth;

/// <param name="Provider">The active sign-in provider, e.g. <c>dev</c>, or null when none is configured.</param>
/// <param name="User">Null when nobody is signed in.</param>
public sealed record SessionResponse(string? Provider, SessionUser? User);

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
            .WithDescription("Who is signed in, with their roles and permissions, and which sign-in provider is active. user is null when nobody is.");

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
        HttpContext http, AppDbContext db, ActionRegistry registry, IServiceProvider services, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new SessionResponse(
            services.GetService<IAuthProvider>()?.Name,
            CallerIdentity.From(http.User) is { } identity ? await LoadUser(db, registry, identity, ct) : null));
    }

    /// <summary>Null when the session's user no longer exists: that counts as signed out.</summary>
    private static async Task<SessionUser?> LoadUser(AppDbContext db, ActionRegistry registry, CallerIdentity identity, CancellationToken ct)
    {
        if (await CallerAuthorization.LoadAsync(db, identity, ct) is not { } user)
        {
            return null;
        }

        var name = await db.Users.Where(u => u.Id == user.Id).Select(u => u.Name).FirstAsync(ct);
        var roots = db.Model.GetEntityTypes().Select(t => t.ClrType).Where(t => typeof(IAggregateRoot).IsAssignableFrom(t));
        return new SessionUser(
            user.Id.Value, name.Value, [.. user.Roles.Order()], [.. KnownPermissions.From(registry, roots).Where(user.Can)]);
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
