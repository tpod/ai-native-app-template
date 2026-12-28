using System.Text.Encodings.Web;
using AppTemplate.Api.Actions.Http;
using AppTemplate.Api.Data;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Common;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace AppTemplate.Api.Auth.Agents;

/// <summary>
/// Signs in an agent that a user connected, by its token. A credential that is no valid token refuses the call: it never
/// falls back to another way of signing in, which could give the caller other rights than the token has.
/// </summary>
internal sealed class AgentTokenHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    AgentTokens tokens, AppDbContext db, AgentUsageStore usage, IOptions<SettingsOptions> settings, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder), IAuthenticationRequestHandler
{
    public const string SchemeName = "Agent";

    /// <summary>What a user's roles must allow for their agents to work at all.</summary>
    public const string ConnectPermission = "agents.connect";

    private const string Bearer = "Bearer";

    /// <summary>Why the call was refused, for <see cref="HandleRequestAsync"/> to answer with.</summary>
    private AuthTokenInvalid? _refusal;

    /// <summary>
    /// On <c>/mcp</c> any <c>Authorization</c> header, and on the actions and queries only a bearer one: a browser with a
    /// session may sit behind a proxy that adds its own. Nowhere else, so an agent gets no session and no change stream.
    /// </summary>
    public static bool Claims(HttpRequest request)
    {
        var values = request.Headers.Authorization;
        if (values.Count == 0)
        {
            return false;
        }

        return request.Path.StartsWithSegments("/mcp")
            || ((request.Path.StartsWithSegments("/api/actions") || request.Path.StartsWithSegments("/api/queries"))
                && values.Any(v => v is not null && v.TrimStart().StartsWith(Bearer, StringComparison.OrdinalIgnoreCase)));
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!tokens.TryRead(TokenOf(Request), out var id))
        {
            return Refuse(AuthTokenInvalid.Unknown);
        }

        var ct = Context.RequestAborted;
        var connection = await db.AgentConnections.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new
            {
                c.UserId,
                c.LastDay,
                c.IsDisconnected,
                LastUsedAt = EF.Property<DateTimeOffset?>(c, AgentConnectionConfiguration.LastUsedAt),
            })
            .FirstOrDefaultAsync(ct);
        if (connection is null)
        {
            return Refuse(AuthTokenInvalid.Unknown);
        }

        if (connection.IsDisconnected)
        {
            return Refuse(AuthTokenInvalid.Disconnected);
        }

        var now = clock.GetUtcNow();
        if (CalendarDays.Today(now, settings.Value.Zone) > connection.LastDay)
        {
            return Refuse(AuthTokenInvalid.Ended);
        }

        var owner = await CallerAuthorization.LoadAsync(db, new CallerIdentity(connection.UserId, AppScopes.All), ct);
        if (owner?.Can(ConnectPermission) != true)
        {
            return Refuse(AuthTokenInvalid.NotAllowed);
        }

        if (connection.LastUsedAt is not { } last || now - last >= AgentUsageStore.Interval)
        {
            await usage.TouchAsync(id, now, ct);
        }

        return AuthenticateResult.Success(new AuthenticationTicket(AppPrincipal.ForAgent(connection.UserId, id), SchemeName));
    }

    /// <summary>Answers a refused call before any endpoint runs, with the reason.</summary>
    public async Task<bool> HandleRequestAsync()
    {
        if (!Claims(Request))
        {
            return false;
        }

        await AuthenticateAsync();
        if (_refusal is null)
        {
            return false;
        }

        Response.Headers[HeaderNames.WWWAuthenticate] = Bearer;
        await AppErrorProblemDetails.ToResult(_refusal, Context).ExecuteAsync(Context);
        return true;
    }

    /// <summary>Null unless there is exactly one header, and it is a bearer one.</summary>
    private static string? TokenOf(HttpRequest request)
        => request.Headers.Authorization is [{ } header] && header.StartsWith(Bearer + " ", StringComparison.OrdinalIgnoreCase)
            ? header[(Bearer.Length + 1)..].Trim()
            : null;

    private AuthenticateResult Refuse(string reason)
    {
        _refusal = new AuthTokenInvalid(reason);

        // The framework logs this text, so it holds nothing of the token.
        return AuthenticateResult.Fail($"The agent's token was refused: {reason}.");
    }
}
