using AppTemplate.Api.Actions.Http;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Actions.LiveUpdates;

/// <summary>A framework endpoint, like <c>/mcp</c>, and not an action: it says what changed and never returns business data.</summary>
public static class ChangeStreamEndpoint
{
    public const string Path = "/api/changes";

    public static IEndpointRouteBuilder MapLiveUpdates(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGet(Path, Open).RequireAuthorization().ExcludeFromDescription();
        return app;
    }

    /// <param name="types">Comma-separated aggregate type names; without them, every type the user may read.</param>
    /// <param name="after">Where to resume. A browser that reconnects by itself sends <c>Last-Event-ID</c>, which wins.</param>
    private static async Task<IResult> Open(
        HttpContext http, AppDbContext db, ChangeHub hub, ChangeStream stream, CancellationToken ct, string? types = null, string? after = null)
    {
        if (CallerIdentity.From(http.User) is not { } identity
            || await CallerAuthorization.LoadAsync(db, identity, ct) is not { } user)
        {
            return AppErrorProblemDetails.ToResult(new AuthRequired(), http);
        }

        if (CallerAuthorization.CheckReadScope(user) is { } refused)
        {
            return AppErrorProblemDetails.ToResult(refused, http);
        }

        if (ParseTypes(types, hub.ReadRules.Keys, out var followed) is { } invalid)
        {
            return AppErrorProblemDetails.ToResult(invalid, http);
        }

        // nginx buffers responses unless told otherwise.
        http.Response.Headers["X-Accel-Buffering"] = "no";
        var position = http.Request.Headers["Last-Event-ID"].ToString() is { Length: > 0 } last ? last : after;
        return TypedResults.ServerSentEvents(stream.ReadAsync(identity, followed, position, ct));
    }

    /// <param name="followed">The names as the model has them. Null when none were asked for.</param>
    private static ValidationFailed? ParseTypes(string? types, IEnumerable<string> known, out IReadOnlySet<string>? followed)
    {
        followed = null;
        var asked = (types ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (asked.Length == 0)
        {
            return null;
        }

        var names = known.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new HashSet<string>(StringComparer.Ordinal);
        List<string> unknown = [];
        foreach (var name in asked)
        {
            if (names.TryGetValue(name, out var canonical))
            {
                found.Add(canonical);
            }
            else
            {
                unknown.Add(name);
            }
        }

        followed = found;
        return unknown.Count == 0
            ? null
            : new ValidationFailed([new FieldFailure(
                "types",
                "changes.unknown_type",
                $"Unknown aggregate type: {string.Join(", ", unknown)}.",
                $"Use one of: {string.Join(", ", names.Order(StringComparer.Ordinal))}.")]);
    }
}
